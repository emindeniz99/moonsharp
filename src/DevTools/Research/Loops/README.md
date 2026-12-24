# Loops

What a generic `for` costs: the x86-64 instructions of one pass over a loop, to compare two builds of the
interpreter. Cited by [2026-12-24-loops-without-tuples.md](../../../../docs/research/2026-12-24-loops-without-tuples.md).
The bytes of a loop are not measured here: `AllocationBudget_AGenericForMakesNoGarbage` in the unit suite does that.

| File | The pass |
|---|---|
| `pairs.lua`, `next.lua`, `three.lua` | 50 string keys with `pairs`, with `next, t`, and with three variables (the step is a call) |
| `ipairs.lua` | 50 list items |
| `short.lua` | 3 keys with `pairs` and 3 items with `ipairs`: mostly the start and the end of a loop |
| `luaiter.lua` | 50 steps of an iterator written in Lua |
| `intable.lua` | 25 list items and 25 keys with Luau's `for k, v in t` |
| `calls.lua` | no generic `for`: calls of library and Lua functions, which share the code that changed |

```sh
export WORK=/path/to/scratch            # outside the repository
src/DevTools/Research/Loops/build.sh new          # in the checkout to measure
src/DevTools/Research/Loops/count.sh new core     # instructions per pass; 'mono' for Mono
```

Needs valgrind and, for `mono`, Mono. Build the other checkout under another name and compare the two lists.
Two runs of one build differed by up to 1.2%, by where a collection falls.
