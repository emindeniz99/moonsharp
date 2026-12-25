# Upgrading from MoonSharp 2.0.0

For a game that runs on the original MoonSharp 2.0.0 and puts this package in its place. The list was made by doing it:
the 32 tutorials of the original and a host of 400 lines (registered types, events, coroutines, a loader, both debuggers,
JSON, bytecode, code that Hardwire 2.0.0 wrote, and a script of 120 lines that tries the language and the library) ran
on 2.0.0 from NuGet, then on this package with nothing else changed, on Mono and on .NET 10. What differed is below,
what most people meet first on top. **Nobody did this in Unity.**

Everything compiled but two members of the debuggers (part 3). Of the 233 lines that the host prints, 164 are the same with
Lua 5.2 set and 134 without.

## 1. Choose the version of Lua, before anything else

A new `Script` runs Lua 5.5; 2.0.0 ran Lua 5.2. One line, before the first `new Script()`, keeps every script as it was:

`Script.DefaultOptions.LanguageVersion = LuaVersion.Lua52;` ([in Unity](unity-setup.md#a-project-whose-scripts-are-lua-52))

Without it, this is what an old game meets, most often first. The first row holds with Lua 5.2 set too:

| Symptom | Who | Remedy |
|---|---|---|
| `attempt to index a nil value (global 'io'): this script was created without files; ...`, the same for `os.exit`, `os.remove`, `os.rename`, `os.tmpname`, `os.getenv`, `os.execute` | .NET servers and tools whose scripts use files or the system after a plain `new Script()`, `Script.RunString` or `RunFile`. In Unity these were never there | `new Script(CoreModules.Preset_Default)`, which has what it had. `require` and `dofile` still read Lua files from the disk: for a script that you do not trust, [`Script.CreateSandboxed()`](safe-scripts.md) has none of it |
| `InvalidCastException` in C# at `(double)value.ToObject()` or `(double)table["hp"]` | every host that reads numbers as `object` | a whole number is a `long` now: `value.Number`, `value.ToObject<double>()` |
| `==` and `<` of a script on a C# object give other answers, no error | a class whose `Equals(object)` or `CompareTo(object)` tests `obj is double` | test `long` too |
| The screen shows `5.0` where it showed `5` | scripts that show the result of `/`, `^` or `math.sqrt` | `//` for a whole number, or `string.format("%d", x)` |
| `bad value for 'Health' (number 99.9 has no integer representation: use // or math.floor)` | scripts that give a fraction to an `int` of C# | `math.floor(x)` |
| `attempt to call a nil value (global 'unpack')`, the same for `loadstring`, `math.pow`, `bit32` | old scripts | `table.unpack`, `load`, `x ^ y`, `&` `\|` `<<` |
| A whole file does not load: `attempt to assign to const variable 'i'` | a script that changes the variable of its `for` loop | a second variable |
| `unexpected symbol near '\|'` | scripts with the lambda `\|x\| x * 2` | `function(x) return x * 2 end` |
| `attempt to perform 'n%0'` | `x % 0` with whole numbers; it was nan | test for 0 |
| `__ipairs` is not called | tables with that metamethod | `__index`, which `ipairs` respects |

```lua
print(10 / 2, 7 // 2, 3 | 4)            -- 2.0.0: 5 and two syntax errors, now: 5.0 3 7
print(math.type(1), math.type(1.0))     -- now: integer float
print(9007199254740993)                 -- 2.0.0: 9.00719925474099E+15, now: 9007199254740993
```

```csharp
var script = new Script();
DynValue hp = script.DoString("return 100");
// double a = (double)hp.ToObject();    // InvalidCastException: the object is a long
double b = hp.Number, c = hp.ToObject<double>();
Console.WriteLine(hp.ToObject().GetType().Name + " " + b + " " + c);
```

[lua-5.2-to-5.5.md](lua-5.2-to-5.5.md) has the rest of this step, and what the new version gives in return.

## 2. What differs with Lua 5.2 set

| Symptom | Who | Remedy |
|---|---|---|
| `1/3` shows as `0.33333333333333`, it was `0.333333333333333`: a number that is not whole has the 14 digits of Lua 5.2, it had 15. `100 * 1.1` is `110` as before | Unity and Mono: text of a computed number that is saved or compared. On .NET it had up to 17 digits (`110.00000000000001`) | nothing, or `string.format("%.2f", x)`; `"%.15g"` gives the 15 digits |
| `1E+15`, `Infinity`, `NaN` are `1000000000000000`, `inf`, `nan`; `2^53` has all its digits | Unity and Mono only: text that is saved or compared | nothing, or `string.format` |
| A fraction for an `int`, `long` or `byte` of C# is rounded, halves to the even number: 99.9 gives 100, 2.5 gives 2, 3.5 gives 4. It was cut off: 99, 2, 3 | scripts that set `hero.Health = hp * 0.9` | `math.floor(x)` in the script |
| `cannot convert a number to a clr type System.Byte` for 300, `System.UInt32` for -1; they wrapped to 44 and 4294967295 | the same, with a number outside the type | a wider type, or clamp in the script |
| A sorted list has another order: `A B _x a b`, it was `_x a A b B`; `"Z" < "a"` is true | scripts that sort or compare text | strings compare by their characters, as in Lua; `table.sort(t, function(a, b) return a:lower() < b:lower() end)` |
| A level made from a stored seed is another level: after `math.randomseed(42)`, `math.random(1, 100)` gave 67, 15, 13 and gives 50, 76, 86 | games that keep a seed and not its result | none: make the levels again, or keep what the seed made |
| `5 % -3` is -1, it was -4; `os.time{year = 2020, month = 1, day = 1, hour = 0}` reads local time, it read UTC; `("hello"):sub()` is an error | scripts that use these | as in Lua 5.2 |
| `#{1, 2, nil, 4}` is 4, it was 2 | scripts that list a nil and count on the stop | as in Lua 5.2; do not put nil into a list |
| `')' expected near ','` when a file is loaded | scripts with `function(..., a)`, a parameter after `...` | `...` was one argument there: `function(x, a)`, or `function(a, ...)` if the others were meant |
| Code that looks into the text of an error finds another text | scripts and hosts that match messages | below |
| `pcall(error, {code = 7})` gives the table; it gave `bad argument #1 to 'error' (string expected, got table)` | scripts with their own error objects | read `e.code` |
| A script takes another way after `pcall` | scripts that tried what 2.0.0 refused: a Lua function for an `Action` or `Func` of C#, `hero.Hurt.add(f)` on an `event Action<int>`, `for item in hero:Items()` on an `IEnumerable<string>`, `string.format("%s", nil)` | these work now |
| `SendMessage is a method of UnityEngine.GameObject that reaches C# by a name in text`, the same for `Invoke`, `InvokeRepeating` and `BroadcastMessage`; `StartCoroutine("Name")` is a bad argument | Unity: scripts that call these on a component or a `GameObject` | `[assembly: MoonSharpShowMember(typeof(GameObject), "SendMessage")]`, or a method of your own ([why](MIGRATING.md#scripts-do-not-see-what-unitys-classes-call-by-name)) |
| `bad binary format (Invalid version)` | games that ship `Script.Dump` output | dump again; bytecode belongs to one version of the library and of Lua |
| `attempt to load a binary chunk (mode is 't')`, from `load(string.dump(f))` as `nil` and a message, from `DoString(dumpAsText)` as a `SyntaxErrorException` | scripts that copy functions through a dump, hosts that keep bytecode as text | a text is source; load your own dump with `DoStream`, `DoFile` or `require`, or set `script.Options.BinaryChunks = BinaryChunks.Allowed` when no text comes from a player |

```lua
print(#{1, 2, nil, 4}, "Z" < "a")       -- 2.0.0: 2 false, now: 4 true
print(1e15, 2^53, 1/0)                  -- 2.0.0 on Mono: 1E+15 9.00719925474099E+15 Infinity, now: 1000000000000000 9007199254740992 inf
print(select(2, pcall(error, {code = 7})).code)      -- now: 7
```

Messages that changed, old first:

| 2.0.0 | Now |
|---|---|
| `attempt to index a nil value` | `attempt to index local 't' (a nil value)`: the name of the variable or field, also for calls, arithmetic and `..` |
| `cannot convert a string to a clr type System.Int32` | `bad argument #1 'damage' to 'Hit' (int expected, got string)` |
| `function call doesn't match any overload`, for a missing argument | `bad argument #1 'damage' to 'Hit' (int expected, got no value)` |
| `cannot access field Speed of userdata<Hero>` | the same and `: it has no public member of that name` |
| `function is not a function and has no __call metamethod.` (`ArgumentException` of `script.Call`) | `a nil value is not a function and has no __call metamethod: does the script define the function that you call, and did the script load?` |
| an empty `Message` when a dead coroutine is resumed | `cannot resume dead coroutine` |
| `unexpected symbol near '='` for `if x = 1 then`, `unexpected symbol near '<eof>'` for a block without its `end` | Lua's texts: `'then' expected near '='`, `'end' expected (to close 'if' at line 1) near <eof>` |
| `table: 0000002A` from `tostring(t)` or `print(t)`, the same for functions, coroutines and userdata; `file (0000002A)` | `table: 0x0000002a`, `file (0x0000002a)`, as Lua writes an address |

`Script.VERSION` is "3.0.0.0". `_VERSION` is "Lua 5.5" in a Lua 5.5 script and "MoonSharp 3.0.0.0" in a Lua 5.2 script. `Script.LUA_VERSION` is
"5.5" whatever the script runs: ask `script.Options.LanguageVersion`.

## 3. C# that does not compile, or does not load

| Symptom | Who | Remedy |
|---|---|---|
| `CS1061: 'MoonSharpVsCodeDebugServer' does not contain a definition for 'Current'` | hosts that chose the script for VS Code | delete the line: the client sees every script of `AttachToScript` |
| `CS0535: ... does not implement interface member 'IDebugger.Update(WatchType, IEnumerable<WatchItem>, int)'` | hosts with a debugger of their own | add `int stackFrameIndex` |
| Such a debugger is asked less often: `GetAction` once for each statement, not for each instruction (3 times in a turn of `while true do x = x + 1 end`, it was 12) | a debugger that counts instructions to stop a script | [limits of the library](safe-scripts.md) |
| `MissingMethodException` for `set_Current`, `TypeLoadException` for a class with `IDebugger` | a DLL that was compiled against 2.0.0, such as a plugin, and uses one of the two members above | compile it again with the change. Any other such DLL runs as it is: a test runs one. The exception: one that calls `new Script()` and whose scripts use `io` or the system functions of `os` needs a new build with `new Script(CoreModules.Preset_Default)` |
| `CS0133`, `CS0182`: an expression that must be constant | `Script.VERSION` in an attribute, a `case` or a `const` | it is a field now: `static readonly` instead of `const` |
| Two warnings, `CS0618`: `JsonTableConverter.JsonToTable`, `SetClrToScriptCustomConversion<T>(Func<T, DynValue>)` | hosts with JSON or converters | `JsonTableConverter.ParseString(json, script).Table`; the second one had the warning in 2.0.0 |

The remote debugger and the VS Code debugger start, attach and detach with the calls of 2.0.0. The package of the remote
debugger of 2.0.0 does not load beside this library: take the new one.

## 4. In Unity

From the documentation, not from a run. Take the old `MoonSharp.Interpreter.dll` out of `Assets/Plugins` and add the package
([README](../README.md#unity-package-upm)); scripts that were saved as `.txt` in `Resources/MoonSharp/Scripts` load as before. A `.lua` file
is an asset now, and where a `.txt` copy lies beside a `.lua` file of the same name, delete one
([MIGRATING](MIGRATING.md#unityassetsscriptloader-loads-every-script-when-two-have-one-name)).

## What stayed

With the same output on 2.0.0 and here: `UserData.RegisterAssembly`, `RegisterType` in every `InteropAccessMode`, the automatic
policy, proxies, extension methods, `IUserDataType`, operators and metamethod attributes, overloads, `params`, `out`, indexers,
enums, custom converters, `[MoonSharpModule]`, `DynValue.NewCallback` with tail calls and yields, `script.Call`, coroutines from
C# with `AutoYieldCounter`, `UnityAssetsScriptLoader` with `require`, the presets of `CoreModules` by name, `PropertyTableAssigner`, the REPL,
and a descriptor that Hardwire 2.0.0 generated. An exception of C# still passes through `pcall` to the host.

You need nothing else to upgrade. To look something up, [MIGRATING.md](MIGRATING.md#index-by-topic) has every change with its reason, behind an index
by topic.
