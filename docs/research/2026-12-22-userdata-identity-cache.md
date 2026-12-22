# One userdata per C# object: a prototype and its cost

Date: 2026-12-22. Branch: `spike/userdata-identity-cache`, based on `2812f36`. This is a prototype for the
"Needs the owner" question in [ROADMAP.md](../ROADMAP.md); nothing here is merged. The benchmark is in
[src/DevTools/Research/UserDataCache](../../src/DevTools/Research/UserDataCache/README.md).

Markers: [C] confirmed here (run or read, with file:line or URL), [S] secondary, [U] unconfirmed.

## Recommendation

**Do not adopt it, not even as an option:** the weak table saves 56 bytes per conversion of a known object
but takes 0.93x to 1.21x the time of making a new userdata, 1.7x to 2.1x for an object seen for the first
time, and on .NET it keeps dropped scripts alive, while a host that passes one object often can already keep
its `DynValue` and save the same 56 bytes and 36 to 46% of the call time.

## What was built

`ScriptOptions.UserDataCache`, off by default, so every number below comes from one binary:

| Mode | Storage | Keeps the C# object alive |
|---|---|---|
| `None` | today's behaviour: a new `UserData` per conversion | no |
| `WeakTable` | one `ConditionalWeakTable<object, UserData>` per script | no |
| `Recent` | a direct-mapped array of 256 `UserData` per script, indexed by identity hash | yes, up to 256 objects |

- [C] The cache sits where a conversion makes its `UserData` (`ClrToScriptConversions.ObjectToValue`), after the
  type checks and the descriptor lookup. It covers arguments from C#, method results, fields, properties and
  table conversions (`Interop/Converters/UserDataCache.cs`).
- [C] Lookup is by reference. Structs are not cached: each conversion boxes a new object.
- [C] `UserData.Create(object)` takes no script, so it still makes a new userdata. So do the `io` and `dynamic` modules, which use it.
- [C] An entry counts only while its descriptor is the one the type has now. An object known by a registered
  interface gets a new userdata after its class is registered.
- [C] The interpreter DLL grows by 1,024 bytes (470,016 to 471,040, including the fix described under
  "A bug found on the way").

## Numbers

Intel Xeon 2.10 GHz, 4 cores, Linux x64. Runtimes: .NET 8; Mono 6.8 (SGen collector); Unity's Mono
(`unity-mono` 2026-02-24.3, the build the `Dockerfile` pins) with the Boehm collector, which is what Unity's
editor runs. 15 interleaved rounds of about 100 ms per case and mode. The run held
`/tmp/moonsharp-heavy.lock`, so no NativeAOT build ran beside it, but other work did: a fuzzer, .NET builds
and unit suites (load average 7 to 13). Single rounds are therefore noisy; the medians of the A/A column
stay within 0.99 to 1.04.

"Weak" and "Recent" are the median of the per-round ratios to "off"; below 1 is faster. Ranges are the
minimum and maximum round.

### Bytes per operation

Counted with `GC.GetAllocatedBytesForCurrentThread` over 2,000,000 operations, one process per mode.

| Case | .NET 8: off / weak / recent | Mono 6.8: off / weak / recent |
|---|---:|---:|
| `Script.Call(fn, obj)`, same object | 88 / 32 / 32 | 96 / 40 / 40 |
| typed call, same object | 56 / 0 / 0 | 56 / 0 / 0 |
| typed call, 100 objects in turn | 56 / 0 / 15 | 56 / 0 / 2 |
| typed call, 1,000 objects in turn | 56 / 0 / 55 | 56 / 0 / 56 |
| typed call, new object every time (24 bytes are the object) | 80 / 119 / 80 | 80 / 91 / 80 |
| typed call, struct | 88 / 88 / 88 | 88 / 88 / 88 |
| property that returns the same object | 56 / 0 / 0 | 56 / 0 / 0 |
| method that returns `this` | 56 / 0 / 0 | 56 / 0 / 0 |
| method that returns a new object | 80 / 119 / 80 | 80 / 85 / 80 |
| typed call, `DynValue` kept by the host | 0 / 0 / 0 | 0 / 0 / 0 |

Unity's Mono has the counter but it always answers 0; its collection counts below show the same pattern.

### Time per operation

.NET 8:

| Case | Off, ns | A/A | Weak | Recent |
|---|---:|---:|---:|---:|
| `Script.Call`, same object | 198 | 1.01 (0.73 to 1.21) | 0.97 (0.68 to 1.21) | 0.95 (0.64 to 1.36) |
| typed call, same object | 186 | 1.00 (0.86 to 1.11) | 0.96 (0.81 to 1.10) | 0.92 (0.78 to 1.05) |
| 100 objects in turn | 185 | 1.00 (0.90 to 1.03) | 1.01 (0.93 to 1.04) | 1.04 (0.94 to 1.14) |
| 1,000 objects in turn | 187 | 1.00 (0.97 to 1.06) | 1.03 (0.99 to 1.14) | 1.04 (0.99 to 1.09) |
| new object every time | 192 | 1.00 (0.82 to 1.11) | **2.12** (1.75 to 2.23) | 1.15 (0.92 to 1.25) |
| struct | 173 | 0.99 (0.96 to 1.02) | 1.00 (0.94 to 1.02) | 1.00 (0.95 to 1.03) |
| property, same object | 132 | 1.01 (0.60 to 1.32) | 0.96 (0.58 to 1.04) | 0.91 (0.58 to 1.04) |
| method returns `this` | 181 | 0.99 (0.57 to 1.13) | 0.94 (0.54 to 0.96) | 0.90 (0.52 to 1.16) |
| method returns a new object | 195 | 1.01 (0.66 to 1.12) | **2.05** (1.31 to 2.61) | 1.47 (0.76 to 2.13) |
| `DynValue` kept by the host | **114** | 1.00 (0.96 to 1.05) | 1.00 (0.93 to 1.06) | 1.00 (0.93 to 1.14) |

Mono 6.8, SGen:

| Case | Off, ns | A/A | Weak | Recent |
|---|---:|---:|---:|---:|
| `Script.Call`, same object | 343 | 1.00 (0.93 to 1.02) | 1.12 (1.04 to 1.19) | 1.01 (0.94 to 1.07) |
| typed call, same object | 316 | 1.00 (0.99 to 1.02) | 1.14 (1.11 to 1.18) | 1.01 (0.97 to 1.04) |
| 100 objects in turn | 323 | 0.99 (0.84 to 1.10) | 1.16 (0.80 to 1.66) | 1.01 (0.63 to 1.09) |
| 1,000 objects in turn | 322 | 1.01 (0.67 to 1.79) | 1.21 (0.90 to 1.95) | 1.12 (0.87 to 1.35) |
| new object every time | 370 | 1.00 (0.81 to 1.24) | **1.84** (1.51 to 2.15) | 1.10 (0.87 to 1.18) |
| struct | 320 | 1.00 (0.89 to 1.04) | 1.00 (0.88 to 1.06) | 1.01 (0.99 to 1.23) |
| property, same object | 261 | 0.99 (0.90 to 1.38) | 1.15 (0.95 to 1.30) | 1.00 (0.84 to 1.15) |
| method returns `this` | 340 | 1.01 (0.73 to 1.26) | 1.13 (0.87 to 1.72) | 1.01 (0.71 to 1.05) |
| method returns a new object | 393 | 1.00 (0.86 to 1.08) | **1.88** (1.67 to 2.04) | 1.09 (0.98 to 1.17) |
| `DynValue` kept by the host | **203** | 1.01 (0.88 to 1.15) | 1.02 (0.78 to 1.28) | 0.99 (0.78 to 1.14) |

Unity's Mono, Boehm:

| Case | Off, ns | A/A | Weak | Recent |
|---|---:|---:|---:|---:|
| `Script.Call`, same object | 516 | 0.99 (0.63 to 1.12) | 0.97 (0.65 to 1.46) | 0.84 (0.58 to 1.14) |
| typed call, same object | 393 | 1.04 (0.95 to 1.17) | 0.94 (0.85 to 1.14) | 0.80 (0.71 to 0.87) |
| 100 objects in turn | 346 | 0.99 (0.86 to 1.03) | 0.96 (0.85 to 1.13) | 0.90 (0.76 to 0.91) |
| 1,000 objects in turn | 331 | 1.00 (0.99 to 1.02) | 1.02 (0.90 to 1.10) | 1.04 (0.92 to 1.10) |
| new object every time | 392 | 1.01 (0.99 to 1.15) | **1.73** (1.69 to 1.83) | 1.04 (1.03 to 1.08) |
| struct | 389 | 1.00 (0.99 to 1.13) | 1.01 (0.99 to 1.18) | 1.01 (0.99 to 1.05) |
| property, same object | 320 | 1.00 (0.91 to 1.02) | 0.93 (0.89 to 0.95) | 0.77 (0.74 to 0.80) |
| method returns `this` | 381 | 1.00 (0.88 to 1.10) | 0.94 (0.73 to 0.98) | 0.79 (0.61 to 0.84) |
| method returns a new object | 464 | 1.00 (0.86 to 1.08) | **1.69** (1.44 to 2.02) | 1.04 (0.87 to 1.28) |
| `DynValue` kept by the host | **211** | 1.01 (0.72 to 2.06) | 1.06 (0.96 to 2.19) | 1.03 (0.98 to 1.46) |

- [C] A hit saves little time because the conversion still runs its type checks and looks the descriptor up
  under the registry lock. The kept `DynValue` skips both. A cache asked before them could come closer to the
  kept `DynValue`, but would have to notice every registration and every custom converter. It was not built.
- [C] Mono's table takes a lock per lookup
  ([ConditionalWeakTable.cs, `TryGetValue`](https://github.com/Unity-Technologies/mono/blob/unity-2021.3-mbe/mcs/class/corlib/System.Runtime.CompilerServices/ConditionalWeakTable.cs)).
- [C] The prototype's miss looks the object up twice, once outside the lock and once inside; one lookup less
  would lower the 1.7x to 2.1x somewhat (not measured).

### Collections

Gen 0/1/2 collections in 2,000,000 operations, and the time per operation in that process (median of 5 runs).
".NET 8, 4 MB" sets `DOTNET_GCgen0size=0x400000`, since this machine's default gen 0 budget hides the
difference.

| Case | Runtime | Off | Weak | Recent |
|---|---|---:|---:|---:|
| typed call, same object | .NET 8, 4 MB | 26/0/0 | 0/0/0 | 0/0/0 |
| | Mono 6.8 | 26/0/0 | 0/0/0 | 0/0/0 |
| | Unity's Mono | 92 | 0 | 0 |
| new object every time | .NET 8 | 1/0/0, 192 ns | 2/1/1, 906 ns | 1/0/0, 278 ns |
| | .NET 8, 4 MB | 38/0/0, 187 ns | 38/1/1, 814 ns | 38/0/0, 215 ns |
| | Mono 6.8 | 38/0/0, 360 ns | 37/1/1, 796 ns | 38/0/0, 450 ns |
| | Unity's Mono | 138, 306 ns | 27, 832 ns | 141, 398 ns |

- Boehm has no generations, so Unity's Mono reports one number. The weak table collects less often there [C],
  probably because the table makes the heap larger and Boehm waits for a share of the heap size [U].
- [C] Over 2,000,000 objects in a row the weak table costs 2.2 to 4.7 times the time of no cache, more than in
  the 100 ms rounds above.
- The benchmark's heap is close to empty. A Unity project with a large heap pays more per collection, so
  avoiding garbage is worth more there than these times show. The kept `DynValue` avoids the same garbage.

### Memory and collection time with 100,000 live objects, each converted once

| Runtime | Cache | Managed bytes per object | `GC.Collect()`, ms (range) |
|---|---|---:|---:|
| .NET 8 | off | 0 | 1.5 (1.5 to 1.9) |
| | weak | 82 | 5.3 (5.1 to 7.8) |
| | recent | 0 | 1.4 (1.2 to 1.5) |
| Mono 6.8 | off | 0 | 1.9 (1.8 to 4.9) |
| | weak | 99 | 31.1 (27.3 to 36.4) |
| | recent | 0 | 1.9 (1.8 to 6.5) |
| Unity's Mono | off | 0 | 2.0 (1.9 to 2.1) |
| | weak | 107 | 11.4 (11.2 to 13.3) |
| | recent | 0 | 1.9 (1.8 to 3.6) |

- [C] The 82 bytes on .NET leave out the native handle each entry holds (`DependentHandle`,
  [ConditionalWeakTable.cs:439](https://github.com/dotnet/runtime/blob/v8.0.0/src/libraries/System.Private.CoreLib/src/System/Runtime/CompilerServices/ConditionalWeakTable.cs#L437-L443)).
- [C] The weak table makes a .NET gen 0 collection go from 0.04 to 1.26 ms with 100,000 entries.
- [C] The collection time comes from walking the table: Unity's Mono visits every entry of every table during
  marking ([boehm-gc.c, `mono_push_ephemerons`](https://github.com/Unity-Technologies/mono/blob/unity-2021.3-mbe/mono/metadata/boehm-gc.c#L2074)).

## What a script or host sees

The rows are tests in `UserDataIdentityCacheTests.cs`, run with the cache off and in both modes on .NET 8,
NativeAOT, Mono 6.8 and Unity's Mono. `a` and `b`
are two conversions of the same C# object, for example two arguments of one call.

| Lua | Today | With the cache | Lua 5.2 with one userdata per object |
|---|---|---|---|
| `debug.setuservalue(a, {tag=1}) return debug.getuservalue(b)` | `nil` | the table | the table |
| `return a.Method == b.Method` | `false` | `true` | `true` |
| `return tostring(a) == tostring(b)`, for a custom descriptor whose `AsString` returns null | `false` | `true` | `true` |
| `return a == b`, for a class whose `Equals` denies itself | `false` | `true` | `true` (5.2 compares references before `__eq`) |
| `return a == b`, any other object | `true` | `true` | `true` |
| `return rawequal(a, b)` | `Equals` decides | the same | `true` |
| `t[a] = 1; t[b] = 2; return t[a]` | `2`, one key | the same | `2`, one key |

- [C] Equality and table keys do not change for ordinary objects: scripts already compare userdata by descriptor
  and object (`LuaValue.RawEquals`), and `t[obj]` finds the entry of an earlier conversion.
- [C] Two different objects that are `Equals` keep two userdata, and their own user values.
- [C] The four changes bring MoonSharp closer to Lua. The last column was checked on Lua 5.2.4 with
  `io.stdout` and with a table whose `__eq` returns false.
- [C] With the option forced on as the default (not committed), the unit suite passes in both modes, 1278 of 1279;
  the one failure is the test that the option is off by default.
- [C] In `Recent` mode the user value is not dependable: after 5,000 other objects it is gone, because another
  object took the slot.

  ```lua
  debug.setuservalue(obj, { tag = 'seen' })
  -- 5,000 other objects are converted; then C# passes obj again
  print(debug.getuservalue(obj))   -- WeakTable: the table. Recent: nil
  ```

### Threads

[C] Four threads converting the same 2,000 objects for one script get one userdata per object from the weak table.
The array may give two threads different userdata for one object, never the userdata of another object.

### Lifetime

- [C] The weak table does not keep the C# object alive, on .NET, Mono 6.8 and Unity's Mono. The array does, up to 256 objects.
- [C] **On .NET the weak table keeps scripts alive.** A `UserData` refers to its script once Lua stored a user
  value on it or read a method without calling it (`local f = obj.Method`). The test makes 50 scripts that do
  so on one long-lived object and drops them: all 50 stay for as long as the object lives, on .NET 8 and on
  NativeAOT. With the cache off, or on either Mono, they are collected. This is a known limit of `ConditionalWeakTable` when a value
  refers to its table, open since 2017 ([dotnet/runtime#12255](https://github.com/dotnet/runtime/issues/12255)).
  Avoiding it needs a `UserData` without references to its script, or entries that hold the `UserData` weakly,
  which then lose the user value once Lua drops the userdata. Neither was built.
- [S] Unity fixed a "rare crash when using ConditionalWeakTable" in IL2CPP in
  [2021.3.36f1](https://unity.com/releases/editor/whats-new/2021.3.36f1) (UUM-54316); a
  [Unity forum thread](https://discussions.unity.com/t/conditionalweaktable-getting-corrupted/887298) also
  reports wrong values from `TryGetValue` in IL2CPP builds. The fork supports all of 2021.3.
- [U] IL2CPP itself was not measured: no Unity licence here.

## What a host can do today

An object passed every frame needs no cache. Convert it once and pass the `DynValue`:

```csharp
DynValue player = UserData.Create(playerObject);   // once
fn.Function.Call<DynValue, bool>(player);          // every frame: 0 bytes, 114 ns against 186 on .NET
```

[C] A conversion returns a `DynValue` as it is (`ClrToScriptConversions.TryObjectToSimpleDynValue`), so a
property or method of type `DynValue` can hand out a kept userdata in the same way. The host chooses the objects, their
lifetime and who shares the user value.

## A bug found on the way

[C] `debug.setuservalue` never worked from Lua: it checked argument 1 as the userdata and again as the
table, so every call with a userdata raised "bad argument #1 to 'setuservalue' (table expected, got userdata)".
Only `UserData.UserValue` in C# could set the value, so no script can rely on having stored separate user
values for two conversions of one object. The fix is a commit of its own (`fix(debug): read setuservalue's table from its second argument`)
and does not depend on the prototype.

## Not measured

- The cost of the switched-off option against a build without it: one more test per converted object.
- IL2CPP, NativeAOT times and ARM64.
