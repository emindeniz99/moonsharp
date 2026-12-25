# What a hostile script reaches through each way to bind C#

Date: 2026-12-25. Branch: `test/sandbox-bindings`, based on `batch/2026-12-25-d` a3e46124. x64 Linux, .NET 10, both engines.
Marks: [C] ran or read, [S] secondary, [U] not tried.

The question: `Script.CreateSandboxed` limits the script, and the types that a host registers are the rest. For each way to register them: what does a
script reach that the host did not name, and do errors stay errors?

## How

`SandboxBindingTargets.cs` has classes full of traps: private, internal and hidden members, members of unregistered classes, explicit interface
members. A trap writes down that it ran, or holds a text that the crawler finds. The crawler is Lua code in a sandboxed script. On every object it can get it tries
every name of those classes, in both letter cases and with `get_`, `set_`, `add_`, `remove_` and `op_`: it reads, writes and calls each with eight
lists of arguments, uses the operators, iterates, and goes on with every result, four levels deep. A second test makes random calls with wrong arguments on a
class that throws nothing itself, so each exception of C# is the library's: 40,000 in each of four modes [C]; the unit test has 3,000 for each mode.

## The table

| Way to bind | What the script reaches that the host did not name | Errors |
|---|---|---|
| Reflection, `Preoptimized`, lazy | the static members and constructors of the type of each object it gets, and public nested classes. **Accessors of hidden properties, indexers and events: repaired** | Lua errors; an exception of your member is yours |
| `[MoonSharpUserData]` with `RegisterAssembly` | the same. The attribute is not inherited: a derived class without it is seen as its base class | the same |
| Source generator | the same 289 paths as reflection, **the same gap, repaired** | the same |
| Hardwire, compiled output | the same 289 paths. Its descriptors have no events (known) | the same |
| Struct userdata | nothing more. A script's struct is a copy, a hidden or private setter stays closed | the same. `GetHashCode` of a struct that is a table key and `Equals` in `==` run: they can throw |
| Proxy types | nothing of the target: each object of it, also one that a member returns, is the proxy. The proxy class itself is registered, so hide a constructor that takes the target | the same |
| `InteropRegistrationPolicy.Automatic` | every public member of every object it meets. **Before: all of C#, `room:GetType().Assembly:CreateInstance(...)`: repaired.** Still not for scripts of strangers | the same |
| Extension methods | those of the class that the host registered. **Private, internal and `[MoonSharpHidden]` ones too: repaired** | the same |
| `IUserDataType` | what the object's `Index` gives. The public members of the class stay closed | the same |
| Godot | nothing by name on `GodotObject`, `Node`, `SceneTree`. **`Tween`, `MultiplayerApi`, `TreeItem`, `UndoRedo`, `ClassDB` did: repaired** | the same |

An object of a class that is not registered is an error ("cannot convert clr type"), also in an array, from an iterator or a delegate, or as `object`. One
of a class that derives from a registered one shows the members of that one only [C].

## Errors

Of 26 members that throw an `InvalidOperationException` each (methods, properties, indexers, events, operators, `Equals`, `CompareTo`, `GetHashCode`,
constructors, iterators, delegates) every one reaches the host as that exception, through `pcall` and through a coroutine, in every mode and on both engines, and the
next call of the script works [C]. A `Task` that fails is a Lua error. This is the documented rule, but a host that catches only
`InterpreterException` lets a script end it with an argument that a method of its own refuses: safe-scripts.md says so now. The library raised no exception of C# in 160,000
calls with wrong arguments [C].

## Godot

The names were compared with the metadata of GodotSharp 4.6.0 (NuGet), and all 1,031 types were registered by reflection without Godot running. What still takes the
name of a method or property only asks (`HasMethod`, `PropertyCanRevert`), but for three classes that a host has to register on purpose:
`Callable` (its constructor), `Expression` and `JavaScriptBridge` [C]. A text of Lua does not become a `StringName` by itself, so with the real classes most of these
calls also need a `StringName` that the host gave [C]. No running Godot was tried [U].

## Not tried

A running Unity or Godot, IL2CPP, classes of other packages and descriptors that a host writes.

## Trimmed

The same crawler as a NativeAOT program that keeps nothing by name (`TrimMode` full), with the names of the untrimmed run: `RegisterType<T>`, `RegisterType(typeof(T))`,
`RegisterAssembly` and generated bindings reach the same 310 paths as with the JIT (289 before extension methods and `IUserDataType` were added), and no trap [C]. A proxy lost its own members there: repaired.

## Old bindings

Bindings are code, so one from before the repair kept the open accessors, and neither the build nor the library said so [C]. New ones say which rules they know
(a second argument of the base constructor). One that does not is compared with the type when it is registered, by reflection, and is refused when it shows a hidden
method. It works trimmed too: the old constructor asks the trimmer for the members [C].
