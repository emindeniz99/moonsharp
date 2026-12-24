# Random C# classes under every binding mode

`gen.py` writes C# classes and structs with random members, and the Lua expressions that use them. The runner binds
them by reflection, `LazyOptimized`, `Preoptimized`, the source generator and Hardwire, on .NET 8 and Mono, and
`compare.py` compares each result, error text and the arguments that the C# side saw. For calls whose meaning is
not in question (one method of that name, exact argument types), the runner compares with the same call in C#.

The members cover overloads, `ref`, `out`, `in`, `params` and optional parameters, nullables, enums, structs,
collections, delegates, properties with one accessor, `new` and `override`, generic base classes, static members,
indexers, operators, events, nested types, constructors and the visibility attributes.

Cited by [2026-12-23-clr-interop-hunt.md](../../../../docs/research/2026-12-23-clr-interop-hunt.md).

## Run

Needs Python 3 and the .NET SDK; `MONO=1` needs `mono` too. Everything it writes is ignored by git.

```sh
src/DevTools/Research/ClrInterop/run.sh 1 2 3            # three seeds, .NET 8
MONO=1 src/DevTools/Research/ClrInterop/run.sh 4         # with Mono and Hardwire
CONV=1 src/DevTools/Research/ClrInterop/run.sh 5         # with custom converters; I64=1 sets ExactInt64Interop
```

A mode that agrees with reflection prints `0 of n`. Hardwire prints the calls it is known not to support: writes to
structs, nested enums and members that are not public. Mono prints some numbers with other digits than .NET.
