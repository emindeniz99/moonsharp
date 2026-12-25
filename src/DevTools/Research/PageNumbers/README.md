# The numbers of the pages, in one go

`measure.py` builds and measures everything behind the speeds in [choosing.md](../../../../docs/choosing.md),
[frame-garbage.md](../../../../docs/frame-garbage.md), [game-start.md](../../../../docs/game-start.md),
[unity-setup.md](../../../../docs/unity-setup.md#the-incremental-garbage-collector) and the [README](../../../../README.md), for one commit of
this repository and one of xLua-NG. The programs are those of [WhichOne](../WhichOne/README.md), [Rivals](../Rivals/README.md),
[GameStart](../GameStart/README.md) and [FrameGarbage](../FrameGarbage/README.md).

## Run

```sh
git clone --depth 1 https://github.com/emindeniz99/xlua-ng $X
mise exec -- python3 src/DevTools/Research/PageNumbers/measure.py --unity $U --xlua $X --work $W
```

`U` is `Editor/Data` of the 6000.0.85f1 image ([UnityLocal](../UnityLocal/README.md) says how to get it). `W` is a scratch folder outside the
repository: what is built there contains Unity's libil2cpp and stays on the machine. Both checkouts must be clean, and nothing else may run.
It needs clang, lld, ninja, CMake and ccache on Linux x64. Without `--xlua` that library's columns are left out.

- `--quick` builds everything and runs each program once: does it work, not how fast is it.
- A run that stopped goes on where it was when the same command is started again. `table` as a step only writes the tables again.
- The tables are in `W/results.md`, the output of each process in `W/raw`.

## How it measures

- **One process at a time on one core, in turn, in a new order each time:** ten rounds, each in four link orders for the programs of
  MoonSharp and Lua-CSharp ([why](../UnityLocal/README.md#comparing-two-builds)).
- **A speed** is the best of the ten rounds for each link order, then the geometric mean of the four. **A start or a frame** is a median, because
  a first call happens once.
- **Each section runs its first program twice.** The table says how far the two are apart; over 5% it says to measure again. The machine that
  the first numbers came from changes its speed by up to a quarter within minutes.
- `whole` is the collector that does its work at once, `inc` the incremental one with 3 ms, which is on in a new Unity project.

## Which cell is which row

| Page | Cell | Section, row |
|---|---|---|
| choosing.md | Nine game programs | *MoonSharp and xLua-NG*: the lines "Nine games" and `luajit`. It has xLua-NG with the incremental collector too, which the page says was not measured |
| choosing.md | Lua calls a C# method ... C# reads a number | the same: `call_method`, `read_property`, `write_property`, `call_string`, `call_struct`, `csharp_calls_numbers`, `csharp_calls_object`, `csharp_reads_field`, and the table of bytes |
| choosing.md | Start of a game | *Before the first frame*: the two lines "A start" |
| choosing.md | Other Lua engines in C# | *Engines in C#* and *.NET 10* |
| game-start.md | the table | *Before the first frame*: the first column, and *taken* for the memory |
| frame-garbage.md | the column "now", "With the rules" | *Frames*, `whole`: `normal`, `careful`, and `all` of the bytes |
| unity-setup.md | nine small games, On against Off | *Engines in C#*: "Collector on over off", register |
| README.md | "0.7 of the time" | *Engines in C#*: "register over stack" |

**What it does not measure again:**

- **NovaSharp and Lunil.** They have no NuGet packages, and this repository does not run other projects' build scripts. Their numbers stay those
  of 2026-12-24 in [Rivals](../Rivals/README.md), as multiples of the stack engine of that noon. Lua-CSharp is the package 0.5.8 here; there it was
  its `main` a few commits later.
- **The columns "before"** of frame-garbage.md and game-start.md, which are about old commits.
- **`ballast.lua`**, the other code that a game has loaded, is written new by the script (1,500 small functions, 260 KB): the file of
  2026-12-24 was not kept. So the pauses of frame-garbage.md are of the same kind as the old ones, not of the same heap.
- Phones, ARM64 ([tools/arm64](../../../../tools/arm64/README.md)), Windows, macOS, Unity's Mono, a Unity player.
