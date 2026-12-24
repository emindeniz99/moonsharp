# Interop: scripts that use random C# types, under every binding mode

`gen.py` writes C# classes and structs with random members (`Gen.cs`) and Lua snippets that use them
(`snippets.txt`). Each snippet is a sequence of calls, reads, writes, operators, loops and events on three objects,
and is written in six of sixteen forms: with the object in an upvalue, a local or a table, through `pcall`, in a
coroutine, in a callback of `string.gsub` or of a metamethod, through `__index`, and through functions that hold one call
site for every object, warm from calls on objects of other types. The runner prints, for each operation, the result or the
error text, what the C# side was given, and all fields of the objects.

What is compared:

- the forms of a snippet with each other;
- the binding modes: `Reflection`, `LazyOptimized`, `Preoptimized`, `BackgroundOptimized`, the source generator and
  Hardwire, on .NET 8 and Mono;
- the snippets in order, in a random order, and on three threads. In the middle of each run an extension class with
  better overloads is registered;
- `Conversions.cs`: one value given and taken in every way a member can (parameters of all kinds, fields, properties,
  indexers, arrays, lists, dictionaries, delegates, constructors), for 29 types, and numbers with the value that C#
  rounding gives;
- `CheckOverloads` in `Runner.cs`: the overload that C# picks, for sets of overloads where both should agree;
- `Shapes.cs` and `shapes.lua`: members of every shape C# allows, such as records, `in` operators, ref structs, default
  interface methods and odd default values;
- `Calls.cs` and `calls.py`: random programs with indexers, conversions and operators that run scripts, which use more of
  them, up to four levels deep, with errors, `pcall` and coroutines at every level; objects that keep or change what they
  are given; arrays of 36 types with odd indices and values; operators and comparisons of objects of two types; and
  members that throw. Each program runs from C#, in `pcall`, in a coroutine and from C# again. `CONV=1` adds custom
  converters for the types that calls pass without a box; some run scripts between two arguments.

[ClrInterop](../ClrInterop/README.md) is the older tool: single expressions, with the visibility attributes, generic base
classes and custom converters that this one leaves out.

Cited by [2026-12-23-clr-interop-hunt.md](../../../../docs/research/2026-12-23-clr-interop-hunt.md).

## Run

Needs Python 3 and the .NET SDK; `MONO=1` needs `mono` too. Everything it writes is ignored by git.

```sh
src/DevTools/Research/Interop/run.sh 1 2 3             # three seeds, .NET 8, two minutes each
SHORT=1 src/DevTools/Research/Interop/run.sh 4         # about a minute
MONO=1 HW=1 src/DevTools/Research/Interop/run.sh 5     # with Mono and Hardwire
I64=1 src/DevTools/Research/Interop/run.sh 6           # with ExactInt64Interop
```

To compare two versions of MoonSharp, build a copy of this folder with `Src=<other>/src`, run the same `calls.txt` and
`snippets.txt` with both programs, and give `compare.py` the result files.

Every comparison ends with `0 of n` or `0 differ`, and the exit code is 0, when all agree. A line such as
`n12.3!site` names the snippet, the operation and the form; `out/` has all results and `snippets.txt` the Lua.

What it does not report, because it is known:

- Hardwire changes a copy of a struct and has no events. `HW=1` leaves both out of the snippets.
- The first failing call of an overloaded method has a shorter message than the next ones, and an extension method that
  was not used yet is no member in the message of an assignment. `LOOSE` in `compare.py` takes these messages as one.
- A property getter that changes its struct changes a copy in all modes but `Reflection`
  ([source-generator.md](../../../../docs/source-generator.md)). No getter in the tool does.
- Mono's `Array.SetValue` ends the process for a reference in an array of nullables. MoonSharp's indexer converts the
  value first; `calls.py` does not call the method on such arrays.
- Mono's reflection does not give back a nullable `ref` or `out` argument of a constructor. `gen.py` writes none.
