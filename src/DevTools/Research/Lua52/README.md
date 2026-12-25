# Lua 5.2 conformance tools

The runner and fuzzers behind [lua52-conformance.md](../../../../docs/research/lua52-conformance.md). The
differential cases, `run_fork.sh`, `compare.py` and the official-suite rewriter (`suite/soften.py`,
`suite/workarounds.txt`) live with the tests in
[src/MoonSharp.Interpreter.Tests/Lua52Differential](../../../MoonSharp.Interpreter.Tests/Lua52Differential).
The unit runners run every case (`Lua52DifferentialGuardTests`) and compare its result with `expected/` and
`known-differences.txt`; a fix removes its line there, and the failure message names it.

| File | What it does |
|---|---|
| `msrun/` | The console runner the note shows: runs one Lua file with `CoreModules.Preset_Complete`, a file-system script loader and an `arg` table; exit 1 and `MSERR` on a Lua error, exit 2 and `MSCRASH` on any other exception |
| `fuzz/` | Library fuzzer: calls every library function and file method with combinations of odd arguments under `pcall` and prints each CLR exception that reaches the host (`CRASH` lines). `fuzz <name>` runs one function; `fuzz string.format` adds every flag, width, precision and conversion |
| `difall.sh` | Runs every differential case file with `msrun` and prints `compare.py`'s totals |
| `fmtdiff.lua` | One line per `string.format` case (conversions, flags, widths, precisions, values); run on `lua5.2` and on the fork and diff the outputs |
| `bitfuzz.lua` | Every `bit32` function on a grid of values, with and without a third argument; diff as above |
| `files/` | `run.sh <lua> <msrun.dll> [seed] [cases]`: random files with random operations on them, and `os.date` and `os.time` in five time zones |

The projects reference this repository's interpreter and are standalone: no solution, test runner or
Dockerfile builds them.

## Inputs

- `lua5.2` from the distribution (`apt install lua5.2`; the note used Debian's 5.2.4).
- For the official suite: `lua-5.2.2-tests.tar.gz` from <https://www.lua.org/tests/>, checked against
  SHA-256 `07c1071c66d9cb4dc80200ed430fc21ebbbccf1f55148b87eb0b9522932e4eb6` and unpacked into its own
  folder. It is not committed.

## Build and run

From the repository root:

```sh
l=src/DevTools/Research/Lua52
mise exec -- dotnet build -c Release $l/msrun -o /tmp/l52/msrun
mise exec -- dotnet build -c Release $l/fuzz -o /tmp/l52/fuzz

# Differential cases (writes Lua52Differential/observed/)
mise exec -- $l/difall.sh /tmp/l52/msrun/msrun.dll

# Fuzzer: every function, then one. It writes fuzz.tmp in its working directory; run these two
# and the suite lines below in a shell where mise is active (`eval "$(mise env)"` in the repository root).
(cd /tmp/l52 && timeout 1800 dotnet fuzz/fuzz.dll > fuzz.txt)
(cd /tmp/l52 && timeout 1800 dotnet fuzz/fuzz.dll string.format > fuzz-format.txt)

# string.format and bit32 against lua5.2
lua5.2 $l/fmtdiff.lua > /tmp/l52/fmt-lua.txt
timeout 600 mise exec -- dotnet /tmp/l52/msrun/msrun.dll $l/fmtdiff.lua > /tmp/l52/fmt-ms.txt
diff /tmp/l52/fmt-lua.txt /tmp/l52/fmt-ms.txt | head
lua5.2 $l/bitfuzz.lua > /tmp/l52/bit-lua.txt
timeout 600 mise exec -- dotnet /tmp/l52/msrun/msrun.dll $l/bitfuzz.lua > /tmp/l52/bit-ms.txt

# Official suite: rewrite, then run each file from its folder with both interpreters
python3 -I src/MoonSharp.Interpreter.Tests/Lua52Differential/suite/soften.py <lua-5.2.2-tests> /tmp/l52/suite \
  src/MoonSharp.Interpreter.Tests/Lua52Differential/suite/workarounds.txt
(cd /tmp/l52/suite && timeout -k 5 300 lua5.2 strings.lua; timeout -k 5 300 dotnet ../msrun/msrun.dll strings.lua)
```

`fmtdiff.lua` takes one conversion letter as an optional argument (`fmtdiff.lua d`). `msrun` and
`difall.sh` print their usage when called without arguments. Give every run a timeout: a crash or hang is a
finding.

## Random library calls

`programs/library.py` writes one Lua file with thousands of calls of the standard library, runs it on both
interpreters and shows what differs, the shortest first
([the 2026-12-24 note](../../../../docs/research/2026-12-24-lua52-library-calls.md)). Results and error messages both
count. The kinds are `format`, `pattern`, `string`, `tonumber`, `literal`, `tostring`, `math`, `bit32`, `table`,
`base`, `os` and `nested` (calls inside calls and callbacks).

```sh
# Short mode, about a minute: five seeds of 50,000 calls each. A seed always gives the same file.
for seed in 1 2 3 4 5; do OUT=/tmp/l52 python3 $l/programs/library.py run lua5.2 /tmp/l52/msrun/msrun.dll $seed 50000; done

# Only some kinds, with 20 differences of each; the documented ones too with ALL=1
SHOW=20 python3 $l/programs/library.py run lua5.2 /tmp/l52/msrun/msrun.dll 6 20000 pattern,nested
```

The generator leaves out arguments that the two read differently on purpose, such as numbers in places where
their text would show, and `documented` in the file lists the known differences that remain. An `msrun.exe` (a
`net45` build of `msrun/Program.cs`) runs on Mono, whose last digits of long numerals and `math.sin` of large
numbers are ignored. The exit code is 1 when something differs.

## Random use of files

`programs/files.py` does the same for `io`, `os.rename`, `os.remove`, `os.tmpname` and `os.getenv`: sequences of
calls on one or two handles, the default files, every mode and wrong arguments. It compares the results, the error
messages and the bytes of every file in the end. It writes only into its own folders under `OUT` and removes them
(`KEEP=1` leaves them).

```sh
# Short mode, about a minute: three seeds of 10,000 cases each, some 90,000 calls a seed
for seed in 1 2 3; do OUT=/tmp/l52 python3 $l/programs/files.py run lua5.2 /tmp/l52/msrun/msrun.dll $seed 10000; done

# Only some kinds: file, two, default, open, tmpfile, os
OUT=/tmp/l52 SHOW=20 python3 $l/programs/files.py run lua5.2 /tmp/l52/msrun/msrun.dll 7 5000 default,os
```

It leaves out these known differences:

- text mode reads UTF-8 and `"\r\n"` as one line end, so contents with `"\r"` or bytes above 127 are read in binary mode;
- Lua 5.2 cuts a line at a NUL, so a case has NULs or reads lines;
- C wants a `seek` between a read and a write, so there is one;
- `"*n"` does not read `inf` and `nan`;
- `os.execute` runs nothing on Linux and macOS, nor on .NET Core anywhere: `os.execute()` is true and
  `os.execute("true")` is nil;
- a path through a file gives "No such file or directory", in C "Not a directory", and `os.remove` and `os.rename` do
  not take folders.

## Random programs

`programs/` compares whole programs, as [the 2026-12-23 note](../../../../docs/research/2026-12-23-lua52-random-programs.md)
describes:

| File | What it does |
|---|---|
| `programs/programs.py SEED COUNT` | Prints big programs: closures, goto, metamethods, coroutines, errors |
| `programs/kinds.py SEED COUNT [kind,...]` | Prints small programs of one kind: `constfold`, `forloop`, `lexprog`, `order`, `va`, `meta`, `scope`, `loadp` |
| `programs/chunks.py SEED COUNT`, `programs/chunks.lua PROGRAMS [split]` | Random functions that call each other, and a runner that loads each into a chunk of its own. The other generators put a program into one chunk, so they cannot see a mistake about the chunk of a caller |
| `programs/tracebacks.py SEED COUNT` | Coroutines that die of an error below random calls, and `debug.traceback` of each. 6,000 were the same as Lua 5.2.4's on 2026-12-24 |
| `programs/harness.lua` | Runs each program of a file in its own environment, with a limit on steps, and prints what it did |
| `programs/run.sh` | Runs a file on Lua, on MoonSharp and on MoonSharp from bytecode, and shows the shortest programs that differ |
| `programs/pair.sh OLD NEW FIRST LAST` | Random programs of the seeds `FIRST` to `LAST` on two builds of `msrun.dll`, from source and from bytecode, error positions included |

```sh
python3 $l/programs/programs.py 1 2000 > /tmp/l52/programs.txt
$l/programs/run.sh lua5.2 /tmp/l52/msrun/msrun.dll /tmp/l52/programs.txt 10
```

The comparison ignores the documented differences in number text and message wording. `NONAMES=1` also ignores
the variable names in messages, and `NOSYN=1` the text of syntax errors. The
line of an error has to be Lua's, except where MIGRATING.md lists a difference (`same` in `compare.py`).

### Every way to run a program

| File | What it does |
|---|---|
| `programs/deep.py SEED COUNT [kind,...]` | Prints programs around what the VM does in one step: `fields`, `library`, `results`, `yields`, `gotos`, `closures`, `assign`, `travel`, `tails`, `numbers`, `errors`, `logic`, `big`, `varargs`, `moves`, `lists`, `wide`. A comment above each kind says what it has. `BROKEN=1` breaks statements over several lines |
| `programs/modes/` | Runs each program in one process from source, from bytecode, without fused instructions, in a coroutine that `AutoYieldCounter` interrupts every few instructions, stopped at a random instruction, with stacks that move at every push, with garbage in the free slots of the stack, with fused instructions turned on and off at random, with C# functions in between, with an interrupt handler that runs Lua, and with an `AutoYieldCounter` on every coroutine of the program. All have to print the same, positions with columns included |
| `programs/border.py SEED COUNT` | Programs that go between Lua and C# in every expression: properties, indexers, operators, overloads, events, delegates and callbacks of `modes/Border.cs`, which call Lua first now and then, so that the stack moves under the caller. For `modes`, not for Lua. `LUA_VERSION=5.5` adds integers, `<close>` and `global`; `REFLECTION=1` runs the C# side without compiled access |
| `programs/split.py` | Rewrites the programs it reads so that with `SPLIT=1` `modes` loads each function as a chunk of its own, at its place and with its upvalues: every call, return, error and resume goes from one chunk to another. With `SPLIT=mixed` every other one is stack code, and both engines call each other |
| `programs/shrink.py MODES.DLL PROGRAMS NUMBER MODE` | Makes a program that differs in that mode (`measured`, `yield`, `tight`, ...) smaller, a few hundred cuts in one run |
| `programs/luau.py SEED` | Rewrites the programs it reads in Luau's syntax (compound assignment, `continue`, `if` expressions, strings in backticks, `//`, numerals, types) so that they mean the same. With `LUAU=1`, `modes` turns `LuauFeatures.All` on, and the output has to be what Lua 5.2 prints for the original |
| `programs/luau_pairs.py SEED COUNT` | For what `luau.py` cannot write: targets with calls, `//` and compound assignment on objects, strings with `__tostring`, `continue` in every loop. Each runs next to its long form with every call logged, and a line `DIFFERENT` is a bug |
| `programs/luau_loops.py SEED COUNT` | Loops over tables and `__iter` in Luau, with what may change the table under them. `luau_harness.lua` runs them on the real `luau`, `modes` with `LUAU=1` here |
| `programs/scripts/` | Two `Script`s that get each other's functions, coroutines and tables and use them in every way. Only script errors may come of it, and both scripts have to work as before |
| `programs/tables/` | `tables SEED ROUNDS`: random stores, losses, loops and removals on three tables, from Lua and from C#, against a plain list with the rules that `Table` documents: contents, order, length, `next`. A third of the rounds have a memory limit: a store that is refused changes nothing. `LUA_VERSION=5.5` runs them with integers and floats |
| `programs/reload/` | `reload [seed] [rounds]`: a host that loads new versions of a module while Lua and C# still hold parts of the old ones: functions, closures, coroutines in every state, objects, delegates, exceptions. Each part has to go on with its own version, the code of a version has to be there as long as something needs it and no longer, and what it keeps has to be measured |
| `programs/lua.sh` | Runs a file on Lua 5.2 and goes on after a program that crashes it |
| `programs/syntax.py SEED COUNT < programs.txt` | Texts for the parser: long lists, deep nesting, chains of operators, the programs it reads, with other blanks, line ends and comments between the tokens, most of them broken. `GIVEN=1` keeps the programs whole, for `harness.lua` |
| `programs/loads/`, `programs/loads.lua` | Loads each text and writes "ok" or the error, as `loads.lua` does on the real Lua. `DUMP=1` writes a hash of the bytecode and the columns of errors: with `-p:Repository=<checkout>/` it compares the parsers of two versions |
| `programs/damage/`, `programs/load.lua` | Changes tokens and characters of programs, loads and runs them, and reports every exception that is no script error; then compares with Lua which of them load |
| `programs/quick.sh lua5.2 [seed]` | All of it with a few programs of each kind, in about a minute on four cores. Exit 0 when nothing differs, 1 when something does, so it can be a check: without a seed it runs the same programs each time. Use new seeds to look for bugs |
| `programs/limits.py`, `programs/limits/` | Programs that hold much memory in one of 80 kinds of values or do long work in one instruction, inside a sort, a gsub, a metamethod, a coroutine, a pcall, a C# callback or a load. Each runs free, and then under a random memory limit and stopped at a random instruction, report of work or moment. Checked: the output is a prefix, the same `Script` runs the next program as a new one does and keeps nothing, the managed heap stays under 1.5 times the limit and 1.5 times what `MeasureMemory` says, a stop comes within 50 ms of CPU time, and only script errors and stops reach the host |
| `programs/limits.sh [seed] [5.2 or 5.5]` | A few of these programs of each kind, in about a minute on four cores. Needs no Lua. Exit 1 on a finding. CI runs it with seed 1 |
| `programs/awaits/`, `programs/awaits.sh [seed] [5.2 or 5.5]` | The programs of `deep.py` with functions of C# behind the names they use, each call of which can wait ([docs/await.md](../../../../docs/await.md)), against the same without a wait: tasks, `ValueTask`, delegates, done at once, later, in any order, on another thread; `CallAsync` and a host's own loop; stopped at an instruction, cancelled at a wait, under a memory limit, two programs at once on one `Script`, calls that fail. After every end (normal, cancelled, stopped, out of memory, given up) the work that is still open ends late: no Lua code may run, the `Script` works at once, and it holds no byte more than before. As 5.5 also with `<close>` and integers. Needs no Lua, takes about a minute. Not the endless programs of `limits.py work` |
| `programs/weak.py SEED COUNT` | Random graphs of tables, functions and weak tables, and what `collectgarbage()` leaves of them. Run it with `DOTNET_TieredCompilation=0` and compare with Lua 5.2; on Mono and IL2CPP some more entries stay |
| `programs/objects.sh LUA [seed] [5.5 or 5.2]` | The four below with a few programs each, on both engines, in about a minute. Exit 1 on a finding |
| `programs/members.py`, `programs/members/`, `programs/members.lua` | Programs with C# objects: methods, overloads, properties, indexers, events, operators of a struct, typed delegates, and getters that call Lua, which goes deep, fails or uses the object again. The same classes are in C# and in Lua, so real Lua says what is right. Each program runs with three ways of access, and again after runs that a stop or a memory limit ended |
| `programs/weak_steps.py`, `programs/weak/`, `programs/weak_steps.lua` | Objects that refer to each other, some through weak tables, in steps with a collection after each: the entries left have to be exactly Lua's. `OWN=1` lets the script collect |
| `programs/structs/` | `structs SEED ROUNDS`: structs of C# as keys, stored, changed, read and removed by a script and by C#, against a dictionary, a third of the rounds under a memory limit |
| `programs/after/` | `after PROGRAMS SEED`: programs of `limits.py` fail for memory inside a `pcall`, and the script goes on in the same call: it has to be able to do what a new script can do under that limit |

```sh
programs/quick.sh lua5.2 42
programs/limits.sh 42

# One kind at scale. Differences between the ways to run a program come first, then those from Lua
python3 programs/deep.py 1 1000 fields > /tmp/l52/fields.txt
mise exec -- dotnet build -c Release programs/modes
programs/lua.sh lua5.2 /tmp/l52/fields.txt /tmp/l52/fields.lua
mise exec -- dotnet programs/modes/bin/Release/net8.0/modes.dll programs/harness.lua /tmp/l52/fields.txt /tmp/l52/fields.ms 10
python3 programs/compare.py /tmp/l52/fields.lua /tmp/l52/fields.ms /tmp/l52/fields.txt 10
```

`programs/modes/bin/Release/net45/modes.exe` does the same on Mono. With
`WATCHED=1`, `modes`, `limits` and `awaits` run with a time limit and the profiler on, which change nothing. What is left out of the generated programs, because
Lua leaves it open or a documented difference would hide others, stands as a comment in `deep.py`. For Luau's loops, build the VM, the compiler and the parser of <https://github.com/luau-lang/luau> (release 751 was used) with a
main function that gives a script `load(text, name)`, `write(text)` and the programs in `INPUT`, and run `HARNESS = [==========[` +
`harness.lua` + `]==========]` + `luau_harness.lua`.

Lua 5.2.4 itself is wrong when
an `__le` yields and the left operand has none: it negates the result, or crashes.
