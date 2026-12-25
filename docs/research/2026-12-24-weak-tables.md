# Weak tables: what `__mode` would cost

2026-12-24, against batch n (`5b5a37c3`). Design A is built, see [the end](#built). The probe is [WeakTables](../../src/DevTools/Research/WeakTables/README.md).

**Recommendation: build it, but let entries go only in `collectgarbage()` and in a new call for the host, not whenever .NET or Unity collects.**
Tables stay as they are and hold their keys and values; one blocking collection decides which entries of the weak ones go. A get, a set and a table
without `__mode` cost nothing more. The price: until somebody asks for it, a weak table keeps everything, as today. Do not build tables that are weak
all the time: every read would cost more, and `Table` would exist twice.

## The problem

`setmetatable(cache, { __mode = "k" })` does nothing here ([lua-differences.md](../lua-differences.md)). A cache by game object keeps the C# object,
all that its fields refer to, and the values. Lua-CSharp has no weak tables either ([lua-csharp.md](lua-csharp.md)) [C]. Lunil has them, by a
collector of its own on top of .NET's ([scan](2026-12-24-unity-scripting-scan.md)) [S]. How many Unity scripts rely on them is not known [U]. Without them a
script must remove what it no longer needs: `for k in pairs(cache) do if gone(k) then cache[k] = nil end end`.

## Three ways

| | Get and set | A table without `__mode` | When entries go | Work |
|---|---|---|---|---|
| **A. Decide in `collectgarbage()`** | as now | nothing: no byte, no branch | when asked | about 200 lines, 3 to 4 KB [U] |
| B. A second storage of weak references | a weak read is 1.1 to 1.4 times a `Dictionary`'s on .NET, 1.3 to 2.2 on Mono, 2.4 to 3.4 on IL2CPP [C] | a test where a key is not found, and a place for the storage | at each collection | a second version of what 60 lines with `m_Entries` and 35 with `m_Array` do: order, `next`, length, field caches, the meter |
| C. A heap of our own, as Lunil | slower everywhere | every object registers itself | as in Lua | a second collector |

B can keep normal tables almost free: with `m_Entries` and `m_Array` empty, the VM's fast paths miss by themselves [C, read in `Table.TryGetEntry` and
`FieldCache`]. But it would hold a `ConditionalWeakTable` for as long as the cache lives, and that is the class that grows on Mono and IL2CPP, to 1.4
and 2 million slots: 9 ms for a small collection on Mono, up to 45 for a full one on IL2CPP with a game's heap ([soak](2026-12-24-soak.md)) [C].

## How A works

1. **Walk** what the script can reach, as `MemoryMeter` does for the memory limit, but not through the weak side of a table whose metatable has
   `__mode`. This finds the weak tables too, so nothing has to register them. An entry whose weak side was reached stays as it is.
2. **Take out** the other entries: the key gets a `WeakReference`, and key and value go together into a `ConditionalWeakTable` made for this one collection.
   The slot in the table stays, empty.
3. **`GC.Collect()`**, blocking. Only the runtime knows what C# still holds, such as a handler on an event. The walk may be wrong about that
   without harm: it only decides which entries to ask about.
4. **Put back** the entries whose key lives, into the same slots. The others become removed entries, or fields
   set to nil when only the value is weak. The table has both states today.

What A does not see: a weak table that only C# holds. It is not reached by the walk, so it keeps its entries.

## What the collectors give

An entry whose value refers to its key must still go (an *ephemeron*), or `cache[obj] = { owner = obj }` stays for ever. `WeakReference` cannot do that;
`ConditionalWeakTable` can. 10,000 entries each, and chains of 1,000 entries in which each value is the next key [C]:

| | .NET 10 | NativeAOT | Mono 6.8 | IL2CPP, Unity 6000.0 |
|---|---:|---:|---:|---:|
| Key dropped: entries left | 0 | 0 | 0 | 0 |
| Key dropped, the value refers to it | 0 | 0 | 0 | 0 |
| Key held by C# only: key and value stay | all | all | all | all |
| Chains dropped that kept a part | none of 21 | none of 21 | none of 21 | 0 to 2 of 21 |
| One collection with 500,000 other objects, ms | 29 | 27 | 13 | 12 |
| The same with 100 entries taken out | 27 | 28 | 12 | 11 |
| 10,000 entries, dropped / alive | 34 / 34 | 31 / 32 | 19 / 23 | 18 / 27 |
| 100,000 entries, dropped / alive | 79 / 94 | 66 / 79 | 172 / 240 | 107 / 216 |

Linux x64, `WeakTables 500000`, the best of five; between runs the last row moved by up to 60%. The entries are taken out by hand in the probe; the walk
comes on top: 4.5 ms on .NET 8 and 10.5 on Mono for 100,000 small tables ([memory limit](2026-12-23-memory-limit.md)).

- **IL2CPP looks at the stack word by word**, so an old word can keep an entry, and with it the rest of a chain (814 to 921 of 1,000 links). A script
  must not wait in a loop until a given entry is gone.
- **Unity 2021.3 before 36f1** had a rare crash with `ConditionalWeakTable` on IL2CPP ([note](2026-12-22-userdata-identity-cache.md)) [S]. Here it lives for one
  collection, so it is used less, but the risk is not zero.
- **Unity's incremental collector does not help:** `GC.Collect()` does all its work in one piece [U]. The right moment is a loading screen.

## Rules

- **Strings, numbers and booleans** are values and never go, as in Lua. The same for a C# function (Lua keeps its light C functions) and a userdata that
  compares by `Equals`, such as a `Vector3` or an `int64`: a script can make an equal key again at any time.
- **Other userdata go by the C# object, not by the userdata around it.** Each time an object comes to Lua it gets a new userdata, and a table finds the
  entry by the object [C]. An entry that followed the userdata would go at once.
- **`"k"`, `"v"`, `"kv"`:** weak keys as above. A weak value is a `WeakReference` to the value; the entry goes when it is gone. With both, one is enough.
- **`next` and `pairs`:** entries go only inside the call, and one that goes is like a field set to nil, which a loop may do already. The key that
  the loop is at is on the stack, so it was reached and stays.
- **Order, length and the field caches** stay right, because no entry moves. In a list with weak values holes appear, as in Lua.
- **`__mode` set or changed later** counts from the next call on, since it is read there.
- **The memory limit** counts a weak table in full, which is the truth: it holds its entries until the next call. A cache can therefore end a script with "not
  enough memory" where Lua would have emptied it. Trying the weak tables once before that error would close this, at the price of a full collection;
  leave it out at first.

## Questions before it was built

1. **Is "only when asked" enough?** Documented, it is: "weak tables let go in `collectgarbage()`; call it, or the host's method, where the game loads a level."
2. **May a script start a blocking collection?** `collectgarbage()` asks for one that does not block today. With weak tables it would stop the whole game for 10 to
   30 ms here, longer on a phone [U]. I suggest yes, only when an entry is in question, and each call counts as work for the time limit as it does now. A
   host with untrusted scripts needs an option to say no.

## Built

Branch `feat/weak-tables`, `WeakEntries.cs` and the region "Weak" of `Table.cs`. Decided: only when asked, and `collectgarbage()` blocks only in a script that has
the word `__mode`. What the design had not seen:

- **No array of the objects in question may exist** when the collection runs. On Mono one old word on the stack that pointed to the set of the walk kept every entry
  of every cache, for ever: 20,000 of 20,000 [C]. The walk clears its set, and there is no list of owners or boxes. Left are 0 to 2 of 10,000 on Mono and 0 to 4 on
  IL2CPP, most of them gone in a later call [C].
- **Two walks.** An entry whose key the script holds stays in its table, also when the table itself is in question. In the box it would live as long as the key, and
  a value that refers to the table would keep it [C].
- **A key that only C# holds** does the same, and the walk cannot see it: `cache[gameObject] = { owner = enemy }` in a weak table of `enemy`, with `enemy` in a weak
  registry, kept 50 of 50 [C]. So the entries of a table that is behind a weak entry stay in it for the first collection. If the table lives, a second one asks for them.
- **The list of tables is weak**, or a weak table with a field that leads to its own key in another one stays [C].
- **A table is in the list once**, which a bit in it says. Without that a loop over `setmetatable(t, mt)` took a process of 1 GB down, sandbox or not [C]. Each new
  table looks at two places of the list and clears what is dead: with 24,000,000 tables that nothing holds the list had at most 37,000 on Mono, and on .NET as many
  as fit into what it lets pile up before a collection (54,000 with 4 MB, 2,300,000 with the 250 MB and more of a large machine) [C].
- **`setmetatable` registers the table.** The walk cannot find one that only a handler of a C# event uses [C].
- **Keys of cleared fields** are weak in every table: `enemies[obj] = nil` keeps the key until the next new one, and so the entry in the cache [C].
- **The boxes are emptied** after the collection: .NET keeps those of a dropped `ConditionalWeakTable` until its finalizer ran [C].

Checked: 10,000 random graphs of up to 9 objects and 4 weak tables (`Lua52/programs/weak.py`) leave the same as in Lua 5.2.4, on .NET 8 with optimized code. Unoptimized
code (tiered compilation) can keep the last object that the interpreter's loop had in hand. On Mono and IL2CPP 3,000 graphs each: nothing was gone that Lua keeps.
One call for 10,000 or 20,000 entries takes 17 to 51 ms on Mono and 12 to 30 ms on IL2CPP, with the collection (x64). Not run: a phone, the editor, the incremental collector.
