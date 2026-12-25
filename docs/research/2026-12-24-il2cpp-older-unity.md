# IL2CPP of Unity 2021.3 and 2022.3

2026-12-24, branch `fix/il2cpp-2021`, based on `batch/2026-12-24-i` at `fec62343`. Everything that ran as IL2CPP code before ran with the tools
of Unity 6000.0 (one early run of the suite with 2021.3 aside), while the package says 2021.3 and later. This is the test suite, the samples and
the [soak](../../src/DevTools/Soak/README.md) with the linker, il2cpp, libil2cpp and class libraries of 2021.3.45f2 and 2022.3.62f3, the newest
public patches, and with 6000.0.85f1 beside them. Linux x64, no engine, no editor, no licence:
[UnityLocal](../../src/DevTools/Research/UnityLocal/README.md). Marks: [C] confirmed by a run or by reading the code, [U] unconfirmed.

## Result

[C] With the fixes below:

| Unity | Stripping | Suite: passed, failed, skipped | Samples | Soak, 300,000 frames beside 60 MB of other objects |
|---|---|---|---|---|
| 2021.3.45f2 | Low | 1996, 5, 80 | 21 of 21 checks | 90.2 to 92.0 MB, last 91.7 |
| 2021.3.45f2 | High | 1996, 5, 80 | 21 of 21 checks | 90.2 to 91.9 MB, last 91.3 |
| 2022.3.62f3 | Low | 1997, 4, 80 | 21 of 21 checks | 90.4 to 92.0 MB, last 91.9 |
| 2022.3.62f3 | High | 1997, 4, 80 | 21 of 21 checks | 90.2 to 91.9 MB, last 91.7 |
| 6000.0.85f1 | Low | 1998, 3, 80 | 21 of 21 checks | 90.1 to 91.9 MB, last 91.9 |

After the merge of `batch/2026-12-24-j` at `3b060dae` the suite ran once more, at Low and High: 2,048 passed, 5 failed and 86 skipped on 2021.3, and 2,049, 4 and 86
on 2022.3. The failures are the same.

The failures are the runtime's or the test's:

| Test | Unity | Why |
|---|---|---|
| `Interop_Event_SubscribedSenderCanBeCollected` | all | The collector scans the stack conservatively and keeps the sender |
| `StringFormat_MatchesGoldenFile` | all | The sign of nan |
| `AppendMode_OpensAPipe` | all | The test starts `mkfifo`; `Process.Start` fails there |
| `Errors_Get_OriginalException` | 2021.3, 2022.3 | Fixed since. The stack trace of a C# exception lacked the method that threw it: an exception filter that says no loses it, see below |
| `Issue291_CompiledExpressionDelegateIsCallable` | 2021.3 | The test compiles an expression tree over `int` itself. Calling it fails without MoonSharp too; one over `string` works |

80 tests skip themselves, most of them because IL2CPP does not count allocated bytes.

**The soak.** This collector moves no objects and counts partly filled blocks as used, so its number goes up and down by 1 to 2 MB beside a heap of 90 MB, and
300,000 frames can look like 2 bytes per frame. The program of 2022.3 at Low ran 1,500,000 frames as well: -0.12 bytes per frame, 90.9 MB after 50,000 frames
and 91.2 after 1,450,000. The event table (`fix/event-table`) stays flat on the older versions too.

**The lost stack trace** [C]. This table said at first that the method is missing when it does nothing but throw. That was wrong. il2cpp of 2021.3.45f2 and 2022.3.62f3 turns
`catch (Exception e) when (Look(e))` into a C++ catch, and where the filter says no it raises the exception with `IL2CPP_RAISE_MANAGED_EXCEPTION`, as if it were new: the trace starts
there. A program without MoonSharp, by what stands between the `throw` and the handler:

| Between them | 2021.3, 2022.3 | 6000.0 |
|---|---|---|
| nothing, `finally`, a `catch` of another type, `catch { throw; }`, `ExceptionDispatchInfo` | kept | kept |
| a filter that says no | lost | kept |
| `ExceptionDispatchInfo`, then a filter that says no | kept | kept |

In 6000.0 il2cpp itself is another one, no flag: it runs the filter inside the C++ catch, and a filter that says no ends in `throw e;`.

MoonSharp has such filters wherever an exception leaves a script. Of 29 ways through a script (callbacks, delegates, generated bindings, reflection, coroutines, metamethods, `gsub`, `sort`,
calls from C#; with register code and without) 4 kept the method that threw. In these players only, the innermost loop now catches a C# exception and throws it again with
`ExceptionDispatchInfo`, whose trace the filters outside keep, and two filters between C# functions are catch blocks. 29 of 29 keep the method on both versions. There a filter
runs no earlier than a catch block, so the order stays. The native stack for 190 levels through C#, 2022.3, x64, in steps of 4 KB:

| Through | before | after |
|---|---:|---:|
| `ScriptExecutionContext.Call` | 321 KB | 318 KB |
| generated bindings | 329 KB | 333 KB |
| `string.gsub` | 516 KB | 520 KB |
| `coroutine.wrap` | 389 KB | 389 KB |

## What was ours, and is fixed

| What a game would have seen | Unity | Cause |
|---|---|---|
| A script passes a Lua function as `Action<int>`; the player throws `ExecutionEngineException` when the game calls it | 2021.3 | No code for the generic bridge over value types, before full generic sharing. The check for that made the delegate and did not call it, and only the call fails there. Now it is a script error at the conversion, with the fix in its text |
| A script leaves out `Fruit? f = Fruit.Plum`; C# gets a random number, such as -1397087744 | 2021.3, 2022.3 | `Parameter::GetDefaultParameterValueObject` boxes a buffer that nothing wrote when the parameter is a nullable enum. Unity 6 repaired it. The value cannot be read, so it is a script error now |
| A script calls a generic extension method whose constraints the type does not meet: `ExecutionEngineException`, `MethodAccessException` or `MissingMethodException`, which `pcall` does not catch | all | `MakeGenericMethod` checks no constraints on IL2CPP. MoonSharp checks them there itself |
| The test assembly does not compile in any Unity version | all | A test of the same day used `LoadStringAsync`, which the package does not have |

The first three are about types without generated bindings; the source generator's code has none of them. All of it is under `ENABLE_IL2CPP`, so
the DLL is the same as before.

Some tests failed or passed for the wrong reason. A fixture left `List<int>` registered, which only the order of the tests on IL2CPP showed. And seven tests
read `GC.GetAllocatedBytesForCurrentThread`, which is there on IL2CPP and has no code (next section); they skip there now. A test that asks for the sign of 0/0 got the answer of the C++
compiler, which divides constants itself, and not that of the processor.

## What il2cpp cannot convert

One instruction that il2cpp does not know stops the build of the whole game. To find them, 40 small programs, each with one unusual IL
instruction, went through the linker and il2cpp of both versions, and those that converted were compiled and run [C]:

| Instruction | In C# | 2021.3.45f2 | 2022.3.62f3 |
|---|---|---|---|
| `refanyval` | `__refvalue` | no | yes |
| `arglist` | `__arglist` | no | no |
| `jmp` | none | no | no |
| `ckfinite` | none | no | no |
| `calli` to an instance method | none; function pointers are static | no | no |

The rest converts and gives the right value on both, among them `mkrefany`, `refanytype`, static and unmanaged `calli`, `cpblk`, `initblk`, `localloc`,
`tail.`, `volatile.`, `unaligned.`, exception filters and fault blocks. Not tried: instructions together with generic sharing, and what a library
itself lacks, such as `System.Reflection.Emit`.

`src/TestRunners/Il2cppInstructions` searches the interpreter, the tests and the debugger for these five, compiled with the defines of an IL2CPP player
of 2021.3. CI runs it; it needs nothing of Unity's. There are none today. A planted `__refvalue` fails it.

**When il2cpp itself crashes, run it again first.** With 6000.0.85f1 at High the converter ended once with a segmentation fault inside `memcmp` in the tool.
The same command on the same files then worked [C], and it did not come back. Why is not known [U].

## The rest of the exception filters (2026-12-25)

[C] The next batch lost the method again: a new filter lay deeper than the loop that captures the trace. `Il2cppInstructions` now also counts the exception
filters of the interpreter, compiled with `ENABLE_IL2CPP` and without `UNITY_6000_0_OR_NEWER`, against a list with reasons. A new one fails CI.

[C] Of 39 ways through a script, 7 more lost the method on 2022.3.62f3, with both engines: a custom converter that throws (function and method), a C# function
as the handler of `xpcall` (2), as `__close` after an error and in `coroutine.close`, and as `__tostring` in `string.format`. Before that, a coroutine whose body
is a C# function did, in three forms. After the repair all 39 keep it. 27 filters are left; the list says why each takes no trace. Those around files,
module loaders and awaited tasks were read, not measured [U].

## Functions of no size in libil2cpp

A build of a probe ended the whole process in the middle of the suite, always in the same test: an exception that C# catches went through
`FieldInfo.SetValue`, and the C++ runtime found no handler. The build of the suite itself did not do that.

[C] libil2cpp marks what it does not implement with `__builtin_unreachable`, and clang makes functions of zero bytes of some (`RuntimeFieldInfo::ResolveType`,
seven in that program). Such a function has the address of the next one, here `RuntimeFieldInfo::SetValueInternal`, and an entry in the table for unwinding
as well. When the search finds the empty entry first, the frame has no unwind information and the exception ends the process. Which of the two is found depends on the size of the whole table.

`il2cpp/build.py` compiles with `-mllvm -trap-unreachable` now, so every function has a size, and a call of a missing one stops the program where it happens.
Whether Unity's own builds have this is not known [U]: their compiler and linker are others.

## Not run

The engine, the editor, phones, ARM64 with these versions, Medium and Minimal stripping, the Mono of these versions, macOS, Windows, `PhoneTest`.
