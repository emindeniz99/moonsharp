# Parser: what a load costs per KB of source

Loads 239 KB of real scripts (46 sources: the operations of the benchmarks, the cases of the other
harnesses and the Lua test suite of the unit tests) and says what a load costs for each KB of source: in
instructions, split by phase, in allocated bytes, split by type, and in time against Lua 5.2. A second mode
prints the dump or the error of every source, whole and damaged, to compare two builds character for
character.

Cited by [2026-12-24-parser.md](../../../../docs/research/2026-12-24-parser.md) and
[2026-12-24-load-garbage.md](../../../../docs/research/2026-12-24-load-garbage.md) and
[2026-12-25-kept-by-a-load.md](../../../../docs/research/2026-12-25-kept-by-a-load.md).

| File | What it holds |
|---|---|
| `sources.txt` | The sources, as paths and patterns from the root of the repository |
| `Program.cs` | `count` (two warm-up loads, then loads between two callgrind requests), `time` (thread CPU time, best and median), `bytes` (.NET only: bytes per KB and the share of each type), `kept` (bytes per KB that stay while the script holds the functions, without the text of the source, which the program holds itself), `census` (what these bytes and the text are, by part of a chunk, and the caches after one run; `BYTECODE=1`: loaded from dumps; `Census.cs`), `texts` (see below) |
| `build.sh <name>` | Builds the interpreter of this checkout and the harness for .NET 8 and Mono into `$WORK/<name>` |
| `count.sh <name> <core\|mono> [rounds]` | Runs `count` under callgrind and prints instructions per KB, the dump and the map of the JIT's functions |
| `phases.py <dump> <map> [top] [core]` | Gives each function of the JIT its own instructions and those of what it calls outside the JIT (the allocator, the core library), and sums them by phase: lexer and tokens, tree, scopes, emitting, fusing |
| `allocs.py <report> <loads> [top] [sites]` | Bytes and objects per load by type, with the largest call sites, from Mono's allocation profile |
| `reads.py <dump> <map> [top]` | Reads of a character of a string per character of source, by the function that reads |
| `REGISTER_VM=0`, `register` | The variable loads without register code in every mode; `loads register <root> <sources>` says how many functions got register code and why the others did not |
| `kept.lua` | What Lua keeps of the same sources |
| `load.lua` | The same loads in Lua 5.2: `lua5.2 load.lua <files>` |

```sh
export WORK=/tmp/parser; p=src/DevTools/Research/Parser
mise exec -- $p/build.sh new
mise exec -- $p/count.sh new mono                 # also: core
python3 $p/phases.py <dump> <map> 40              # for .NET: add "core"
mise exec -- dotnet $WORK/new/core/loads.dll bytes . $p/sources.txt
flock /tmp/moonsharp-bench.lock mono $WORK/new/mono/loads.exe time . $p/sources.txt 40
flock /tmp/moonsharp-bench.lock lua5.2 $p/load.lua $(ls $(grep -v '^#' $p/sources.txt))
```

## Counting

`count.sh` gives the runtime a young generation that holds all the loads (`MONO_GC_PARAMS=nursery-size=512m`,
`DOTNET_GCgen0size`), so no collection falls between the two requests. With collections, two runs of one build
on Mono differ by up to 20%; without them by 0.1%. The count is then the work of the load itself, and what its
garbage costs is the number of the `bytes` mode. .NET runs with tiered compilation off. `phases.py` matches a
function by its class and method; "outside" is the part of a phase that is spent in code the JIT did not
compile for this program, mostly the allocator. "not attributed" is the stubs between functions.

## Garbage of a reload

`loads reload [loads]` is a hot reload: one Script loads the same 4.9 KB text again and again with `load()`
and drops the function. It prints the bytes allocated per load (.NET) and the bytes that stay per load.
For the bytes by type and call site, Mono's profiler (the first three loads are the warm-up, so 203):

```sh
cd $WORK/new/mono
mono --profile=log:alloc,nocalls,maxframes=8,output=reload.mlpd loads.exe reload 200
mprof-report --reports=alloc --traces --maxframes=8 --alloc-sort=bytes reload.mlpd > reload.txt
python3 $p/allocs.py reload.txt 203 30
```

## Reads of the source

A JIT inlines the read of a character of a string; il2cpp's C++ calls a function for it. Mono without
inlining shows the calls, and `reads.py` counts them per character of source:

```sh
MONO_ENV_OPTIONS="-O=-intrins,-inline" mise exec -- $p/count.sh new mono
python3 $p/reads.py <dump> <map>
```

## The same dumps and errors

```sh
mise exec -- dotnet $WORK/old/core/loads.dll texts . $p/sources.txt 300 > old.txt
mise exec -- dotnet $WORK/new/core/loads.dll texts . $p/sources.txt 300 > new.txt
cmp old.txt new.txt
```

`texts <root> <list> <variants>` prints one line per source: the length and a hash of its dump, or the type
and the decorated message of the error, with every character outside printable ASCII escaped. After each
source come its damaged forms, at positions from a seeded generator: cut off, one character replaced, one
removed, one inserted from a list of the characters that mean something to the lexer. Each source is also
read with CRLF and with CR line ends and with every part of Luau's syntax on, with a quarter of the damaged
forms. For random programs, give a list with a pattern of files made by
[Lua52/programs/programs.py](../Lua52/programs/programs.py) and `/` as the root. To compare with a build that
is not this checkout, build the harness against its DLL: `-p:MoonSharpDll=<path>`. With `LOADS_LUA=5.2` in the
environment the texts are loaded as Lua 5.2.
