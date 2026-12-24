# What threads share, on a processor that reorders stores

Date: 2026-12-24. Base: `fe81104` (`batch/2026-12-24-i`). A `Script` belongs to one thread at a time and "each thread its own" is the
promise ([README](../../README.md)). Registered types, descriptors, caches and converters belong to all of them. x64 shows the
stores of one thread to another in their order, ARM64 need not: a reference to a new object may arrive before the fields
of the object. This note lists each place where shared state changes after it was made, and what was wrong.

**No failure was seen.** The faults come from reading the code and the machine code. .NET, NativeAOT and Mono with its SGen
collector hide those of group A, on ARM64 too. Only IL2CPP code on a real ARM64 processor can show them, and none ran.

## What the runtimes promise

| Runtime | The store of a reference | Read in |
|---|---|---|
| CoreCLR, NativeAOT | [C] `stlr`: after all stores before it | dotnet/runtime v8.0.10, `src/coreclr/vm/arm64/asmhelpers.S` (`JIT_WriteBarrier`), `src/coreclr/nativeaot/Runtime/arm64/WriteBarriers.S` (`RhpAssignRefArm64`); promised by `docs/design/specs/Memory-model.md`, "Object assignment" |
| IL2CPP | [C] a plain `str`. `Il2CppCodeGenWriteBarrier` comes after it, is for the collector, and is empty without the incremental one | Unity 6000.0.85f1, `libil2cpp/codegen/il2cpp-codegen.h:48-54`, `gc/WriteBarrier.cpp`; the C++ of `AddSignature` compiled for `aarch64-linux-gnu` with clang 18 |
| Mono | [C] A barrier (`dmb ish`) before a store into a static field or an array of references. Before a store into a field of an object only if the collector needs write barriers: SGen does, Unity's Boehm collector does when it is incremental | Unity-Technologies/mono `unity-6000.0-mbe` (`e3f5e86f`): `mini/method-to-ir.c:9645-9680` and `:9974`, `mini/mini-gc.c:2650`, `metadata/boehm-gc.c:1322`; mono/mono `main` has the same JIT code |

**Readers need nothing.** They find the fields through the reference, and ARM64 orders a load after the load that gave its address. .NET
promises it in the same document ("Data-dependent reads are ordered"). This does not hold for two separate fields, such as a
version and the data it describes. Those need a barrier on both sides, or one object that holds both.

**`Volatile` on IL2CPP** is a call to a full fence (`dmb ish`) and a plain load or store (`il2cpp-codegen.h:1581-1604`, and `Volatile.Write<T>` in the
generated `GenericMethods` file). So a `Volatile.Write` where something is made is cheap, and a `Volatile.Read` in every call is not.

## The list

"Safe" is a judgement from reading, [C] for the locks and barriers named.

| Place | Written | Read | Before |
|---|---|---|---|
| Overloads: `m_Signatures`, `m_Cache` and its slots, `m_ExtOverloads`, `m_MethodCallback` | by the first calls, no lock | every call, no lock | **half-built object** |
| Overloads: `m_Overloads` | sorted once, under `m_SortLock` | every call, no lock | **half-built object** |
| `DispatchingUserDataDescriptor.m_Members` | when an extension method is found, under a lock | every access, no lock | **half-built object** |
| `DispatchingUserDataDescriptor.m_OperandCallbacks` | first use of an operator, no lock | every operator | **half-built object** |
| `CallbackFunction`: descriptors per method of a delegate | first conversion, no lock | every conversion | **half-built object** |
| `UserData.m_BoundMembers` | `o.Method` without a call | the same | **half-built object**, if a host gives one userdata to several scripts |
| `PerformanceStatistics`: global stopwatches | when statistics are switched on | when a member is compiled | **half-built object** |
| `StandardEnumUserDataDescriptor`: conversions | constructor, or first use for an enum without members | flag functions | **half-built object**, only for such an enum |
| `PlatformAutoDetector`: `bool?` | first use | first use | **two bytes, one of them old**; not on IL2CPP, where it is a constant |
| Overload cache and signatures against their versions | separate fields | separate fields | **old choice under a new version**. A call could also add an old choice to the new cache, where it stays: that needs no reordering, so x64 has it too |
| `CustomConvertersCollection` | host, dictionaries changed in place, no lock | every conversion, no lock | **a dictionary read while it changes**, on x64 too |
| `m_MembersVersion` against `m_Members` | under a lock | no lock | harmless: the thread looks for the method again |
| Type registry, extension methods, delegate factories, module registrations, events, fuzzy names, open files, reference equality of types | under a lock | under the same lock | safe |
| `TypeDescriptorRegistry.s_Recent`, `SourceCode.Lines`, reused argument arrays, compiled getters, setters and calls | `Volatile.Write`, `Interlocked` | through the reference | safe |
| `ClosureDelegates.Version`, number of the extension methods | under a lock | no lock, before the data, which is read under the lock | safe |
| Shape ids, numbers of the memory meter, owner of a running script | `Interlocked` | | safe |
| `[ThreadStatic]` fields (formatter, patterns, table scan, conversions, native depth) | own thread | own thread | safe, none is handed to another thread |
| Generated bindings and Hardwire output | constructor; `readonly` fields or none, registered under the lock | | safe |
| Reference ids | plain `++` | | may repeat between threads, as documented; no torn value |
| Debuggers | locks and `volatile` | | skimmed only [U] |

## What changed

- `Volatile.Write` at each store of the first group.
- The overload cache, its extension methods and the state they were chosen under are one object (`Choices`), which is replaced. A call takes
  it once. A signature carries its own version. This removes the `Volatile.Read` of every overloaded call.
- Converters: a change copies the dictionary, under a lock, and replaces it. A marker in the array of dictionaries is the version. The array itself
  would not do: a cache that keeps it keeps the types of unloaded code. `CoreClrReloadCheck` failed with that and tests it now.
- The conversions of an enum are made in its constructor; the platform question is a `static readonly` field.

## Cost

Instructions per operation on .NET 8, x64, counted with [ClrCalls](../../src/DevTools/Research/ClrCalls/README.md)' `steps.sh`, members through `Reflection`,
two runs of each build. Before is `batch/2026-12-24-j` (`575352e`), after is this branch merged with it:

| | Before | After |
|---|---:|---:|
| `static_int2` | 2,977 / 2,977 | 2,981 / 2,982 |
| `over_int2` | 3,042 / 3,042 | 3,047 / 3,047 |
| `over_object` | 2,809 / 2,809 | 2,730 / 2,730 |
| `index_set` | 2,854 / 2,860 | 2,866 / 2,866 |
| `prop_obj_get` | 1,631 / 1,631 | 1,631 / 1,631 |

An earlier pair of runs moved `index_set` by -89 and `prop_obj_get` by +92, so differences between builds under about 100 can be the JIT's.
Four to twelve instructions of 3,000 are the price of the object that is read first. As IL2CPP code for ARM64 `PerformOverloadedCall`
loses the call to the full fence and has 233 lines of assembly instead of 236. IL2CPP was read, not timed.

## The test

`SharedStateTests` (in the unit suite): 4 to 8 threads with a `Script` each. Every round registers the types again and lets all threads
make the first calls at once: overloads, extension methods, operators, an event, an indexer, an enum, a delegate and a generated
type, on one shared userdata and on their own. The main thread registers another type and sets and removes converters meanwhile.
1.5 seconds in the suite, `MOONSHARP_THREAD_SECONDS=60` for a minute. It is not part of the runs on GitHub's ARM64 machines, whose runtimes
all bring the barrier.

- **Planted faults.** Five stores were moved before the object was filled, with a pause between: `m_Signatures`, a slot of the cache, `Choices`, `m_Members`,
  `m_OperandCallbacks`. The test noticed each in 3 of 3 runs, after 1 to 48 rounds. Two stay in [tools/controls](../../tools/controls/README.md).
- **The base passes too** on x64: 5,442 rounds in 15 seconds without a failure. So the test did not reproduce the old-choice race there.
- **A second test** stores two plain numbers and counts how often another thread sees the second first. 0 on x64. On ARM64 the
  count says whether the processor reorders at all; it does not test MoonSharp.

## The phone test

[PHONE.md](../../src/Unity/PhoneTest/PHONE.md) has four checks, together about ten seconds, for the one place where a missing barrier shows:

- **a planted fault**: a descriptor gets a member after the scripts have it. The check fails if the test does not notice.
- **plain stores**: objects given to other threads without a barrier. The number of half-built ones says whether this phone shows the
  fault at all; 0 of 22 million on .NET, x64.
- **first calls**, twice: MoonSharp's shared state, as in the unit test.

They ran without a phone on .NET 8 and Mono (`src/TestRunners/PhoneCheck`), and with `Script.WarmUp` as IL2CPP code on x64: Unity 6000.0.85f1, stripping
High, built with [UnityLocal](../../src/DevTools/Research/UnityLocal/README.md). There the fault was noticed in round 2, 0 of 12.8 million objects were half-built, and
twice 3,300 rounds of 4 threads passed. Never on a phone.

## Before the threads start: `Script.WarmUp`

Two things are not MoonSharp's stores, and concern every C# program on IL2CPP:

- **Lambdas.** The C# compiler keeps a lambda that captures nothing in a static field at its first use, and IL2CPP stores that plainly: 106
  places in the package, most of `math.*` among them [C]. Two threads that run the same one for the first time at the same moment could
  meet a half-built delegate [U].
- **Static constructors.** The check that IL2CPP writes before a static field reads "finished" and then the field, without a fence
  (`il2cpp-codegen.h:997`) [C]. Whether a processor shows the old field after the new flag was not tried [U].

So `Script.WarmUp` does both once, before threads start: it runs the static constructors of all types in the library, and a script that
uses `math`, `bit32`, enum flags, an overloaded method, conversions and formats. Looked at by reflection afterwards on .NET 8, the
lambdas that were not cached are those that run under the lock of the type registry, compile code (never on IL2CPP), or belong to debuggers,
`ToString`, Hardwire and calls that only a host makes. All 27 types that the library asks `TypeOf<T>` for were reached.

The first `WarmUp` took 11 ms as that IL2CPP code and 110 ms on .NET 8; a second one 1 and 2 ms. Before, it took 25 ms on .NET 8 and did much less.

**What a second thread can still hit first:** the static constructors of `ClrToScript<T>`, `ScriptToClr<T>` and `TypeOf<T>` for a type of the game
(typed calls such as `Closure.Call<Enemy, int>`), because `WarmUp` does not know those types.

## What is left

- **IL2CPP code on a real ARM64 processor**: the phone test above.
- **`AddMember`, `RemoveMember` and `AddOverload`** change a descriptor in place. Their documentation and [registration.md](../registration.md) say to finish a
  descriptor before scripts on other threads use it.
- **The length of a table without an owner**, read by several threads: [ROADMAP](../ROADMAP.md), from `fix/review-findings-3`.
