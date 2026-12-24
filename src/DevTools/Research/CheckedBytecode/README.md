# Checked bytecode

Proves and attacks the check of a dump's code (`Execution/VM/DumpCheck.cs`): that every dump the compiler writes
passes, what loading costs with it, and that a changed dump does nothing a script could not do.

Cited by [2026-12-24-checked-bytecode.md](../../../../docs/research/2026-12-24-checked-bytecode.md).

| File | What it holds |
|---|---|
| `Program.cs` | `accept` and `run`: every file compiled in both versions of Lua, dumped and loaded again (and run); refusals by message. `dis`: the instructions of a file. `time`: loading from source and from dumps |
| `Attack.cs` | A model of the dump format that reads and writes a dump field by field, and 23 kinds of change by somebody who knows the format: opcodes, each number of an instruction, symbols and their types, constants, names, counts, instructions inserted, removed, copied and swapped, jumps moved, functions cut, one instruction repeated up to 16,384 times |
| `Run.cs` | The arena: each changed dump is loaded by a script inside a table of its own, with canaries in the host's globals and in the caller's locals, under an instruction limit and a memory limit. `Trace` reads the counters of a build with `research.patch` |
| `seeds.lua`, `va.lua`, `more.lua` | The sources whose dumps are changed, separated by `----`: loops of every kind, closures, coroutines, metamethods, `goto`, to-be-closed variables, `...` in every position, Luau's syntax (a chunk that starts with `--luau`) |
| `research.patch` | For measurements only, never for a release. `MOONSHARP_DUMPTRACE=1`: the instruction loop compares the real depth of the value stack with the one the check worked out, before every instruction of a dump. `MOONSHARP_STACKPOISON=1`: a slot that is popped becomes a list without values, so that code which reads above the top of the stack fails instead of getting what happens to lie there (the unit suite passes with it: code from source never does). And a switch that the `time` mode uses to load without the check |

```sh
o=/tmp/checked; t=src/DevTools/Research/CheckedBytecode
mise exec -- dotnet build -c Release $t -o $o

# Every Lua file of the repository: dumps accepted, then also run
dotnet $o/CheckedBytecode.dll accept $(git ls-files '*.lua' '*.t')
dotnet $o/CheckedBytecode.dll run $(git ls-files '*.lua' '*.t')

# attack <plain|bytes|format> <first seed> <count> <progress file> <seed files>
dotnet $o/CheckedBytecode.dll attack plain 0 0 /tmp/p $t/seeds.lua $t/va.lua $t/more.lua       # the seeds unchanged
dotnet $o/CheckedBytecode.dll attack bytes 1 1000000 /tmp/p $t/seeds.lua $t/va.lua $t/more.lua
dotnet $o/CheckedBytecode.dll attack format 1 1000000 /tmp/p $t/seeds.lua $t/va.lua $t/more.lua
SHOW=1 TRACE=1 dotnet $o/CheckedBytecode.dll attack format 4711 1 /tmp/p $t/seeds.lua           # one seed: the changed dump and the stack trace

# time <rounds> <files>: under the benchmark lock
flock /tmp/moonsharp-bench.lock dotnet $o/CheckedBytecode.dll time 21 $(git ls-files '*.lua' '*.t')
```

`REGISTER_VM=1` in the environment makes dumps with the block of register code, which a load goes over, and runs the code from source on it.

An attack prints one line per failure and then the counts. What counts as a failure:

| Line | Meaning |
|---|---|
| `!EXCEPTION` | An exception that is neither a syntax error at the load, a script error nor the interrupt |
| `!SYNTAX outside load` | A syntax error from running code |
| `!LEAK` | A result or a field of the chunk's own table is a value from outside it: a library function of the host, a global, the caller's secret |
| `!TOUCHED` | A canary of the host was called or changed |
| `!CALLER` | The locals of the function that called the chunk changed |
| `!STACKS`, `!WRONG`, `!BROKEN` | Values or calls left on the stacks afterwards, or the `Script` does not run the next program |
| `!TRACE` | With `research.patch`: the stack had another depth than the check worked out |
| `!SLOW`, `!MEMORY` | The try took more than two seconds, or allocated more than 256 MB (four times the memory limit of the arena's `Script`). Results alone do not show a check that takes too long or too much: two such faults were found by reading |

The other outcomes are `refused` (not loaded), `ran`, `error` and `interrupted`. The seed of a line gives the same
changed dump again.

With the patch: `git apply src/DevTools/Research/CheckedBytecode/research.patch`, build, run with
`MOONSHARP_DUMPTRACE=1 MOONSHARP_STACKPOISON=1`, and `git apply -R` afterwards. The last line of `accept`, `run` and `attack` then says how
many instructions were compared and how many differed. A new instruction, a new fused pattern or a new shortcut of
the call instruction is checked this way: run the unit suite and an attack with both, and add the rule that makes
a difference or a read above the stack impossible. A failure can depend on what earlier dumps left on the stack:
run the seeds before it too (the 100 before it were enough for the one this found).
