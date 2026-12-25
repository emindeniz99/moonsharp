# List access

Which way `t[k]` and `t[k] = v` go: in the array, in a list of 8-byte numbers, an append with room or without, a key of the hash part, a metatable.
Cited by [2026-12-25-list-access.md](../../../../docs/research/2026-12-25-list-access.md).

`count.sh` copies the interpreter, adds `ListAccess.cs` and one call to the loop of register code, and runs the nine games of [VmLoops](../VmLoops/README.md); with
`LIBRARIES=1` also the 28 libraries of [Libraries](../../Libraries) with their tests. "Mean" gives each program the same weight.

```sh
WORK=/tmp/list src/DevTools/Research/ListAccess/count.sh                  # 5 seconds
WORK=/tmp/list LIBRARIES=1 src/DevTools/Research/ListAccess/count.sh      # 5 minutes, downloads the libraries
```

`list.lua` has one loop for each way, for VmLoops' `count.sh` and `ab.sh` (`OPS=`). Subtract the empty loop.
