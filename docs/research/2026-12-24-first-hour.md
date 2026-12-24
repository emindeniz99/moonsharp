# The first hour of a new user

Date: 2026-12-24. Branch: `fix/first-hour`, walked at `00f48a07`. Machine: 4-core Linux x64 VM. Every walk started with an
empty HOME, a minimal environment and a fresh clone, and followed README.md and `docs/` to the letter. All of it was run
here [C]; no Unity editor and no player ran.

## The walks

Times include downloads.

| Walk | Commands | Time | What was not written, or went wrong |
|---|---|---|---|
| Tools | `mise install` | 19 s, 5 s for the second try | 3 of 8 clean installs failed: two installs write and run one `dotnet-install.sh`. Fixed (`jobs = 1`) |
| Build and test | the README's | 13 s, 66 s | nothing; 1988 of 1988 |
| .NET app | `dotnet new console`; `dotnet add package MoonSharp` | 2 s, 3 s | The README had no way to use the library. The badge led to upstream's 2.0.0, which installs without a word. Written |
| | `dotnet pack`, add from the folder | 10 s, 5 s | The version is `0.0.0-alpha.0.463`: without `--prerelease` NuGet refuses it. Written, with a version of one's own |
| Unity | `stage-local-package.sh`, `npm pack` twice | 11 s | needs `rsync`, as written. The package's README named a folder of the packer's machine, `package.json` the wrong licence. Fixed |
| | compile, split by assembly definition: interpreter, debugger, importer, the game | 7 to 9 s each | 2021.3.45f2 and 6000.0.85f1, editor and player: no error, also with the source generator and a class of the game. A game with its own assembly definition must add the reference. Written |
| Source generator | project reference, `[MoonSharpUserData]`, `RegisterAll()` | 4 s | worked at once. The NuGet package does not have it. Written |
| Command line | build and run both | 5 s, 3 s | No document said how to run them. No limits, and a misspelled option was a file name. Fixed and written |
| Worker protocol | requests on stdin | 1 s | `"memorylimit"` made a context **without a limit** and answered "ok". Fixed, in the browser API too |
| Java client | native builds, `mvn install`, an app of one's own | 20 s, 10 s, 8 s | The page showed only the in-process API, not the default worker, and not how to get the client. A wrong path gave "Stream closed". Fixed and written |
| Browser | `npm ci`, `tsc`, workload, publish | 4 s, 25 s, 32 s | Without the workload the build says which command to run. Nothing said how to open the page: as a file it says "Starting the .NET runtime…" for good. Written, in the page too |

## Ten mistakes of a beginner

"Now" is after the branch.

| Mistake | What the user saw | Did it help? | Now |
|---|---|---|---|
| Type not registered | cannot convert clr type Player; for `typeof(Player)`: System.RuntimeType | no | names the type and `UserData.RegisterType` |
| ... with `UserData.Create` | null, then "attempt to index global 'p' (a nil value)" in the script | no | the same; written in the README |
| Private member | cannot access field secret of userdata\<Item> | half | "it has no public member of that name" |
| Too few arguments | cannot convert a void to a clr type System.Int32 | no | "(is an argument missing?)" |
| ... in the first call after an extension type was registered | function call doesn't match any overload | no | as above |
| Too many arguments | nothing, they are dropped | as Lua | the same |
| `require` without paths | module 'util' not found: no field package.preload['util'] | no | "no path to search: set ModulePaths of the script loader" |
| `print` in Unity | the Console (read in the code, not run) | yes | written |
| Script error without `try` | .NET: the message without the line | no | the stack trace has the lines of the script |
| Coroutine from C#: `Call` of a function that yields | attempt to yield from outside a coroutine | half | the same; written |
| ... `Call` of a coroutine | function is not a function and has no __call metamethod | no | names the type and `Coroutine.Resume` |
| Dictionary or list | works on a copy; C# does not see a change | no | the same; written |
| Async function | cannot convert clr type System.Runtime.CompilerServices.AsyncTaskMethodBuilder... | no | "a script cannot wait for an async function" |
| Second thread | Cannot enter the same MoonSharp processor from two different threads | half | "Use one Script for each thread, or a lock" |

## Samples of the documentation

There was no check. `src/TestRunners/DocSamples` compiles and runs those of README.md and `docs/*.md`: 59 pass, 11 do not run
there (four need objects of C#, two show generated code, three are plain text, two are Java, which `DocSamplesTest` compiles).
At the start two C# samples did not compile as printed: [safe-scripts.md](../safe-scripts.md) and
[luacats.md](../luacats.md) left out a `using`. Shell commands are not run, only the paths in them are checked.

## Left, by how many users it stops

1. **NuGet.** Every .NET user who types `dotnet add package MoonSharp` gets the original project. The packages of this fork
   have the same name and name upstream's repository. A name of its own and a release are the owner's.
2. *Done on `fix/first-hour-left`.* **Unity showed an uncaught script error without its line**, since Unity prints `Message` and
   `StackTrace` ([C] `StackTraceUtility.ExtractStringFromExceptionInternal` in
   [Unity's published source](https://github.com/Unity-Technologies/UnityCsReference/blob/2021.3/Runtime/Export/Scripting/StackTrace.cs)).
   `StackTrace` starts with the calls of the script now. The console makes a link of `) (at file:line)` ([C]
   `ConsoleWindow.StacktraceWithHyperlinks` in the same source).
3. **`require` in a new .NET project finds nothing.** `ModulePaths` could be `?.lua` by default, as in the command line. But then a
   script can load files that the host did not name.
4. **`UserData.Create` returns null** for a type that is not registered. An exception would show the mistake where it is.
5. **Lists and dictionaries are copies**, and nothing says so when a script writes to one.
6. **The source generator is not in the NuGet package.** .NET users on NativeAOT need the source.
7. *Done there.* **An exception of the host's own function** ("db down") had no position in the script; it is in `Exception.Data`.
8. *Done there.* **`moonsharp script.lua a b`** took no arguments for the script, and had no limits.
9. **A change to documentation only runs no CI**, so a broken sample shows in the next change of code.
10. *Done there.* **The playground** had no button that just runs a script, and no choice of Luau's syntax.
