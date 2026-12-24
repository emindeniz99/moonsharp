# Unity's incremental collector: no missing write barrier

Date: 2026-12-24. Branch `test/incremental-gc`, from `batch/2026-12-24-n` with `perf/write-barriers`. Unity 2021.3.45f2, 2022.3.62f3 and 6000.0.85f1, their own
linker, il2cpp and libil2cpp, Linux x64, no engine. Marks: [C] a run here or read in the code, [U] not confirmed.

Every run as IL2CPP code before today used the collector that does its work at once. A game has the other one.

## How a missing barrier is found

Unity's projects have "Use incremental GC" on. The collector then marks in small steps while the program runs, and most collections look only at what
was written since the last one. il2cpp puts a call after each store of a reference, the write barrier. Where one is missing, the collector can free an
object that is in use: a crash or a wrong value, much later, and rarely.

`src/DevTools/Research/UnityLocal/il2cpp/GcCheck.cpp` is linked into the program and gets its barriers and allocations:

- It starts the collector and moves it on at random allocations, with a time limit of 0, so that nearly every collection is split.
- At the end of every mark phase, with all threads stopped, it searches the heap: what a live object refers to must be marked, and each reference
  must be one that a barrier has seen in this place. The second check needs no luck. The collector only knows pages, so a barrier next to
  the missing one hides the fault from it, and from a test that waits for a crash.
- `IL2CPP_ENABLE_STRICT_WRITE_BARRIERS`, a switch of libil2cpp, gives each reference in a copied struct a barrier of its own. libil2cpp has a check of its
  own too (`IL2CPP_ENABLE_WRITE_BARRIER_VALIDATION`), which never frees memory and searches once at the end: too much memory for a whole suite [C].

## Running it

One command runs the suite, the samples and the soak, and ends with 0 when nothing was found. It needs Unity's files
([where from](../../src/DevTools/Research/UnityLocal/README.md)), so CI cannot run it. Run it after a change to how the interpreter stores references, and before a release:

```sh
src/DevTools/Research/UnityLocal/gc-check.sh <Editor/Data> 6000.0.85f1 /tmp/gc
```

**It proves** that no reference that these programs stored lacked its barrier, and that the collector lost nothing that they still used. **It cannot show**
code that they do not run, and what is under [Not covered](#not-covered).

## Result

No missing barrier, and the same tests pass and fail as without the incremental collector [C]. Low stripping:

| Unity | Suite: passed, failed, skipped | Collections, of them split | Barriers, of them while marking | References searched | Samples |
|---|---|---|---|---|---|
| 2021.3 | 2,054, 5, 86 | 6,025, 5,883 | 1,770,071,933, 307,059,173 | 1,972,443,094 | 21 of 21 |
| 2022.3 | 2,055, 4, 86 | 10,134, 9,992 | 1,763,941,905, 359,175,983 | 2,822,366,122 | 21 of 21 |
| 6000.0 | 2,056, 3, 86 | 9,854, 9,712 | 1,765,134,346, 371,386,900 | 2,823,858,967 | 21 of 21 |

The failures are those of [2026-12-24-il2cpp-older-unity.md](2026-12-24-il2cpp-older-unity.md). The soak with all its parts, 100,000 frames, has none either.

`perf/write-barriers` leaves out the store, and with it the barrier, where the slot holds the same reference already. That is right: nothing changes for the collector.

**Two engines that came later**, the same check, Low stripping, no missing barrier [C]:

| Code | Unity | Language | Suite: passed, failed, skipped | References searched |
|---|---|---|---|---|
| Lua 5.5 as the default, `batch/2026-12-24-p` 0a0f920f | 6000.0 | 5.5 | 2,235, 2, 91 | 6,015,990,884 |
| | 6000.0 | 5.2 | 2,235, 2, 91 | 5,997,004,725 |
| | 6000.0, High | 5.5 | 2,235, 2, 91 | 5,548,049,439 |
| | 6000.0, High | 5.2 | 2,235, 2, 91 | 5,921,411,226 |
| register engine, `feat/register-vm-lua55` 8546f010 | 6000.0 | 5.5 | 2,260, 2, 91 | 7,132,787,252 |
| | 6000.0 | 5.2 | 2,260, 2, 91 | 6,767,343,146 |
| | 2022.3 | 5.5 | 2,259, 3, 91 | 7,376,640,931 |
| | 2022.3 | 5.2 | 2,259, 3, 91 | 7,205,173,982 |
| | 2021.3 | 5.5 | 2,258, 4, 91 | 6,963,043,959 |
| | 2021.3 | 5.2 | 2,258, 4, 91 | 7,552,479,009 |

The failures are the known ones of each version ([table](2026-12-24-il2cpp-older-unity.md#result)); none is new.

The register engine is off by default. In these runs it was on, and a counter in the program said that 10 million functions started with register code. The first run of it found
that register code used the array of the value stack from before the stack grew; its author found lost writes there and repaired them.

**Controls** [C]:

- One instruction of the register engine, "new table into a register", without its barrier: found in 6 of 6 runs of a small program, which ends normally in 6 of 6 without the search.
- `LuaValue.StoreObject` without its barrier, taken out of the generated C++: found in 6 of 6 runs of a small program. Without the search, the same program ended
  normally in 2 of 3.
- One barrier in a million left out at random: found in 10 of 12 runs of the small program. In the suite 12 were left out and one was found: a slot of the
  stack is overwritten before the next search. A fault in the code is there each time the code runs, so this matters less for one.

## Memory

With the incremental collector the soak beside 500,000 other objects needs about a quarter more memory: 114 MB of managed memory after 300,000 frames, 92 MB without it. It is no leak [C]:
the live objects stay at 76.0 MB in every sample, and from frame 300,000 to 2,000,000 the number stays between 111 and 114 MB. The collector counts every block with one live
object as used, and more blocks are partly full. The soak therefore says `SOAK_GROWS` when it is short; 2,000,000 frames say `SOAK_FLAT`.

## What the search must not report

Each of these looked like a fault first [C]: an object that died, whose children were used again, and that an old address on the stack marks once more; a cell on a
free list; a large block that another thread is still clearing, which the collector does after it lets go of its lock; two threads that store into one field at once; a reference to memory that is never freed.

## Not covered

- ARM64. There the order of a store and its barrier matters between threads; x64 cannot show it.
- The engine: its own calls of the collector, and the references that it holds.
- Unity's Mono, whose incremental mode has barriers of its own [U].
- Code of the game that writes references through pointers.
