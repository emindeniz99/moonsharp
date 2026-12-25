# Upgrading from MoonSharp 2.0.0

For a game that runs on the original MoonSharp 2.0.0 and puts this package in its place. The list was made by doing it, last on 2026-12-25: the
tutorials of the original, a host of 400 lines (registered types, events, coroutines, a loader, both debuggers, JSON, bytecode, code that Hardwire
2.0.0 wrote, a script of 120 lines) and 273 small cases ran on 2.0.0 from NuGet, then on this package with nothing else changed, on Mono
([the programs and their outputs](../src/DevTools/Research/UpgradeFrom2/README.md)). The small cases ran on .NET 10 too. A made-up game
written for 2.0.0 (items, a fight, a shop, a saved game, mods) was compiled with the C# compiler of Unity 2021.3, with nothing changed, and ran as
IL2CPP code of Unity 6000.0 with the line of part 1: the same output as on Mono. **Nobody did this in a Unity editor or on a phone.**

The page is in the order in which you need it: one line to write first, then what gives another result **without an error**, then what gives an
error, then C# that does not compile. In each table, what most games meet is on top.

## 1. One line first: the version of Lua

A new `Script` runs Lua 5.5; 2.0.0 ran Lua 5.2. This line, before the first `new Script()`, keeps every script in Lua 5.2
([in Unity](unity-setup.md#a-project-whose-scripts-are-lua-52)):

`Script.DefaultOptions.LanguageVersion = LuaVersion.Lua52;`

With it, the second table of part 2 and the first of part 3 are not for you. Of the 273 small cases, 78 give another result without an error with the
line and 104 without it; 8 and 25 give an error that 2.0.0 did not give.

## 2. Another result, and no error

Nothing tells you about these. Search your scripts for the ones that they use.

### With Lua 5.2 set, and in Lua 5.5

| What is different | Who meets it | The old result back |
|---|---|---|
| `hero.Health = 99.9` for an `int` of C# gives 100, it gave 99; 2.5 gives 2 and 3.5 gives 4 (halves to the even number). In Lua 5.5 it is an error | scripts that write `hero.Health = hp * 0.9` | the converter for `int` [below](#two-converters-and-the-random-numbers-of-200), or `math.floor(x)` in the script |
| After `math.randomseed(42)`, `math.random(1, 100)` gives 50, 76, 86; it gave 67, 15, 13 | games that make a level from a stored seed | the `math.random` [below](#two-converters-and-the-random-numbers-of-200) |
| `%.2f` of 1.005 is `1.00`, it was `1.01`; `%.0f` of 2.5 is `2`, it was `3`: the exact value counts, and halves go to the even digit | Unity and Mono: labels, prices, percentages. .NET 10 rounded this way before too | `("%.2f"):format(x + 1e-9)` for a positive `x` |
| `tostring(1 / 3)` is `0.33333333333333`, it was `0.333333333333333`: 14 digits as in Lua 5.2. Lua 5.5 writes 17: `100 * 1.1` is `110.00000000000001` there | text of a computed number that is saved or compared. On .NET 10 it had up to 17 digits before | `("%.15g"):format(x)` |
| `1e15`, `2^53`, `1/0` are `1000000000000000`, `9007199254740992`, `inf` as text; they were `1E+15`, `9.00719925474099E+15`, `Infinity` (on .NET 10 only the last) | text that is saved or compared | none |
| A sorted list has another order: `A B _x a b`, it was `_x a A b B`. `"Z" < "a"` is true: text compares by its characters, as in Lua | lists of names that a player sees | `script.Globals["less"] = (Func<string, string, bool>)((a, b) => string.Compare(a, b) < 0);` and `table.sort(t, less)` |
| `if io then` takes the other way, and `io`, `os.getenv`, `os.exit`, `os.remove`, `os.rename`, `os.tmpname` and `os.execute` are nil after a plain `new Script()` | .NET servers and tools. In Unity these were never there | `new Script(CoreModules.Preset_Default)` |
| `tonumber("1,000")` is nil, it was 1000; `tonumber("0x1F")` is 31, it was nil. `CastToNumber()` of C# does the same | scripts that read numbers with separators from a player or a file | `tonumber((s:gsub(",", "")))` |
| `#{1, 2, nil, 4}` is 4, it was 2; `table.unpack({1, 2, nil, 4})` gives four values, it gave two. `Table.Length` of C# is the same length | lists with a nil in them | none: do not put nil into a list |
| `f() or 3` and `f() and g()` give one value, they gave all that the last call returned | `return f() or 3` and `{ f() or 3 }`, where `f` returns several values | `local a, b = f()` and a test |
| `log[#log + 1] = f()`, where `f` adds to `log` too, **loses the entry of `f`**: the place is found before `f` runs. Before, both entries stayed. The same for `t[n] = f()` where `f` changes a global `n`; a local one is read last, as before | functions that add to the list, or move the counter, that their caller writes to | `local entry = f() log[#log + 1] = entry` |
| `local ok, e = pcall(error, {code = 7})`: `e` is the table, it was the text `bad argument #1 to 'error'`. `error(e, 0)` adds no position | scripts with error objects, or that look at the text | none: read `e.code` |
| `pcall` succeeds where 2.0.0 refused: a Lua function for an `Action` or `Func` of C#, `hero.Hurt.add(f)` on an `event Action<int>`, `for item in hero:Items()` on an `IEnumerable<string>`, `("%s"):format(nil)` | scripts that tried it and went another way | none |
| `load(string.dump(f))` is `nil` and a message: a text is no bytecode | scripts that copy a function through a dump | `script.Options.BinaryChunks = BinaryChunks.Allowed;`, only where no text comes from a player |
| `hero:Over(1.5)` calls `Over(float)`, it called `Over(int)` with 1 | C# methods with overloads for `int` and `float` | `hero:Over(math.floor(x))` |
| `p:Move(5)` changes the struct that the script holds; it changed a copy | scripts that call a method of a struct | none |
| After `t[p] = 1` with a struct `p`, `p.X = 5` leaves the key as it was: `t[p]` is nil then. A new struct with the old value finds it | scripts that use a `Vector3` or another struct as a key and change it | none: `t[p] = nil` first, then the change, then `t[p] = 1` |
| `os.time{year = 2020, month = 1, day = 1}` reads local time, it read UTC | scripts that make a time from a date | `local x = os.time(t) local u = os.date("!*t", x) u.isdst = nil x = x * 2 - os.time(u)` |
| `math.fmod(-5, 3)` is -2, it was 1; `math.modf(-2.5)` is -2 and -0.5, it was -3 and 0.5 | scripts with negative numbers | `a % b`; `math.floor(x)` and `x % 1` |
| `5 % -3` is -1, it was -4; `-5 % -3` is -2, it was 1. A positive divisor gives what it gave | scripts with a negative divisor | none |
| `json.serialize({1, 2, x = 3})` is an object with all three, it was `[1,2]`; `{1, nil, 3}` is `{"1":1,"3":3}`, it was `[1]`; a key that was set to nil is left out, it was `null` | scripts that send or save JSON | none: keep lists and named fields in tables of their own |
| `i, t[i] = i + 1, 20` stores into `t[1]`, it stored into `t[2]` | scripts that change an index in the same assignment | `i = i + 1 t[i] = 20` |
| `("a+b"):match("%p")` finds the `+`: `%p` has `$`, `+`, `<`, `=`, `>`, `^`, `~`, `\|` and the backtick too | scripts that take text apart | the set ``[!"#%%&'()*,%-./:;?@%[\\%]_{}]`` |
| `os.date("%c")` and `os.date("%x")` are `Thu Jan  1 00:00:00 1970` and `01/01/70`, they were `Thursday, 01 January 1970 00:00` and `01/01/1970` | text of a date | `os.date("%A, %d %B %Y %H:%M")`, `os.date("%m/%d/%Y")` |
| The order of `pairs` after two or more keys were set to nil and came back | scripts that count on the order | none: sort the keys |

```lua
print(#{1, 2, nil, 4}, "Z" < "a", math.fmod(-5, 3), tonumber("1,000"))      -- 2.0.0: 2 false 1 1000, now: 4 true -2 nil
print(1e15, 2^53, 1/0)            -- 2.0.0 on Mono: 1E+15 9.00719925474099E+15 Infinity, now: 1000000000000000 9007199254740992 inf
```

In C#:

| What is different | Who meets it | The old result back |
|---|---|---|
| `Table.Pairs`, `Keys` and `Values` leave out the keys that a script set to nil. `Table.Remove` of such a key is false, it was true | hosts that count or save what is in a table | none |
| `DynValue.NewNumber(5).ToObject()`, and a value of a table without a script such as `JsonTableConverter.JsonToTable(json)`, is a `long`, **also with Lua 5.2 set**: a cast to `double` is an `InvalidCastException`, `is double` is false | hosts that read JSON or their own values as `object` | the converter for `object` [below](#two-converters-and-the-random-numbers-of-200), or give the script: `JsonToTable(json, script)` |
| `ReferenceID` counts for each script: the objects of two scripts can have the same one. The number in `table: 0x00000001` is this one | hosts with one dictionary for the objects of several scripts | none: use the object as the key |
| `CallStack` of an exception has at most 201 items, the first and the last 100 calls and one for the others | hosts that count the calls | none; `StackTrace` names how many there were |
| `script.Call(f, new object[0])` gives the function no argument, it gave one nil; `script.CreateCoroutine((object)f).Coroutine.Resume()` too | functions that count with `select("#", ...)` | `script.Call(f, DynValue.Nil)` |
| `grid[f()] = value` gives an indexer with two arguments only the first result of `f`, it gave both. With a constant or a local variable as the value it still gives both | hosts with an indexer such as `this[int x, int y]` | `local x, y = f() grid[x, y] = value` |
| A coroutine with `AutoYieldCounter` comes back fewer times for the same work: one instruction does more | hosts that count the resumes, or that do a fixed number of them in a frame | a smaller counter |
| A debugger of your own is asked less often: `GetAction` once for each statement, not for each instruction | a debugger that counts instructions to stop a script | [limits of the library](safe-scripts.md) |
| In a release build of Unity the VS Code debug server does nothing: `Start` writes one line to the log and opens no port | games that debug release builds | the scripting define `MOONSHARP_DEBUG_SERVER` ([debugging.md](debugging.md#in-unity)) |

### Only in Lua 5.5

The line of part 1 brings all of these back.

| What is different | Who meets it | In a Lua 5.5 script |
|---|---|---|
| The screen shows `5.0` where it showed `5`: the result of `/`, `^` and `math.sqrt`, and each `double` and `float` that C# gives | nearly every game | `//` for a whole number, or `("%d"):format(x)` |
| **`t["slot" .. 4 / 2]` is another key**: `slot2.0`, it was `slot2`. A name of a file, a scene or a field that is made from a number changes in the same way | scripts that make names | `4 // 2` |
| `table["hp"] is double` is false in C#, and `ToObject() as double?` is null: a whole number is a `long` | hosts that read values as `object`. A plain cast is an `InvalidCastException` | the converter for `object` [below](#two-converters-and-the-random-numbers-of-200) |
| `==` and `<` of a script on a C# object give other answers | a class whose `Equals(object)` or `CompareTo(object)` tests `obj is double` | the same converter, or test `long` too |
| **`{..., n = select("#", ...)}` and `{f(), x = 1}` have one value of `...` and `f()`**, as in Lua; they had all | scripts that pack their arguments. No error, the others are missing | `table.pack(...)`, or the call last: `{x = 1, f()}` |
| `hero:Over(10 / 2)` calls `Over(float)`, it called `Over(int)` | C# methods with overloads | `10 // 2` |
| `("é"):upper()` stays `é`, and `%a`, `%w`, `%l` find only the letters a to z | games with text that is not English | `script.Globals["string", "upper"] = DynValue.NewCallback((c, a) => DynValue.NewString(a.AsType(0, "upper", DataType.String).String.ToUpperInvariant()));` |
| Whole numbers from 2^63 on wrap to negative ones | idle games, hashes | a float: `1e18 * 10`, `x * 1.0` |
| `==` asks `__eq` also when the two tables have different ones; `__ipairs` is not called, and `ipairs` reads through `__index` | libraries with metatables | give both the same `__eq`, or use `rawequal`; `__index` or `__pairs` |
| `for w in s:gmatch("([^,]*)")` gives no empty text after each word | scripts that split text; most have a test for it | nothing: the result is the one you want |

```lua
print(10 / 2, 7 // 2, 3 | 4)            -- 2.0.0: 5 and two syntax errors, now: 5.0 3 7
print("slot" .. 4 / 2, "slot" .. 4 // 2)      -- 2.0.0: slot2 and a syntax error, now: slot2.0 slot2
print(9007199254740993)                 -- 2.0.0: 9.00719925474099E+15, now: 9007199254740993
```

### Two converters, and the random numbers of 2.0.0

Each of these was tried against 2.0.0, with Lua 5.2 and with 5.5. `math.random` gave the same 1,000 numbers in each of its forms, for twelve
seeds, on Mono and on .NET 10. Put them where the game registers its types; a converter is for all scripts.

```csharp
// A fraction for an int of C# is cut off again, also in Lua 5.5. The same line for long, byte and so on, each for itself.
Script.GlobalOptions.CustomConverters.SetScriptToClrCustomConversion(DataType.Number, typeof(int), v => (int)v.Number);

// Where C# takes an object, a number is a double again: ToObject(), table["hp"], Equals(object). Digits above 2^53 are lost, as in 2.0.0.
Script.GlobalOptions.CustomConverters.SetScriptToClrCustomConversion(DataType.Number, typeof(object), v => v.Number);

// The numbers that 2.0.0 made from a seed, for each script that needs them.
var script = new Script();
var random = new System.Random();
script.Globals["math", "randomseed"] = DynValue.NewCallback((context, args) =>
{
    random = new System.Random((int)args.AsType(0, "randomseed", DataType.Number).Number);
    return DynValue.Nil;
});
script.Globals["math", "random"] = DynValue.NewCallback((context, args) =>
{
    if (args[0].IsNil())
        return DynValue.NewNumber(random.NextDouble());

    int m = (int)args.AsType(0, "random", DataType.Number).Number, n = args[1].IsNil() ? 1 : (int)args.AsType(1, "random", DataType.Number).Number;
    return DynValue.NewNumber(random.Next(Math.Min(m, n), Math.Max(m, n) + 1));
});

script.DoString("math.randomseed(42) level = math.random(1, 100) hp = 100");
Console.WriteLine((double)script.Globals["level"] + " " + (double)script.Globals["hp"] + " " + DynValue.NewNumber(99.9).ToObject<int>());
```

## 3. An error where there was none

In Lua 5.5 only; the line of part 1 brings the old behaviour back:

| Error | Who meets it | Write |
|---|---|---|
| `InvalidCastException` in C# at `(double)value.ToObject()` or `(double)table["hp"]` | every host that reads numbers as `object` | `value.Number`, `value.ToObject<double>()`, or the converter for `object` above |
| `bad value for 'Health' (number 99.9 has no integer representation: use // or math.floor)` | scripts that give a fraction to an `int` of C# | `math.floor(x)`, or the converter for `int` above |
| `bad argument #1 to 'format' (number has no integer representation)` for `("%d"):format(3.7)`; it gave 3. The same for every function of the library that takes a whole number: `s:sub(1, #s / 2)` with a text of 5, `s:rep(2.5)`, `math.random(x / 2)`, `string.char`, `select`, `table.concat` | scripts that show or count with the result of a division | `math.floor(x)`, or `//`. `("%.0f"):format(x)` rounds: 3.7 gives 4 |
| `attempt to call a nil value (global 'unpack')`, `attempt to call a nil value (field 'pow')` for `math.pow`, `attempt to index a nil value (global 'bit32')` | old scripts | `table.unpack`, `x ^ y`, `&` `\|` `<<` `>>` `~` |
| A whole file does not load: `attempt to assign to const variable 'i'` | a script that changes the variable of its `for` loop | a second variable |
| `unexpected symbol near '\|'` | scripts with the lambda `\|x\| x * 2` | `function(x) return x * 2 end` |
| `attempt to perform 'n%0'` | `x % 0` with whole numbers; it was nan | test for 0 |

[lua-5.2-to-5.5.md](lua-5.2-to-5.5.md) has the rest of this step, and what the new version gives in return.

With Lua 5.2 set too:

| Error | Who meets it | The old behaviour back |
|---|---|---|
| `attempt to index a nil value (global 'io'): this script was created without files; ...`, the same for `os.exit`, `os.remove`, `os.rename`, `os.tmpname`, `os.getenv`, `os.execute` | .NET servers and tools whose scripts use files or the system after a plain `new Script()`, `Script.RunString` or `RunFile` | `new Script(CoreModules.Preset_Default)`. `require` and `dofile` still read Lua files from the disk: for a script that you do not trust, [`Script.CreateSandboxed()`](safe-scripts.md) has none of it |
| `cannot convert a number to a clr type System.Byte` for 300, `System.UInt32` for -1; they wrapped to 44 and 4294967295. A Lua 5.5 script and `DynValue.NewNumber(300).ToObject<byte>()` say `integer 300 is out of range for Byte` | scripts and hosts with a number outside the type of C# | a wider type, or a converter: `typeof(byte), v => unchecked((byte)(long)v.Number)` |
| `cannot convert a number to a clr type System.Char`; 65 gave `6`, the first character of its text | scripts that give a number to a `char` of C# | a text: `string.char(65)`, or `tostring(x)` for what it was |
| `bad binary format (the chunk was made by another version of MoonSharp: make this bytecode again with this version)` | games that ship `Script.Dump` output | none: dump again; bytecode belongs to one version of the library and of Lua |
| `attempt to load a binary chunk (mode is 't')`, a `SyntaxErrorException` of `DoString(dumpAsText)` | hosts that keep bytecode as text | load your own dump with `DoStream`, `DoFile` or `require`, or `script.Options.BinaryChunks = BinaryChunks.Allowed;` when no text comes from a player |
| `SendMessage is a method of UnityEngine.GameObject that reaches C# by a name in text`, the same for `Invoke`, `InvokeRepeating` and `BroadcastMessage`; `StartCoroutine("Name")` is a bad argument | Unity: scripts that call these on a component or a `GameObject` | `[assembly: MoonSharpShowMember(typeof(GameObject), "SendMessage")]`, or a method of your own ([why](MIGRATING.md#scripts-do-not-see-what-unitys-classes-call-by-name)) |
| `bad argument #1 to 'format' (not a non-negative number in proper range)` for `("%x"):format(-1)`; `("hello"):sub()` and `math.random(0)` are errors | scripts that use these | none, as in Lua 5.2; `("%x"):format(x % 2^32)` for 32 bits |

Code that looks into the text of an error finds another text. The fields of the exception stay: [`Kind`, `Line`, `VariableName`](features.md#errors-as-data).
Messages that changed, old first:

| 2.0.0 | Now |
|---|---|
| `attempt to index a nil value` | `attempt to index local 't' (a nil value)`: the name of the variable or field, also for calls, arithmetic and `..` |
| `cannot convert a string to a clr type System.Int32` | `bad argument #1 'damage' to 'Hit' (int expected, got string)` |
| `function call doesn't match any overload`, for a missing argument | `bad argument #1 'damage' to 'Hit' (int expected, got no value)` |
| `cannot access field Speed of userdata<Hero>` | the same and `: it has no public member of that name` |
| `function is not a function and has no __call metamethod.` (`ArgumentException` of `script.Call`) | `a nil value is not a function and has no __call metamethod: does the script define the function that you call, and did the script load?`. On .NET and Mono an `ArgumentException` adds a line with `Parameter name: function` |
| `chunk_9:(1,0-18):` for a text without a name, `DoString(code)` | the same with another number, such as `chunk_8`. Give the text a name: `DoString(code, null, "shop.lua")` |
| `bad argument #1 to 'error' (string expected, got table)`, the `Message` of the exception for `error({code = 1})` | `(error object is a table value)`, or the text of its `__tostring`. The table is in `ScriptRuntimeException.ErrorValue` |
| `cannot convert clr type System.Random` | the same and `: it is not registered, call UserData.RegisterType for it first` |
| an empty `Message` when a dead coroutine is resumed | `cannot resume dead coroutine` |
| `unexpected symbol near '='` for `if x = 1 then`, `unexpected symbol near '<eof>'` for a block without its `end` | Lua's texts: `'then' expected near '='`, `'end' expected (to close 'if' at line 1) near <eof>`; `<eof>` has no quotes |
| `table: 0000002A` from `tostring(t)` or `print(t)`, the same for functions, coroutines and userdata; `file (0000002A)` | `table: 0x0000002a`, `file (0x0000002a)`, as Lua writes an address |

`Script.VERSION` is "3.0.0.0". `_VERSION` is "Lua 5.5" in a Lua 5.5 script and "MoonSharp 3.0.0.0" in a Lua 5.2 script. `Script.LUA_VERSION` is
"5.5" whatever the script runs: ask `script.Options.LanguageVersion`.

## 4. C# that does not compile, or does not load

The C# code of the tutorials and of the host, compiled as Unity does it, with the C# compiler of 2021.3 and with that of 6000.0, stops at the first two rows and
at nothing else but the debugger in the browser. 150 more calls, written as old code writes them, stop at `Table` and at `new Script(0)`. All compilers agree.

| Symptom | Who | Remedy |
|---|---|---|
| `CS1061: 'MoonSharpVsCodeDebugServer' does not contain a definition for 'Current'` | hosts that chose the script for VS Code | delete the line: the client sees every script of `AttachToScript` |
| `CS0535: ... does not implement interface member 'IDebugger.Update(WatchType, IEnumerable<WatchItem>, int)'` | hosts with a debugger of their own | add `int stackFrameIndex` |
| `CS0509: cannot derive from sealed type 'Table'`, the same for `Closure`, `Coroutine` and `UserData` | hosts with a class derived from one of them | keep the `Table` in a field of your class |
| `CS0234: The type or namespace name 'RemoteDebugger' does not exist in the namespace 'MoonSharp'` | hosts that start the debugger in the browser, `new RemoteDebuggerService()`. Its page needs Flash, which no browser has | the debugger for VS Code: `var server = new MoonSharpVsCodeDebugServer(41912).Start(); server.AttachToScript(script, "game");` ([the lines](MIGRATING.md#the-flash-debugger-is-gone)) |
| `CS0121: The call is ambiguous` for `new Script(0)` | hosts that wrote 0 for no modules | `new Script(CoreModules.None)` |
| `CS1503`, `CS1729` or `CS1061` for `DebugService.ResetBreakPoints(source, lines)` with a `HashSet<int>`, `new MoonSharpVsCodeDebugServer(script, port)` and `GetDebugger()` | hosts with a debugger of their own, or with the calls that 2.0.0 called obsolete | [the list of members](MIGRATING.md#what-of-the-public-api-of-moonsharp-200-is-gone-or-different) |
| `MissingMethodException` for `set_Current`, `TypeLoadException` for a class with `IDebugger` | a DLL that was compiled against 2.0.0, such as a plugin, and uses one of the two members above | compile it again with the change. Any other such DLL runs as it is: a test runs one. The exception: one that calls `new Script()` and whose scripts use `io` or the system functions of `os` needs a new build with `new Script(CoreModules.Preset_Default)` |
| `CS0133`, `CS0182`: an expression that must be constant | `Script.VERSION` in an attribute, a `case` or a `const` | it is a field now: `static readonly` instead of `const` |
| Two warnings, `CS0618`: `JsonTableConverter.JsonToTable`, `SetClrToScriptCustomConversion<T>(Func<T, DynValue>)` | hosts with JSON or converters | `JsonTableConverter.ParseString(json, script).Table`; the second one had the warning in 2.0.0 |

The VS Code debugger starts, attaches and detaches with the calls of 2.0.0.

## 5. In Unity

With the compilers and IL2CPP of Unity, not in an editor. In this order:

1. **Close Unity and delete the old MoonSharp.** The Asset Store's 2.0.0 is source: the folder `Assets/Plugins/MoonSharp` with its `.meta` file. It came with
   test scripts too, `000-sanity.t.txt` to `320-stdin.t.txt` in `Assets/Resources/MoonSharp/Scripts`, which your game carries and loads until you delete them.
   Others have `MoonSharp.Interpreter.dll` under `Assets/Plugins`. When the old one stays, every file that uses MoonSharp has
   `CS0433: The type 'Script' exists in both 'MoonSharp.Interpreter, ...' and 'Assembly-CSharp-firstpass, ...'`.
2. **Add the package** ([README](../README.md#1-get-the-package)), and `org.moonsharp.debugger.vscode` if the game starts the debugger: without it `MoonSharp.VsCodeDebugger` is
   `CS0234`.
3. **Add the file with the line of part 1** ([LuaSettings](unity-setup.md#a-project-whose-scripts-are-lua-52)).
4. Code in an assembly definition of its own lists `MoonSharp.Interpreter` under its references.

Your types can stay registered as they are. Generated bindings are the faster way in a player and a step for later ([source-generator.md](source-generator.md)).
Scripts that were saved as `.txt` in `Resources/MoonSharp/Scripts` load as before. A `.lua` file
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
