# The public face of the JavaScript engine

What a game sees of the engine, whole. Everything else in `JsEngine.dll` is internal. What is public can never be taken back, so this is small on purpose: fifteen types, three of them attributes.
The names are working names. The code is in [Engine/Api](Engine/Api), and [Tests/Api](Tests/Api) checks this page: the samples below are compiled and run, and the list at the end is compared with
the DLL.

## A first script

```csharp
using var engine = new Engine(new EngineOptions
{
	TimeLimitMs = 100,
	MemoryLimit = 32 * 1024 * 1024,
	Console = (level, text) => Debug.Log(text),
	UnhandledError = e => Debug.LogError(e.Message),
});

engine.Run("function add(a, b) { return a + b; }", "math.js");
double five = engine.Global.Get("add").Call(2, 3).AsNumber();
```

A file name that ends in `.ts` makes it TypeScript. `Run` gives the value of the last expression. `var` and functions of a script are properties of `Global`; `let`, `const` and `class` at its top are not,
as in a browser: `engine.Run("Player")` gives them.

## In a game's frame loop

```csharp
public void Awake(string code)
{
	m_Engine = new Engine(new EngineOptions { TimeLimitMs = 50, UnhandledError = e => Debug.LogError(e.Message) });
	m_Engine.Run(code, "game.ts");
	m_Update = m_Engine.Global.Get("update");
}

public void Update(float deltaTime)
{
	m_Update.Call(deltaTime);
	m_Engine.Tick(deltaTime);
}

public void OnDestroy()
{
	m_Engine.Dispose();
}
```

`Tick` runs what promises have waiting, then the callbacks of `setTimeout` and `setInterval` whose time has come. Nothing of that happens at another time, so a script never runs where the game does
not expect it. A game that is paused gives 0 seconds.

A call with up to three arguments makes no garbage, nor do `Get`, `Set`, `Tick` and a call from the script into C#: 0 bytes in 20,000 rounds of all of them (a test). With more arguments, keep the array.

## Values

```csharp
JsValue player = engine.NewObject();
player.Set("name", "Ada");
player.Set("hp", 100);
JsValue items = engine.NewArray();
items.Set(0, "sword");
player.Set("items", items);
engine.Global.Set("player", player);

engine.Run("player.hp -= 30; player.items.push('shield');");
double hp = player.Get("hp").AsNumber();
double count = items.Get("length").AsNumber();
string second = items.Get(1).AsString();

foreach (string name in player.Keys())
	Debug.Log(name + ": " + player.Get(name));

string json = engine.Global.Get("JSON").Invoke("stringify", player).AsString();
```

`JsValue` is a struct. Numbers, texts and truth values become one by themselves; `AsNumber`, `AsString` and `AsBoolean` give them back and never convert: a text where a number should be is an exception.
`default` is `undefined`. Objects belong to their engine, and giving one to another engine is an exception.

## Functions of C#

```csharp
engine.Global.Set("playSound", engine.NewFunction("playSound", arguments =>
{
	sounds.Add(arguments[0].AsString());
	return default;
}));
```

An exception in it is an `Error` that the script can catch. If the script does not, C# gets a `JsException` with the first one as its `InnerException`.

## Classes of a game

```csharp
[JsExport]
public partial class Boss
{
	public int Hp { get; set; } = 100;
	public string Name { get; set; } = "Ogre";
	public event Action<int> Hurt;

	public int Hit(int damage)
	{
		Hp -= damage;
		Hurt?.Invoke(damage);
		return Hp;
	}

	[JsHidden] public void Save() { }
}

[JsExport] public delegate int Damage(Boss target, int power);
```

```csharp
JsExports.AddTo(engine); // everything with [JsExport] in this assembly
var boss = new Boss();
engine.Global.Set("boss", engine.Export(boss));

engine.Run("boss.name = 'Troll'; boss.onHurt(n => { boss.name += n; }); const damage = (target, power) => target.hit(2 * power);");
Damage damage = engine.Run("damage").To<Damage>(); // once
int left = damage(boss, 5);
Boss same = engine.Run("boss").To<Boss>();
```

A source generator in the package writes the calls, so nothing uses reflection and numbers make no garbage. [Interop](Interop/README.md) has the rules: names, overloads, structs, what is left out.

What only generated code calls (`JsCall`, `JsClass` ..) has to be public for the compiler. It stands in the namespace `JsEngine.Generated`, which this page does not promise.

For an object that C# has already, such as a component, `engine.Attach(o, type)` makes the script's object, with a class that extends the exported one; `value.To<Action<float>>("update")` is a method with its
`this`, to call in every frame. `JsBehaviour` of the Unity package does that.

## Errors

```csharp
try
{
	engine.Run("function f() {\n  return missing.name;\n}\nf();", "enemy.js");
}
catch (JsException e)
{
	Debug.LogError(e.Message);                       // ReferenceError: missing is not defined (enemy.js:2:10)
	Debug.Log(e.FileName + " " + e.Line);            // enemy.js 2
	Debug.Log(e.ScriptStack);                        // with "at f (enemy.js:2:10)" and "at enemy.js:4:1"
}
```

One type for all: a mistake in the syntax, an error of a script, and a limit (`IsLimit`), which no `try` of a script can catch. After each of them the engine goes on working. What a script holds in its
global variables stays there, also when that is why the memory was used up: then a new engine is the way out.

## Promises

```csharp
engine.Global.Set("load", engine.NewFunction("load", arguments =>
{
	download = arguments.Engine.NewPromise();
	return download.Value;
}));
JsValue level = engine.Run("async function start() { return 'level ' + await load('one.json'); } start()");

// In the frame in which it is there
download.Resolve("one");

// Every frame
engine.Tick(0.016);
if (level.TryGetResult(out JsValue name))
	Debug.Log(name.AsString());
```

`TryGetResult` is `await` for a coroutine: false while it waits, an exception if it was rejected. Ask once when you get the promise; from then on its error is yours and not an unhandled one.

## Modules

```csharp
using var engine = new Engine(new EngineOptions
{
	ModuleLoader = (specifier, importer) => files.TryGetValue(specifier, out string code) ? new JsSource(specifier, code) : null,
});

JsValue main = engine.Import("./main.ts");
double damage = main.Invoke("start").AsNumber();
```

The engine opens no file. If a module waits for something at its top, `Import` gives the promise of its exports; `TryGetResult` serves both.

## Scripts that run often, and parts of the library

```csharp
using var engine = new Engine(new EngineOptions { Libraries = { JsLibrary.TypedArrays } });

CompiledScript script = engine.Compile("var runs = (globalThis.runs || 0) + 1; new Uint8Array(runs).length", "count.js");
script.Run();
double runs = script.Run().AsNumber();
```

`Compile` finds mistakes in the syntax without running anything. A `JsLibrary` that no code names is stripped from the finished game. Today only the typed arrays can be left out that way.

## Threads

One thread at a time. An engine may be made and filled on a loading thread and used on the main thread later. Using it while another thread is in a call is an `InvalidOperationException`, as a help
and not as a lock: two threads that come at the same moment can both get in.

## What the others do, and what is taken from them

Read on 2026-12-25: Jint's README, guides and `Engine.cs` on its main branch (version 5, unreleased); PuerTS's `JsEnv.cs` and `ScriptEnv.cs` at `54f7c320`; ours is `Script` of this repository.

| | Jint | PuerTS | MoonSharp | Here |
|---|---|---|---|---|
| Run | `Evaluate`, `Execute` | `Eval`, `Eval<T>` | `DoString`, `LoadString` | `Run`, and `Compile` for later |
| Functions | `Invoke("name", ..)` | `Eval<Action<int>>`, with `UsingAction<int>()` before it on some platforms | `script.Call(function, ..)` | the function is a value: `f.Call(..)`. Delegate types only with generated code |
| C# in scripts | `SetValue("name", delegate)`, by reflection | all of C#, by reflection or generated code | delegates and registered types | one delegate, `JsCallback`; classes and delegate types from a source generator |
| Frame loop | `Tasks.ProcessTasks()` | `Tick()` | none needed | `Tick(seconds)`, with timers |
| Modules | `UseModules(folder or loader)` | `ExecuteModule`, `ILoader` | `ScriptLoader` | `Import`, a function as the loader: no folder, since a phone has none |
| Limits | time, statements, memory | none in these two files | time, memory | time, memory |
| Errors | `JavaScriptException` with `Location` | | `ScriptRuntimeException`, `SyntaxErrorException` | one `JsException` with the place |
| Two threads | an exception | | an exception | an exception |

From Jint and MoonSharp: the exception for a second thread. From PuerTS: `Tick`. From MoonSharp: one type for every value, and an error text that has its place in it.

## Left out, on purpose

Each can come later without a change to what is here; none can go once it is in.

| | Until then |
|---|---|
| `new` from C# | `engine.Run("(...a) => new Player(...a)")`, once, and call that; `Attach` if the object is there |
| `Task` and `Awaitable` for promises | `TryGetResult` in a coroutine |
| `Delete`, `Has`, symbols as keys | `engine.Global.Get("Reflect").Invoke("deleteProperty", o, "name")` |
| Sharing compiled scripts between engines | the code has names of its engine in it |
| Turning `eval` and `new Function` off | `engine.Run("delete globalThis.eval; delete (() => 1).__proto__.constructor; delete globalThis.Function")` |
| How much memory is used | |

## Classes of the game

A source generator writes the code that gives C# classes to scripts ([Interop](Interop/README.md)). A game writes (`Interop/Tests` tests it):

```cs
[JsExport] public delegate int Damage(Enemy target, int power);

[JsExport] public partial class Enemy { .. }

JsExports.AddTo(engine);                                 // everything that this assembly exports; generated
engine.Global.Set("boss", engine.Export(boss));          // the object for a script
var damage = engine.Run("damage").To<Damage>();          // a function of a script as a delegate: the fastest call, and no garbage
var target = engine.Run("boss.target").To<Enemy>();      // and an object of C# back
```

- **One name for one thing.** The generator came with an engine class of its own, `JsScript`, and a second `JsException`. Both are gone: it is `Engine` here, whose only addition is
  `Export`, and `JsValue` got `To<T>`. `Set(name, object)` went, because `Set` with a `JsValue` is there and an object that is not exported should fail where it is exported.
- **After `Dispose`** a function of a script that an event of C# still has does nothing, so that a script that was loaded again does not answer twice. Any other delegate of it is an exception.
- What only generated code calls is public for the compiler, and in `JsEngine.Generated`. This page does not promise it: it goes with the generator of the same version.

## Bytes and big integers

```cs
var options = new EngineOptions { Libraries = { JsLibrary.TypedArrays, JsLibrary.BigIntegers } };
handler.Call(engine.NewBytes(new ArraySegment<byte>(buffer, 0, length)));   // a packet for a script: a Uint8Array over the same memory
socket.Send(script.Invoke("pack").AsBytes());                               // and what a script has packed
```

- **`NewBytes` takes an `ArraySegment<byte>`**, which a `byte[]` turns into by itself, since packets come in buffers that are longer than they are. The script gets a `Uint8Array`, whose elements it can read at once; for
  other numbers `new DataView(b.buffer, b.byteOffset, b.byteLength)`.
- **Nothing is copied**, in both directions. It is safe: the memory is an array of .NET, each access is checked, and a script cannot change its length. Who uses the buffer again for the next packet copies what
  a script is to keep: `new Uint8Array(b)` there. `b.buffer` shows the whole array, not only the part.
- **`AsBytes` and not `To<byte[]>()`**, because an array of its own would always be a copy. `AsBytes().ToArray()` makes one.
- **A big integer has the type `JsType.BigInt`** and no conversion: an id of 64 bits goes as a text, `BigInt(text)` and `String(id)`. Both groups are off by default, because a game that does not name them does not contain them.

## A debugger

`engine.StartDebugger(port)`, before the first script is read, lets VS Code stop the scripts, over the Debug Adapter Protocol and a socket of this machine; `Dispose` closes it. It is a method and no option
of `EngineOptions`, so a game that does not call it does not contain the code. `engine.WaitForDebugger(ms)` is for scripts that run at the start.

## In Unity

[Unity](Unity) is the package; its [README](Unity/README.md) is what a game's author reads. `Unity/stage.sh OUT ZIP` writes it, as a folder and as a zip for `Packages`. `Unity/check.sh` checks it,
with `UNITY_DATA` also with Unity's own compilers and assemblies, which are never in the repository.

- **Three assemblies:** `JsEngine`, which does not refer to Unity, `JsEngine.Unity` with the public types below, and `JsEngine.Editor` with the importer.
- **`JsFile`**, the asset for a `.js` or `.ts` file, and not `TextAsset`: it knows its path, for errors and for links in the Console, and holds the files that it imports, so a player needs no list of modules.
- **`JsGame`**, the engine that all components share, and not one engine for each: a hundred enemies would be a hundred standard libraries. It has `Engine`, `Options`, `Add(exports)` and `Import(file)`.
- **`JsBehaviour`**, the component: one object of the file's default class for each. A class that extends it is the component for the script, by `Attach`. One loop calls them all.
- **`UnityTypes.AddTo(engine)`** gives an engine of your own what `JsGame` gives to its engine: what games call often of Unity's types, and `getComponent`.
- **No `link.xml`:** generated code names every member that scripts can use, and the engine uses no reflection. What no code names may be stripped.
- **A changed file starts all scripts again** in a new engine, once all files are read without a mistake. Keeping the variables of the old ones would bring back exactly the numbers that somebody has just changed.

## What it costs

.NET 10, x64, a shared machine, the best of 20 rounds, with a time limit set (`dotnet run -c Release speed` in `Tests/Api`). IL2CPP is not measured.

| | ns |
|---|---|
| `f.Call(1)` | 76 |
| `o.Invoke("hit", 1)` | 99 |
| `o.Get("hp")` | 66 |
| `o.Set("hp", 1)` | 96 |
| `Tick` with nothing to do | 51 to 69 |
| a script calls a function of C# | 58 to 88 |

## The whole surface

`dotnet run -c Release update` in `Tests/Api` writes this list. Look at each line that it adds: it stays for ever.

<!-- surface -->

```text
CompiledScript.Run(): public JsValue
CompiledScript: sealed class
ConsoleLevel.Debug:  = 0
ConsoleLevel.Error:  = 4
ConsoleLevel.Info:  = 2
ConsoleLevel.Log:  = 1
ConsoleLevel.Warn:  = 3
ConsoleLevel: enum : int
Engine..ctor(): public constructor
Engine..ctor(EngineOptions options): public constructor
Engine.Attach(object o, JsValue type): public JsValue
Engine.Compile(string code, string fileName = "script.js"): public CompiledScript
Engine.Dispose(): public void
Engine.Export(object o): public JsValue
Engine.Global: public JsValue { get; }
Engine.Import(string specifier): public JsValue
Engine.NewArray(): public JsValue
Engine.NewBytes(ArraySegment<byte> bytes): public JsValue
Engine.NewFunction(string name, JsCallback callback): public JsValue
Engine.NewObject(): public JsValue
Engine.NewPromise(): public JsPromise
Engine.Run(string code, string fileName = "script.js"): public JsValue
Engine.StartDebugger(int port = 0): public int
Engine.Tick(double deltaSeconds = 0): public void
Engine.WaitForDebugger(int milliseconds): public bool
Engine: sealed class : IDisposable
EngineOptions..ctor(): public constructor
EngineOptions.Console: public Action<ConsoleLevel, string> { get; set; }
EngineOptions.Libraries: public IList<JsLibrary> { get; }
EngineOptions.MemoryLimit: public long { get; set; }
EngineOptions.ModuleLoader: public Func<string, string, JsSource> { get; set; }
EngineOptions.RandomSeed: public long? { get; set; }
EngineOptions.TimeLimitMs: public int { get; set; }
EngineOptions.TimeZoneMinutes: public int { get; set; }
EngineOptions.TimeZoneName: public string { get; set; }
EngineOptions.UnhandledError: public Action<JsException> { get; set; }
EngineOptions: sealed class
JsArguments.Count: public int { get; }
JsArguments.Engine: public Engine { get; }
JsArguments.Item[int index]: public JsValue { get; }
JsArguments.This: public JsValue { get; }
JsArguments: ref struct
JsCallback: delegate JsValue (JsArguments arguments)
JsException.Column: public int { get; }
JsException.ErrorText: public string { get; }
JsException.FileName: public string { get; }
JsException.IsLimit: public bool { get; }
JsException.Line: public int { get; }
JsException.ScriptStack: public string { get; }
JsException.StackTrace: public override string { get; }
JsException.Value: public JsValue { get; }
JsException: sealed class : Exception, ISerializable
JsExportAttribute..ctor(): public constructor
JsExportAttribute..ctor(params Type[] types): public constructor
JsExportAttribute.Name: public string { get; set; }
JsExportAttribute.Only: public string[] { get; set; }
JsExportAttribute.TypeScript: public string { get; set; }
JsExportAttribute.Types: public Type[] { get; }
JsExportAttribute: sealed class : Attribute
JsHiddenAttribute..ctor(): public constructor
JsHiddenAttribute: sealed class : Attribute
JsLibrary.BigIntegers: public static JsLibrary { get; }
JsLibrary.TypedArrays: public static JsLibrary { get; }
JsLibrary: sealed class
JsNameAttribute..ctor(string name): public constructor
JsNameAttribute.Name: public string { get; }
JsNameAttribute: sealed class : Attribute
JsPromise.Reject(string message): public void
JsPromise.Resolve(JsValue result = default): public void
JsPromise.Value: public JsValue { get; }
JsPromise: sealed class
JsSource..ctor(string name, string code): public constructor
JsSource.Code: public string { get; }
JsSource.Name: public string { get; }
JsSource: sealed class
JsType.BigInt:  = 8
JsType.Boolean:  = 2
JsType.Function:  = 7
JsType.Null:  = 1
JsType.Number:  = 3
JsType.Object:  = 6
JsType.String:  = 4
JsType.Symbol:  = 5
JsType.Undefined:  = 0
JsType: enum : int
JsValue.AsBoolean(): public bool
JsValue.AsBytes(): public ArraySegment<byte>
JsValue.AsNumber(): public double
JsValue.AsString(): public string
JsValue.Call(): public JsValue
JsValue.Call(JsValue a): public JsValue
JsValue.Call(JsValue a, JsValue b): public JsValue
JsValue.Call(JsValue a, JsValue b, JsValue c): public JsValue
JsValue.Call(params JsValue[] arguments): public JsValue
JsValue.Equals(JsValue other): public bool
JsValue.Equals(object other): public override bool
JsValue.Get(int index): public JsValue
JsValue.Get(string name): public JsValue
JsValue.GetHashCode(): public override int
JsValue.Invoke(string name): public JsValue
JsValue.Invoke(string name, JsValue a): public JsValue
JsValue.Invoke(string name, JsValue a, JsValue b): public JsValue
JsValue.Invoke(string name, JsValue a, JsValue b, JsValue c): public JsValue
JsValue.Invoke(string name, params JsValue[] arguments): public JsValue
JsValue.IsArray: public bool { get; }
JsValue.IsNullish: public bool { get; }
JsValue.Keys(): public string[]
JsValue.Null: public static JsValue { get; }
JsValue.Set(int index, JsValue value): public void
JsValue.Set(string name, JsValue value): public void
JsValue.To<T>(): public T where T : class
JsValue.To<T>(string method): public T where T : Delegate
JsValue.ToString(): public override string
JsValue.TryGetResult(out JsValue result): public bool
JsValue.Type: public JsType { get; }
JsValue.op_Implicit(bool value): public static JsValue
JsValue.op_Implicit(double number): public static JsValue
JsValue.op_Implicit(string text): public static JsValue
JsValue: struct : IEquatable<JsValue>
```
