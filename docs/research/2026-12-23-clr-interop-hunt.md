# Where Lua and C# meet: the binding modes compared

Measured on 2026-12-23 on branch `fix/clr-interop-hunt`, from `8a3cd0a` [C]. One C# type can be bound by
reflection, by compiled expressions (`LazyOptimized`, `Preoptimized`), by the source generator and by Hardwire. The
hunt asked whether they agree with each other and with C#, on .NET 8 and on Mono 6.8.

| Harness | Count | What it compares |
|---|---:|---|
| Written types and expressions | 3,475 expressions | Five modes on .NET and on Mono; each runs twice in one script and once in a new one |
| Corner cases for the source generator | 138 calls | Member lists and results, generated against reflection |
| [Random classes](../../src/DevTools/Research/ClrInterop/README.md) | 65,007 expressions on 960 classes (seeds 100 to 119 and 200 to 203); 11,699 of them also on Mono and through Hardwire | Results, error texts and what the C# side was given, in every mode; 1,713 calls also against the same call in C# |
| Calls from C# to Lua | 402 lines of output | Typed and untyped calls, delegates, `ToObject<T>`, coroutines, errors through several levels, a script used after an error; .NET against Mono |
| Overloaded calls on six threads | runs of 25 s | Wrong results and exceptions |

Only the random classes are in the repository. The others were one-off programs. Each fix has a test,
except the two for C# 11 (`required` members and checked operators), which the test project cannot compile.

## Result

Reflection, `LazyOptimized`, `Preoptimized` and the source generator give the same results and errors on .NET and on
Mono, but for six expressions on one member: a protected property with `[MoonSharpVisible(true)]` and a private
setter can be written through a derived class under the source generator only. No call differs from C#.

Between .NET and Mono only the digits of some numbers, exception texts and properties that return a reference (which
Mono's reflection cannot call) differ. Hardwire differs where it is known to: no events, no members that are not
public, no writes to structs, and nested enums unless they are registered.

## Fixed

[MIGRATING.md](../MIGRATING.md) says who can notice each one. The tests are in `InteropModesTests`,
`ConfigPropertyAssignerTests` and `src/TestRunners/HardwireCheck`.

| Harm | What happened |
|---|---|
| Wrong call or value | The overload cache mixed up calls with and without a colon or an object, and objects of different classes under one registered base class |
| | Overloaded calls from several threads ran other overloads or threw |
| | `o:F(3)` dropped its argument when an overload with an `out` or `Script` parameter, or an extension method, tied |
| | An array marked `[Out]` arrived as null and moved the other arguments up |
| | Only the last target of a combined delegate ran |
| | Generated code called `F(long)` when MoonSharp had chosen an override of `F(int)`, and left out `[Conditional]` methods |
| | An override of a `[MoonSharpHidden]` property was visible |
| CLR exception in the host, not catchable by `pcall` | Numbers for `Enum?`, `params Enum[]`, `ref Enum` and collections of enums, or too large for the enum; omitted arguments with a nullable enum default; two table keys that become one dictionary key; a second loop over an iterator method; any lookup of the name of some generic extension methods |
| Type cannot be registered | `new` members that hide inherited ones of another kind; a setter overridden alone and a property that returns a reference (`Preoptimized`) |
| Build of the application fails | Source generator: `[Obsolete("...", true)]` members, `dynamic`, generic partial structs listed twice, `required` members, private nested parameter types. Hardwire: conversion, `++`, `--`, `true` and `false` operators, optional parameters next to overloads or `out`, `Span` |
| Wrong error | `TargetInvocationException` from event accessors and `PropertyTableAssigner`; `NullReferenceException` for its properties without a setter |
| Missing feature | A property override with one accessor lost the other; `char?` took no string; records got no generated descriptor |

## Owner questions

These change what a script or host may rely on, so they are not changed.

1. **`params` loses to an overload that drops arguments.** `String.Format('{0}{1}{2}{3}', 1, 2, 3, 4)` picks the
   overload with three objects and throws `FormatException`; `String.Concat('a', 'b', 'c', 'd', 'e')` gives
   `abcd`. C# calls the `params` one. `Interop_Cache_OverloadSignaturesChooseAsScoringDoes` states the present rule
   ("an unused argument costs less than the params malus"). Scoring the expanded form between "drops arguments" and
   "fits" would follow C#; a first attempt broke four tests that depend on the order.
2. **Equal scores are decided by the alphabet.** A string for `F(object)` and `F(string)` calls `F(object)`, and
   an object of a derived class for `F(Base)` and `F(Derived)` calls `F(Base)`. C# takes the more specific type.
3. **The `remove` of an event takes the first registration of a function** when it was added twice; C# takes the
   last. Only the order of handlers shows it.
4. **`in` parameters come back as extra results**, as `ref` ones do, in every mode. C# code cannot change them.

## Left as they are

- A missing optional `DynValue` parameter gets a void value, not null.
- The first failing call of an overloaded method says "function call doesn't match any overload" where a later one
  names the argument that does not convert.
- `m.Struct = userdata` stores the userdata's own box, so later changes through the script show in both. C# copies.
- C# functions cannot be event handlers, a coroutine cannot be passed for an `object` parameter, and a type
  (`Player`) cannot be passed for a `System.Type` parameter.
- When more than five kinds of userdata arguments alternate at one method, each call resolves the overload again. It
  allocates 480 bytes; before the fix for threads it was 640.

Branch `fix/interop-leftovers` then fixed three more: a C# list that contains itself ended the process, Hardwire did not
register enums, and the private setter above.

A registered interface does not show the members of the interfaces it extends: `Count` is missing from a registered
`IList<int>`. Branch `feat/base-interface-members` shows them. It is not merged, because it also gives scripts members
that a host may have hidden by registering the interface, `Dispose` for example. The owner decides.

## Second hunt: whole snippets and call sites

Measured on 2026-12-24 on branch `fuzz/interop`, from `a14a943` [C], with
[Interop](../../src/DevTools/Research/Interop/README.md): sequences of operations on objects of random classes, each
written in six forms (local, upvalue, table, `pcall`, coroutine, shared call site and others), in every binding mode, in
three orders and on three threads. The modes and the forms agreed. The bugs came from the parts with an outside answer:
the overload C# picks, members of every shape C# allows, and extension methods registered in the middle of a run.

| Harm | What happened |
|---|---|
| Wrong call or value | A method kept overloads chosen for table and userdata arguments when a host added extension methods or overloads later |
| | A number went to the overload for `decimal`, not `double`: `Math.Abs(1e300)` failed, `Math.Max(0.1 + 0.2, 0)` lost digits |
| | Hardwired code ran `F(long)` where the script had called an override of `F(int)` |
| Build of the application fails | Source generator: operators with `in` parameters. Hardwire: `in` parameters and records |
| Type cannot be registered | A member that returns a ref struct (`Span<T>`), such as `string` has, under `Preoptimized` |
| Members differ between the modes | Generated descriptors of closed generic types showed nested types |
| Wrong error | "cannot access field  of" without the key for `o[1]`; a static call of an instance method changed its message after an extension method was used |

More owner questions, all decided as before by the present rules:

5. **A parameter the script leaves out weighs less than a lossy conversion.** With `F(long)` and
   `F(double, bool b = false)`, `F(1.5)` calls `F(long)` and loses the fraction. C# calls the other.
6. **A left out `object` or `DynValue` parameter weighs as much as a given one.** With `F(string)` and
   `F(object, object)`, `F("x")` calls the second: equal scores, and the alphabet decides (question 2).
7. **The value of a number does not count.** With `F(int)` and `F(long)`, `F(3e9)` picks `F(int)` and fails.
8. **`<` on objects of a proxied type** (`RegisterProxyType`) whose proxy is `IComparable` fails with "unexpected case".
   `==` compares the targets; a proxy's `CompareTo` would get the other target, not its proxy.
9. **The flags functions of enums take any number.** `E.__flagsOr(-1, 0)` and `E.__flagsAnd(E.A, 1e300)` cast it without a
   check, and C# does not define the result of such a cast outside the range, so platforms can differ. Parameters of the
   enum type reject such numbers.
10. **A delegate given to a script has the optional and `params` parameters of its method**, not those of the delegate
    type. A lambda has none.

Left as they are: Hardwire does not compile types with `[Obsolete("...", true)]` members. An extension method that no script
has used yet is "cannot access field" in an assignment, and "cannot be assigned to" afterwards. Mono's reflection does not
give back a nullable `ref` or `out` argument of a constructor; generated code does.

## Third hunt: calls without boxes

Measured on 2026-12-24 on the batch with the compiled calls and the shared indexer arguments [C]
(ROADMAP, "Done"): the same tool with `Calls.cs` and `calls.py`, against the tree before those changes (`8d448b7`)
as a second answer, and every public type of the base class library registered in each mode, with its values
compared.

Indexers, conversions and operators that run scripts which use them again gave the same results as before, four levels
deep, with errors and coroutines at each level. So did objects that keep or change their arguments, arrays, custom
converters, operators on two types, and exceptions from members. What was found is next to the calls:

| Harm | What happened |
|---|---|
| Wrong call | `o[f()]` passed the first result of `f` to an indexer with several indices, `o[f()] = v` all of them. Results that stay on the value stack had brought it, not the calls |
| Type cannot be registered | Under `Preoptimized`: types with a pointer property, a nested ref struct with a constructor and, on Mono, `string` and `Console` (`__arglist`) |
| Build of the application fails | Source generator: an operator that both operand types declare |

Left as they are, with the owner to decide where it matters:

11. **`new StandardUserDataDescriptor(type, mode)` as the first use of MoonSharp fails** with a `NullReferenceException`
    when the type has public nested types: `UserData` sets the registration policy, and nothing has touched it yet.
12. **A custom converter that gives another numeric type than the one asked for** (an `int` for a `long`) works under
    `Reflection`, which widens it, and is an `InvalidCastException` in compiled and generated calls.
13. **Hardwire writes an operator that both operand types declare**, which C# refuses.
14. **A member with a function pointer** (`delegate*`) still stops the registration of its type under `Preoptimized`.
15. **`F()` wins over `F(int)` when a script passes too many arguments.** With both, `o:F(1, 2)` calls `F()` and drops the
    1 too, because an exact match of no arguments weighs more than a number as `int`. `F(string)` wins over `F()`. Since
    `double` beats `decimal`, `F(decimal)` loses to `F()` as well. Counting the dropped arguments first would be better,
    but it changes calls that work today.
