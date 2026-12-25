# Registering only the types scripts may use

How a script uses a type once it is registered: [csharp-types.md](csharp-types.md).

Mobile hosts expose only the C# types they choose (roadmap decision): a
script downloaded at run time must not reach other native APIs. This page
says what MoonSharp guarantees today, how a host locks registration to one
explicit list, and how the LuaCATS definitions follow the same list.

## What MoonSharp does by default

A script reaches C# only through userdata, and userdata exists only for
types that have a descriptor. With the default registration policy
(`InteropRegistrationPolicy.Default`):

- No type is registered on its own, but for the public types nested in one that you
  register. `[MoonSharpUserData]` marks a type for the
  [generated bindings](source-generator.md), which
  `MoonSharp.Generated.GeneratedUserData.RegisterAll()` registers; without that
  call the attribute registers nothing.
- A registered member that returns an unregistered type fails with "cannot
  convert clr type", also when it is declared as `object`. Exceptions: lists,
  dictionaries and other enumerables become tables or iterators of their
  elements (each element must convert in turn), delegates become callable
  functions, and unregistered enums become integers (numbers in Lua 5.2).
- Descriptors belong to all scripts, on every thread. Finish one (`AddMember`,
  `RemoveMember`) before scripts on other threads use it.
- `obj:GetType()` returns the registered type's static userdata, not a
  `System.Type` a script could reflect on.
- A class of Unity or Godot, and a type that derives from one, does not show the engine's methods that reach C# by a name in text
  (`SendMessage`, `Invoke`, `StartCoroutine(string)`), nor static members that it inherits (`Destroy`).
  What stops the object's own work stays: a script that gets a component can call `StopAllCoroutines` and `CancelInvoke` on it.
  `[MoonSharpShowMember("SendMessage")]` on your class, the same attribute on the assembly, or `UserData.ShowMember` shows one
  ([details](MIGRATING.md#scripts-do-not-see-what-unitys-classes-call-by-name)).
  Godot's `SetScript` stays visible: it swaps the code of an object, so hide it with `[MoonSharpHideMember("SetScript")]`.
- A type that is not registered but derives from a registered type, or
  implements a registered interface, is seen through that type's members
  only.

`InteropRegistrationPolicy.Automatic` registers every type a script meets,
except lists and dictionaries, which still become tables, and delegates.
Classes of reflection are not registered either, so `GetType()` gives the static members of a type and no way to other classes.
Still, do not use it in a host that runs downloaded scripts: every public member of every object that yours lead to is open, and
each class of .NET that they return, with its constructors and static methods ([what a script reached](research/2026-12-25-sandbox-bindings.md)).

`ExplicitRegistrationTests` in the unit tests checks each point above.

## Locking registration to a list

Registering a type also registers its public nested types, and any code in
the process can call `UserData.RegisterType` later. To make the list the only
source, install a policy that refuses everything else:

```csharp
using System;
using System.Collections.Generic;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;
using MoonSharp.Interpreter.Interop.RegistrationPolicies;

public sealed class AllowListRegistrationPolicy : IRegistrationPolicy
{
    readonly HashSet<Type> m_Allowed;

    public AllowListRegistrationPolicy(IEnumerable<Type> allowed)
    {
        m_Allowed = new HashSet<Type>(allowed);
    }

    public IUserDataDescriptor HandleRegistration(IUserDataDescriptor newDescriptor, IUserDataDescriptor oldDescriptor)
    {
        if (newDescriptor == null || oldDescriptor != null)
            return oldDescriptor; // no unregistering, no replacing

        Type t = newDescriptor.Type;
        bool allowed = m_Allowed.Contains(t)
            || (t.IsGenericType && m_Allowed.Contains(t.GetGenericTypeDefinition()))
            || t.Assembly == typeof(Script).Assembly;

        return allowed ? newDescriptor : null;
    }

    public bool AllowTypeAutoRegistration(Type type)
    {
        return false;
    }
}
```

and keep the list and the setup in one place:

```csharp
public static class ScriptApi
{
    // The only C# types scripts can reach.
    public static readonly Type[] Types = { typeof(Player), typeof(Inventory), typeof(Team) };

    // Classes whose extension methods scripts can call on the types above.
    public static readonly Type[] ExtensionTypes = { typeof(PlayerExtensions) };

    public static Script CreateScript()
    {
        UserData.RegistrationPolicy = new AllowListRegistrationPolicy(Types);

        // The types with [MoonSharpUserData], with generated bindings: about three times faster in an IL2CPP player.
        MoonSharp.Generated.GeneratedUserData.RegisterAll();

        // The others. A type that is registered already stays as it is.
        foreach (Type t in Types)
            UserData.RegisterType(t);

        foreach (Type t in ExtensionTypes)
            UserData.RegisterExtensionType(t);

        var script = new Script(CoreModules.Preset_SoftSandbox);
        script.Globals["Player"] = typeof(Player);
        return script;
    }
}
```

Notes:

- The third clause allows MoonSharp's own helper types (event facades,
  iterators, JSON markers, the `dynamic` and `io` wrappers). Its modules
  register them when a script is created, and refusing them breaks those
  modules.
- Listing an open generic type such as `typeof(List<>)` allows every closed
  version; MoonSharp registers `List<int>` the first time one reaches a
  script.
- A public nested type is refused unless it is listed itself.
- Extension methods are not covered by the policy. `RegisterExtensionType`
  is a second explicit list; keep it next to the first.
- The policy also refuses a type that has `[MoonSharpUserData]` and is not in the
  list.
- The policy is process-wide, like the registry. Set it before the first
  registration.

No runtime change was needed for this: `IRegistrationPolicy` already decides
every registration. The unit tests check this policy too.

## A list of what a script can reach

The types are one half; their members are the other. `moonsharp-luacats --reach` calls the same `CreateScript` and writes one sorted line for each
function and object in the globals and each member of each registered type:

```text
Game.Player.Heal(Double amount): Void
Game.Player.Run(String methodName): Void [name]
Game.Tools.Make(Type kind): Game.Player [type] [static]
UnityEngine.GameObject.CompareTag(String tag): Boolean [engine]
global game.find(String name, Boolean create): Game.Player [static]
```

```sh
dotnet build -c Release src/Tools/MoonSharp.LuaCats.Cli
luacats=src/Tools/MoonSharp.LuaCats.Cli/bin/Release/net10.0/moonsharp-luacats.dll
dotnet $luacats Host.dll Game.Scripting.ScriptApi.CreateScript --reach reach.txt           # writes the list
dotnet $luacats Host.dll Game.Scripting.ScriptApi.CreateScript --reach reach.txt --check   # in CI: exit code 1 and the lines that are new or gone
```

In Unity it is **MoonSharp > List What Scripts Reach**, which writes `LuaReach.txt` beside `Assets` for the method with
[`[LuaCatsScript]`](luacats.md#in-unity); on a build machine `-executeMethod MoonSharp.LuaCats.UnityMenu.Reach`.

Keep the file in version control. A new line in it is something new that a stranger's script can call, so somebody should look at it. The marks say where
to look first: `[type]` takes or gives a `System.Type` or a class of `System.Reflection`, `[name]` seems to take the name of a C# member as text,
`[engine]` comes from a class of Unity or Godot, `[static]` belongs to no object, `[object]` gives an object of any registered type.
`[name]` goes by the names of methods and parameters, so it can miss one. The list does not know what your methods do with their arguments, and
a type that is registered after `CreateScript` is not in it.

## Keeping the definitions on the same list

The LuaCATS generator ([luacats.md](luacats.md)) calls the same
`CreateScript` and reads the registry and the script's globals afterwards,
so the definitions describe exactly the types the list let through, and
nothing else:

```sh
moonsharp-luacats Host.dll Game.Scripting.ScriptApi.CreateScript scripts/types --check
```

Run that in CI. A type added to the list without regenerating, or a member
whose type is missing from the list, then shows up as a stale file or as a
generator warning instead of a script that type-checks and fails on a
device. `src/Tools/MoonSharp.LuaCats.Tests/Sample.cs` is a complete example
of this setup.
