# The garbage of a frame

Date: 2026-12-24. Interpreter: `batch/2026-12-24-g` 26538255. A survey with prototypes
([patch](2026-12-24-frame-garbage.patch)). Of the proposals, `perf/frame-garbage` implements 1 and 3, the library part of 2 and the
constructor: see [Implemented](#implemented). The rest of this note is the state before.

Marks: [C] read in the code, [S] measured here, [U] an estimate or an assumption. IL2CPP means Unity 6000.0.85f1's own
linker, il2cpp and libil2cpp in a console program on Linux x64, without the engine. **No phone was measured.** Harness:
[FrameGarbage](../../src/DevTools/Research/FrameGarbage/README.md).

## Answer

- **A normal script makes 50 KB of garbage in a frame, 3 MB in a second.** Two thirds are structs from C#: positions that a script
  reads, subtracts and writes. The rest is mostly calls from C# through `script.Call` and coroutines.
- **The script can avoid 97% of it:** the same game written with care makes 1.3 KB. [frame-garbage.md](../frame-garbage.md) says how.
- **The library can take away 30% cheaply** without a change of the script: 50 to 35 KB, and 1.3 to 0.5 KB in the careful one.
  Structs stay, whatever is cheap. So the page matters more than the library here.

## The game

60 objects with an update in Lua, positions as a struct like `Vector3`, three C# events in a frame that go on through an event
bus in Lua, a line of text with score and clock, ten coroutines that wait and one more each second, ten timers and twenty
bullets a second, each a table that lives a second. Types and delegates have generated bindings. `normal.lua` is written as
tutorials do it, `careful.lua` as we would recommend. A frame is 1/60 s.

Bytes in a frame, each part alone, 1,200 frames after 300 to warm up [S]. IL2CPP's collector rounds an object up to a multiple of 16,
after one byte more, so 48 bytes take 64 [C, S].

| Part | Normal, .NET 8 | Normal, IL2CPP | Careful, IL2CPP | Normal, prototype | Careful, prototype |
|---|---:|---:|---:|---:|---:|
| 60 calls from C# with an object and a number | 6,240 | 8,595 | 0 | 0 | 0 |
| move: read, make and write 60 structs | 10,848 | 11,776 | 300 | 11,483 | 0 |
| near: 60 distances from two positions | 19,488 | 21,361 | 307 | 21,071 | 0 |
| 3 events and the bus | 2,712 | 3,185 | 154 | 1,772 | 150 |
| text | 220 | 208 | 17 | 198 | 14 |
| coroutines | 3,052 | 4,041 | 102 | 41 | 41 |
| timers | 105 | 51 | 0 | 44 | 0 |
| bullets | 237 | 222 | 0 | 222 | 0 |
| **all together** | 42,942 | **49,835** | **1,266** | **34,997** | **481** |

IL2CPP counts in blocks of 4 KB, so its small numbers are rough.

By type, normal on .NET 8, sampled [S]: `UserData` and the boxes of the struct are 30 of the 43 KB, `DynValue` and `DynValue[]` 6,
`object[]` and boxed floats 3.4, tables with their arrays 1.5.

## Pauses

10,000 frames, three runs each, on one core; ms [S]. "Large" has 200 KB of game code loaded as well, 24 MB of heap.

| Script | Heap | Collector | Collections | Usual frame | Longest frame | Frames over 1 ms longer |
|---|---|---|---:|---:|---:|---:|
| normal | small | whole | 813 | 0.46 to 0.79 | 2.1 to 3.7 | 7 to 35 |
| normal | large | whole | 46 | 0.47 to 0.83 | 9.1 to 31.5 | 49 to 112 |
| normal | large | incremental, 3 ms | 129 | 0.56 to 0.97 | 4.3 to 4.8 | 139 to 147 |
| careful | small | whole | 22 | 0.05 | 0.8 | 0 |
| careful | large | whole | 1 | 0.05 to 0.06 | 5.7 to 7.8 | 1 to 3 |
| careful | large | incremental, 3 ms | 3 | 0.09 to 0.15 | 1.5 to 2.4 | 2 to 5 |
| normal, prototype | large | whole | 37 | 0.44 to 0.80 | 8.8 to 10.1 | 38 to 63 |
| careful, prototype | large | whole | 0 | 0.05 to 0.11 | 0.4 to 1.2 | 0 to 1 |

- A collection of the large heap takes 6 to 9 ms here, half a frame at 60 frames a second. The length depends on what the game keeps,
  the number on the garbage. The normal script has one every 3.6 s, the careful one after some minutes.
- Unity projects use the incremental collector by default: more collections, in slices of up to 3 ms. The longest pause halves, and the
  usual frame is about a fifth slower, from the write barriers [U, the cause].
- The machine is shared and has two speeds; one of three runs is often half as fast. The 31.5 ms were seen once.
- The Unity engine calls the incremental collector itself when a frame has time left. That was not simulated.

## One line at a time

Bytes on IL2CPP, 20,000 rounds each [S]. "Prototype" only where it differs.

| Line | Bytes | Prototype |
|---|---:|---:|
| `local p = thing.Position`, a struct | 95 | |
| `local d = (a.Position - b.Position).Length` | 287 | |
| `thing.Position = Vec3.__new(i, 2, 3)` | 95 | |
| `pos.X = i`, a field of a struct that is not ours | 67 | |
| `thing.Position = pos`, `thing:SetPosition(i, 2, 3)`, `thing:DistanceTo(player)`, `thing.X` | 0 | |
| `local _, x, y, z = thing:GetPosition()`, three `out float` | 270 | 0 |
| `local p = world.Player`, a class | 63 | |
| `for i, v in ipairs(list) do end` | 352 | 0 |
| `for k, v in pairs(map) do end` | 304 | 0 |
| `{}` | 128 | |
| `{ x = i, y = 2 }` | 464 | 339 |
| the same, and then `t.z = 3` | 464 | 676 |
| `{ a = i, b = 2, c = 3, d = 4 }` | 719 | 464 |
| `table.insert(list, i) table.remove(list)` | 84 | |
| `function() return i end` | 207 | |
| `local x, y = two()`, `math.max(i, 5)`, `pcall(add, i)` | 0 | |
| `field.x, field.y = two()` | 206 | |
| `'Score: ' .. i` | 111 | |
| `coroutine.resume(co, i)` | 419 | 0 |
| `coroutine.status(co)` | 45 | 0 |
| a function of `coroutine.wrap` | 83 | |
| `coroutine.create(f)` | 3,426 | |
| `script.Call(script.Globals["update"], self, dt)` | 188 | 45 |
| `script.Call(update, self, dt)` | 95 | 0 |
| a delegate or `Call<T1, T2, TResult>` | 0 | |

## Three proposals

The prototype holds all three. It passes the unit suite on .NET 8, 2,138 of 2,138. The DLL grows from 590,336 to 593,920 bytes. Speed was
not measured beyond the usual frame above; Mono, NativeAOT and the corpus were not run on it.

1. **`script.Call` without garbage: 8.6 KB of the normal frame.** Generic overloads `Call<T1>` to `Call<T1, T2, T3, T4>`, next to the ones with
   `params object[]`. C# prefers them, so a game gets them when it compiles again, with no change. They go the way of the typed calls that
   exist. To watch: `Call(f, new string[] { ... })` spreads the strings today and would pass one array, so an array of references is
   sent the old way; IL2CPP makes code for each combination of argument types; and code compiled against the old DLL keeps the old way.
2. **`coroutine.resume`, `status`, `pairs` and `ipairs` without tuples: about 5 KB.** They use the results on the value stack that
   `string.find` and `next` use already. A loop also gives its state, four values, to the next loop when it comes to its end. A loop that ends with
   `break` still costs that. To watch: the registers of the new engine change the same places, so the loop part belongs there.
3. **Several results of a generated C# method without a tuple: 270 bytes to 0.** `void GetPosition(out float x, out float y, out float z)` becomes the way
   to read a position for nothing. It needs a public way for generated code to give several results. The prototype skips custom converters for
   numbers, which a real change must not.

Smaller: a constructor with 4 fields makes room for 8 (`ReserveHash(named + 1)`, one entry that only values by position need) [C].
Room for 4 saves 255 bytes. Room for 2 for tables with 2 fields saves 125, but costs 212 more when a third field comes, so the smallest should stay 4.

## Implemented

Branch `perf/frame-garbage`, on `batch/2026-12-24-h` 739dab5f [S]. Bytes in a frame of the normal script, IL2CPP, before and after:

| Calls | Move | Near | Events | Text | Coroutines | Timers | Bullets | All |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 8,595 to 0 | 11,776 to 11,783 | 21,361 | 3,185 to 3,192 | 208 to 205 | 4,041 to 41 | 51 | 222 to 212 | 49,842 to 37,151 |

The careful script: 1,266 to 1,154. By line: `script.Call(update, self, dt)` 95 to 0, with `script.Globals["update"]` 188 to 45,
`coroutine.resume(co, i)` 419 to 0, `coroutine.status(co)` 45 to 0, `thing:GetPosition()` 270 to 0, a constructor with four fields 719 to 464,
one with two 464 as before.

Differences to the prototype, each with a test:

- **Which array is the argument list** is decided by the declared type, as C# decides it. The prototype looked at the value, so a `string[]`
  in a variable of type `IEnumerable<string>` would have been spread.
- **Several results** are one call, `context.Return(a, b, c)`, for two to five values of any type, with the conversions and custom
  converters of `DynValue.FromObject`. The prototype had three methods that belong together, and skipped the converters.
- **A constructor** keeps room for four fields at least: room for two costs more when a third one comes.

Old code: the test suite compiled against the library before this branch, generated bindings included, ran on the new DLL: 2,159 of 2,161, and
the other two are the budgets that need the new overloads and bindings [S].

Time on .NET 8, the best of nine rounds in three processes, ns, before and after [S]: `script.Call` with two arguments 263 to 150, `resume` 466 to
320, three `out` results 191 to 194, a constructor with four fields 220 to 198, with a fifth field added later 412 to 381. `new Script()` and
`CreateCoroutine` are unchanged (50.4 and 50.3 µs, 410 and 416 ns); the machine is noisy, up to 1.3 between two runs of the same DLL.

### What the loops need

`pairs` and `ipairs` still make 304 to 352 bytes for each loop: a tuple of three values and the state of the loop. The patch has a version that
makes none. It waits for `perf/struct-code`, because it changes the same places:

1. `pairs` and `ipairs` of a table without a metatable give three results on the value stack (`LibraryResults.Results` for three).
2. `IterPrep` is one of the instructions that take results from there (`TakesResults`, `GiveResults`), and builds the state of the loop from them.
   With a debugger, and for a first value that is no function (`__iterator`, `__call`), it needs the one value that it gets today.
3. The state, an array of four, goes back to the processor when the loop comes to its end, for the next loop. Each coroutine has its own
   processor, so a loop that yields keeps its state. `break`, `return`, `goto` and an error leave it to the collector. The state of `pairs`
   in order has five values and is not reused.
4. A step must have read the state before it is given back: the last step clears it.

## Tried or looked at, and not proposed

- **A smaller `UserData`.** Its two rare fields moved into an object of their own: 56 to 48 bytes, 9% less for structs on .NET. On
  IL2CPP nothing: 48 bytes take 64 there as 56 do [S]. Dropped.
- **Structs without garbage.** One object instead of two would hold the struct and need code for each type; it would save about a third [U].
  Using a temporary again needs to know that nobody kept it, which the VM does not.
- **One `UserData` for each C# object.** Measured before and not adopted
  ([2026-12-22-userdata-identity-cache.md](2026-12-22-userdata-identity-cache.md)). `world.Player` stays at 63 bytes.
- **`coroutine.create`.** 3.4 KB are the first stacks of its processor. Smaller ones would grow at once in many coroutines; not measured.

## Not measured

A phone, ARM, Unity's engine and its profiler, 2021.3 and 2022.3, Mono, types without generated bindings (reflection makes
more: [2026-12-24-clr-calls.md](2026-12-24-clr-calls.md)), and a real game: the mix of parts is made up.
