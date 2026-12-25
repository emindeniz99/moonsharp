# What `MemoryLimit` counts and what Unity's heap holds

Date: 2026-12-25. Marks: [C] measured for this note, [S] measured in another session and passed on as numbers, [U] an explanation that nobody tested.

`Script.MemoryLimit` counts objects with the sizes that .NET gives them ([how](2026-12-23-memory-limit.md)). In Unity an IL2CPP player has another
collector (Boehm's, incremental by default). How far is the count from what is there?

## Numbers

A script fills a global table under a limit of 16 MB until "not enough memory", or to the end of its loop. **Counted** is `Script.MeasureMemory`. **Held** is
the memory in use after full collections, less what was there before. **Heap** is what the collector has taken from the system; it starts at 1 MB. All in MB.

| What the script keeps | Unity: counted | held | heap | .NET 10: counted | held |
|---|---:|---:|---:|---:|---:|
| tables `{i}` | 19.5 | 24.4 | 36 | 19.5 | 19.4 |
| empty tables | 16.0 | 19 to 20 | 37 to 39 | 16.0 | 16.0 |
| records of three fields | 19.7 | 22.2 | 29 | 19.7 | 19.7 |
| short strings (not the same in the two runs) | 10.3 | 11.0 | 32 | 15.3 | 15.9 |
| strings of 1,000 characters | 16.0 | 16.4 | 18 | 15.9 | 15.9 |
| one list of numbers, which stopped at 1,048,576 entries with "not enough memory" | 8.0 | 8.0 | 13 | 8.0 | 8.0 |
| closures | 16.6 | 21.6 | 50 to 52 | 16.6 | 17.3 |
| string keys in one table (not the same in the two runs) | 12.1 | 13.0 | 42 to 43 | 11.6 | 11.9 |
| short-lived tables, to the end | 0.04 | 0 | below 1 | 0.04 | 0 |

- Unity 6000.0, an IL2CPP player with the incremental collector [S]. The program is `src/DevTools/Research/UnityLocal/il2cpp/MemoryLimit.cs`, run at `a58f0e37` and again at `242a5913` with the same counts, on Linux x64.
- .NET 10 (SDK 10.0.402), x64 Linux, commit d47778fe, the same with register code and stack code [C].

## What it says

- **On .NET the count is right**: within 0.7 MB of the heap in each row [C].
- **In Unity a script holds up to 30% more than the count**: closures 1.30, tables 1.25, records 1.13, long strings and lists 1.0 [S]. The more small objects, the more: Boehm's
  collector rounds each block up to a multiple of 16 bytes, and usually adds a byte first [U].
- **The heap grows to as much as 3.3 times the limit** (closures: 52 MB for 16) and does not shrink again [S]. It is large where the script makes many objects or
  lets a large table grow, and small for long strings. Garbage of the loop, the old arrays of a table that grew, and gaps between blocks would explain it [U].
- A script that keeps nothing costs nothing: short-lived tables leave the heap below 1 MB [S].

So the limit still stops the script, and the count is the same number on every runtime, but it is not the size of the process. **Plan for three times
`MemoryLimit` on a phone**, for each script that may reach its limit at the same time as others. Counting Boehm's sizes instead would make the same script fail at another
point in Unity than on .NET, and would not change the heap that stays.

Not measured: a phone, Unity's other versions, the heap without the incremental collector, several scripts one after another in the same heap.

## The .NET program

Each shape runs twice, in a method that is not inlined, and the second run counts: a script that is still referenced from the run before would be collected in the middle
and make the result too small.

```csharp
var s = new Script();
s.DoString("t = {}");
DynValue fill = s.LoadString("for i = 1, 1e9 do t[i] = { i } end");   // the others: {}, { x = i, y = i, z = i }, 's' .. i,
s.MemoryLimit = 16 << 20;                                             // ('x'):rep(990) .. i, function() return i end, t['k' .. i] = i
long before = GC.GetTotalMemory(true);
try { s.Call(fill); } catch (ScriptRuntimeException) { }
long held = GC.GetTotalMemory(true) - before;
s.MemoryLimit = 0;
long counted = s.MeasureMemory();
GC.KeepAlive(s);
```
