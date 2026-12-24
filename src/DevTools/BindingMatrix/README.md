# Binding matrix

What a script gets from a C# member must not depend on how the member is bound. This tool calls the same members
with the same Lua values through three kinds of descriptors and compares every result:

- reflection (`InteropAccessMode.Reflection`),
- the descriptors `MoonSharp.SourceGenerator` writes, which a player built with IL2CPP runs,
- the descriptors Hardwire writes.

```sh
src/DevTools/BindingMatrix/run.sh          # builds the three, runs them, compares
src/DevTools/BindingMatrix/run.sh --aot    # also as a NativeAOT program with generated descriptors (needs clang and zlib)
```

After the comparison it runs scripts of every language version on 8 threads at the same instant against one set of
registered types, 10 seconds for each kind of descriptor (`MATRIX_THREAD_SECONDS=240` for a longer run, `0` to skip
it): the types are registered afresh before every wave, so the first use of each member happens on all threads at
once, and every thread must get the text its version gets alone. That is `Threads.cs`.

It prints one line per comparison and exits with 1 when one differs, with the first differing results. The result
files stay in `obj/matrix` (or the folder given as the last argument), one line per call: `take TByte 256 => ERR ...`.
It runs once for every language version the interpreter has.

Run it after a change to the converters between Lua and C# values, to overload resolution, to the source
generator or to Hardwire. It is not part of the unit suite: it needs three builds of one program.

## What it calls

`Types.cs` has one class with a member for every shape a number takes on its way:

- a method for each parameter type: `sbyte` to `ulong`, `float`, `double`, `decimal`, `char`, `bool`, `string`,
  `object`, `DynValue`, enums with `int`, `byte` and `long` underneath, nullables, arrays, lists and dictionaries;
- eleven families of overloads (`int`/`double`/`string`, `long`/`float`, `byte`/`int`/`long`/`double`,
  `object`/`int`, `int?`/`string`, an enum or `int`, `float`/`decimal`, `uint`/`long`/`ulong`, `params`, ...);
- default, `params`, `out` and `ref` parameters;
- a method for each return type, also `object` holding each numeric type, nullables, collections, a tuple,
  enumerables;
- properties and fields of each type, set by the script and read back in the script and in C#;
- static members and constants, three indexers, constructors and operators overloaded on `int`, `double` and `long`;
- delegates in both directions, and a struct with `int`, `long` and `double` fields.

`Program.cs` calls each with 58 values: zero and negative zero, fractions, the borders of every integral type,
2^53 + 1, 2^63, 2^64, `nan` and the infinities, strings that are numbers and strings that are not, booleans, `nil`,
tables of several kinds, functions, enum values and userdata. An error is a result like any other: its text is
compared too.

## What is known to differ

Hardwire's descriptors work on a copy of a struct, so `pt.X = 1` and a method that changes the struct do not
change the userdata ([MIGRATING.md](../../../docs/MIGRATING.md), "Methods on structs mutate the userdata in every access mode"). `run.sh`
leaves these cases out of the Hardwire comparison and prints how many they are. Enums have the same descriptor in
all three.

To add a case, add the member to `Types.cs`: methods whose names start with `T`, `Ov` or `Par` and take one
argument, methods whose names start with `G` and take none, and all properties and fields are found by name. Other
shapes are called from the Lua text in `Program.cs`.
