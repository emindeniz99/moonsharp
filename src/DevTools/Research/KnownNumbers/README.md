# Known numbers

How many of the instructions on numbers that a program runs have operands whose kind, integer or float, is certain from the code of one function.
Cited by [2026-12-24-known-numbers.md](../../../../docs/research/2026-12-24-known-numbers.md).

`count.sh` copies the interpreter, adds `KnownNumbers.cs` and one call to the loop of register code, and runs the loops of
[VmLoops](../VmLoops/README.md) (`ops.lua` and `numeric.lua`) in three ways at once: Lua 5.5, Lua 5.5 with guesses that no compiler may make
("generous": captured locals as good as others, each length an integer), Lua 5.2. About 20 seconds with the builds.

```sh
export WORK=/tmp/known
src/DevTools/Research/KnownNumbers/count.sh 0.1        # the scale; $WORK/known/*.tsv has every loop
```

Columns: how often the instructions ran, their share of all; with both operands certain, with a constant and an unknown one, with one certain register; and
what the operands were when they ran. A proof that a register contradicts is an exception.

The most it could bring, in machine instructions, and what one instruction costs (`cost.lua`; subtract the empty loop). It needs valgrind and clang:

```sh
export LUA_VERSION=5.5; v=src/DevTools/Research/VmLoops; k=src/DevTools/Research/KnownNumbers
AOT=1 $v/build.sh base
$v/count.sh base aot game_ 0.1 > $WORK/games.txt
python3 $k/ceiling.py $WORK/known/strict-5.5.tsv $WORK/games.txt 0.1       # the same scale as count.sh
OPS=$PWD/$k/cost.lua $v/count.sh base aot "" 0.1
```
