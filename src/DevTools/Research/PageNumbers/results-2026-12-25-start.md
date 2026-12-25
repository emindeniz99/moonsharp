# Results of the step "start", 2026-12-25, after the stack engine

What [measure.py](README.md) printed for its part "Before the first frame of Lua", once for this repository without the stack engine and once for the
commit of the [results before](results-2026-12-25.md), in turn on one machine: ten rounds, four link orders. [game-start.md](../../../../docs/game-start.md)
takes its numbers from here. Without xLua-NG, which was not measured again.

Intel(R) Xeon(R) Processor @ 2.30GHz, 4 cores, Linux x64, not a phone. Unity 6000.0.85f1's linker, il2cpp and libil2cpp, stripping Minimal. The machine of the results before had 2.10 GHz:
a start with af03d33f took 39.4 ms there and 31.6 here.

Medians of the first run in a process. *Kept* is the managed heap, *taken* what the process takes.

## 5162c4c6, register code alone

| MoonSharp, `inc` | ms | the same again, ms | kept, KB | taken, KB |
|---|---:|---:|---:|---:|
| `script Preset_Default` | 1.27 | 1.28 | 212 | 0 |
| `register generated` | 3.02 | 3.00 | 748 | 860 |
| `statics generated` | 0.03 | 0.03 | 4 | 0 |
| `first use generated` | 0.72 | 0.72 | 68 | 0 |
| `register Reflection` | 9.94 | 9.98 | 1220 | 1332 |
| `statics Reflection` | 0.02 | 0.02 | 0 | 0 |
| `first use Reflection` | 0.89 | 0.89 | 48 | 0 |
| `load source` | 15.86 | 15.94 | 3424 | 5824 |
| `load source, 10 collections later` | 0.00 | 0.00 | 3424 | 2512 |
| `load source again, first kept` | 14.98 | 15.06 | 2036 | 5844 |
| `run after load source` | 0.81 | 0.80 | 568 | -624 |
| `load bytecode` | 7.86 | 7.92 | 1900 | 2468 |
| `load bytecode, 10 collections later` | 0.00 | 0.00 | 1900 | 1196 |
| `load bytecode again, first kept` | 7.48 | 7.49 | 1844 | 2696 |
| `run after load bytecode` | 0.71 | 0.72 | 604 | 0 |

**A start, MoonSharp, `inc`:** 21.7 ms with source, 13.6 ms with bytecode: `new Script`, 50 types registered and used, 204 KB loaded and run.

| MoonSharp, `whole` | ms | the same again, ms | kept, KB | taken, KB |
|---|---:|---:|---:|---:|
| `script Preset_Default` | 0.94 | 0.92 | 212 | 0 |
| `register generated` | 2.32 | 2.33 | 764 | 860 |
| `statics generated` | 0.02 | 0.02 | 4 | 0 |
| `first use generated` | 0.66 | 0.66 | 64 | 0 |
| `register Reflection` | 8.70 | 8.70 | 1372 | 1932 |
| `statics Reflection` | 0.02 | 0.02 | 0 | 0 |
| `first use Reflection` | 0.84 | 0.83 | 40 | 0 |
| `load source` | 14.36 | 14.41 | 3444 | 5824 |
| `load source, 10 collections later` | 0.00 | 0.00 | 3444 | 2532 |
| `load source again, first kept` | 11.24 | 11.26 | 2156 | 5864 |
| `run after load source` | 0.34 | 0.34 | 548 | 0 |
| `load bytecode` | 6.89 | 6.95 | 1980 | 2504 |
| `load bytecode, 10 collections later` | 0.00 | 0.00 | 1980 | 1276 |
| `load bytecode again, first kept` | 6.22 | 6.22 | 2132 | 2664 |
| `run after load bytecode` | 0.36 | 0.35 | 616 | 0 |

**A start, MoonSharp, `whole`:** 18.6 ms with source, 11.2 ms with bytecode: `new Script`, 50 types registered and used, 204 KB loaded and run.

## af03d33f, with the scripts of `PageNumbers` and `GameStart` from c35ab30c, which know the incremental collector

| MoonSharp, `inc` | ms | the same again, ms | kept, KB | taken, KB |
|---|---:|---:|---:|---:|
| `script Preset_Default` | 2.00 | 2.00 | 232 | 256 |
| `register generated` | 2.81 | 2.80 | 708 | 860 |
| `statics generated` | 0.02 | 0.02 | 4 | 0 |
| `first use generated` | 0.66 | 0.64 | 68 | 0 |
| `register Reflection` | 9.86 | 9.82 | 1220 | 1320 |
| `statics Reflection` | 0.02 | 0.02 | 0 | 0 |
| `first use Reflection` | 0.80 | 0.79 | 44 | 612 |
| `load source` | 25.56 | 25.51 | 7388 | 11892 |
| `load source, 10 collections later` | 0.00 | 0.00 | 7388 | 6500 |
| `load source again, first kept` | 22.91 | 22.98 | 4928 | 16308 |
| `run after load source` | 0.58 | 0.58 | 668 | 0 |
| `load bytecode` | 16.23 | 16.28 | 5636 | 8636 |
| `load bytecode, 10 collections later` | 0.00 | 0.00 | 5636 | 5168 |
| `load bytecode again, first kept` | 13.87 | 13.79 | 4812 | 7116 |
| `run after load bytecode` | 0.54 | 0.54 | 704 | -60 |

**A start, MoonSharp, `inc`:** 31.6 ms with source, 22.3 ms with bytecode: `new Script`, 50 types registered and used, 204 KB loaded and run.

| MoonSharp, `whole` | ms | the same again, ms | kept, KB | taken, KB |
|---|---:|---:|---:|---:|
| `script Preset_Default` | 1.69 | 1.68 | 228 | 0 |
| `register generated` | 2.43 | 2.44 | 712 | 860 |
| `statics generated` | 0.02 | 0.02 | 4 | 0 |
| `first use generated` | 0.63 | 0.63 | 64 | 0 |
| `register Reflection` | 8.61 | 8.61 | 1360 | 1932 |
| `statics Reflection` | 0.02 | 0.02 | 0 | 0 |
| `first use Reflection` | 0.75 | 0.74 | 36 | 0 |
| `load source` | 22.77 | 22.82 | 7416 | 11892 |
| `load source, 10 collections later` | 0.00 | 0.00 | 7416 | 6528 |
| `load source again, first kept` | 21.20 | 21.34 | 4972 | 9980 |
| `run after load source` | 0.42 | 0.43 | 676 | 0 |
| `load bytecode` | 12.49 | 12.43 | 5972 | 8904 |
| `load bytecode, 10 collections later` | 0.00 | 0.00 | 5972 | 5512 |
| `load bytecode again, first kept` | 10.51 | 10.49 | 5174 | 7180 |
| `run after load bytecode` | 0.45 | 0.46 | 692 | 0 |

**A start, MoonSharp, `whole`:** 28.0 ms with source, 17.7 ms with bytecode: `new Script`, 50 types registered and used, 204 KB loaded and run.

## In parts, and on another thread

5162c4c6, `gamestart parts` and `gamestart thread`, five runs in each of four link orders, on one core and on two. Milliseconds: the median of the longest part or pause, the
longest of all runs, and the median of the whole.

| | Longest, median | Longest of all | Whole |
|---|---:|---:|---:|
| ten parts of 20 KB, source, `inc` | 2.6 | 2.8 | 15.3 |
| the same, bytecode | 1.4 | 1.5 | 7.8 |
| ten parts, source, `whole` | 2.2 | 2.7 | 12.2 |
| the same, bytecode | 1.2 | 1.3 | 6.6 |
| 204 KB on another thread, source, `inc` | 1.3 | 4.1 | 17.8 |
| the same, bytecode | 0.5 | 1.2 | 9.4 |
| on another thread, source, `whole` | 1.3 | 3.7 | 14.4 |
| the same, bytecode | 0.4 | 2.0 | 7.8 |
