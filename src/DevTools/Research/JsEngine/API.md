# The public face of the JavaScript engine

What a game sees of the engine, whole. Everything else in `JsEngine.dll` is internal. What is public can never be taken back, so this is small on purpose.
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
not expect it. A game that is paused gives 0 seconds. Each callback has `TimeLimitMs` for itself, but none
starts once a `Tick` has run that long: it waits for the next one. So a `Tick` takes at most twice the limit, however many timers a script sets.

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

One type for all: a mistake in the syntax, an error of a script, and a limit (`IsLimit`), which no `try` of a script can catch. After each of them the engine goes on working. A module that a limit has cut runs again at the next `Import`, but not one that had come to an `await` at its top: that waits for ever. An error of its own stays. What a script holds in its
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

### New code while the game runs

With `EngineOptions.HotReload`, `engine.Reload(name)` asks the loader for a module again, between two frames, while its objects live. False: the text is as before. It is for the editor and development builds, and not in a finished game of Unity: each function
that a script makes is on a list then, so to make one takes 0.5 µs in place of 0.1. Calls cost the same.

- **Functions and methods** get the new code wherever they are held, also by an event or a delegate of C#. A closure keeps its variables. A class is the same object as before: its instances have the
  methods that were added, lose those that were removed, and keep their fields and `#private` ones. A field that is new comes with the next `new`.
- **What did not change at the top of a module does not run again**, so `const enemies = new Map()` keeps its enemies and a handler is not added twice. What changed runs: `const SPEED = 5` made 7 is 7
  for everybody, also in the modules that import it, and `const FAST = SPEED * 2` follows, but `new Player(SPEED)` does not make another player. `const TABLE = LEVELS.map(l => l * 2)`
  follows when its function changes, since nobody holds that one: its work is done. A changed static field runs, the others stay.
- **A text that is wrong** is an exception and changes nothing. If code at the top throws, the functions are new already, and what had to run runs again at the next `Reload`.
- **It stays as it was:** a generator or an async function that waits, until it ends; a closure whose new code wants a variable that the old one never saw, or
  wants to change one that it only read before; what a function has made already, an object `{ .. }` or a class, but for the code of the functions in it; the objects of a class that got another parent or
  other computed names, or that changed and has decorators, since that is another class. Scripts of `Run` have no `Reload`: run them again.

## Scripts that run often, and parts of the library

```csharp
using var engine = new Engine(new EngineOptions { Libraries = { JsLibrary.TypedArrays } });

CompiledScript script = engine.Compile("var runs = (globalThis.runs || 0) + 1; new Uint8Array(runs).length", "count.js");
script.Run();
double runs = script.Run().AsNumber();
```

`Compile` finds mistakes in the syntax without running anything. A `JsLibrary` that no code names is stripped from the finished game. Larger
parts are [modules](Modules/README.md), assemblies of their own: `Libraries = { JsTemporal.Library }`. One of them reads [source maps](Modules/SourceMaps/README.md): errors, profiles and the debugger name the files that a bundler made
the script from.

## Scripts as bytecode

A script can be compiled before the game runs: the phone reads the result without a parser and a compiler, and only the functions that are called.

```csharp
// In the build, or on your server
using (var build = new Engine())
using (var file = File.Create(path))
	build.CompileModule(code, "enemy.ts").Save(file);

// In the game: the text only if the file is from another version of the engine
byte[] bytes = File.ReadAllBytes(path);
using var engine = new Engine(new EngineOptions
{
	ModuleLoader = (specifier, importer) => Engine.CanLoad(bytes) ? new JsSource(specifier, bytes) : new JsSource(specifier, code),
});
JsValue enemy = engine.Import("enemy.ts");
```

`Compile(..).Save(stream)` and `engine.Load(bytes)` are the same for a script. [Bytecode.md](Bytecode.md) has the format, what it costs, and what is checked.

- **What to keep:** `JsBytecode.Places`, the default, has the line and column of errors. `Source` keeps the text too, for messages that name everything, a debugger, `Reload` and `eval`. `Code` has neither.
- **A file belongs to one version of the engine.** `CanLoad` says whether it fits. Ship the text beside it, or compile for each version that players have. `JsScripts` in Unity takes both and chooses.
- **It is as little to be trusted as a text.** A damaged or hostile file gives a `JsException` and never more, but what it runs is what somebody wrote. Sign what comes from a server.
- Keep the array as it is while the engine lives: functions are read from it when they are first called.

### Compile a text only once

A game that ships texts, or gets them from a server, need not compile them at each start. A cache keeps what the first start has compiled:

```csharp
// Once in the game
JsCache cache = JsCache.InFolder(folder, build);

// For each engine
using var engine = new Engine(new EngineOptions { Cache = cache });
engine.Run(code, "enemy.js"); // compiled at the first start, read at each later one
engine.Tick();                // once per frame, as always: it writes on another thread
```

- **Nothing else changes.** Scripts and modules do the same as from their texts, errors and `f.toString()` too. A file that is missing, damaged or of another text is no error: the text is compiled and the file written anew. `Loaded` and `Compiled` say how often which.
- **`build`** has to be another text for each build of the game, since a new engine may compile the same text to something else.
- **The first start waits for nothing:** `Tick` begins to write when the scripts have run, on a thread of low priority that compiles each of them once more. In a browser, where there are no threads, it is one script for each `Tick`.
- **Not kept** are texts of less than 1,000 characters, which take less time than a file, and scripts that call `eval` by its name.
- **The folder** belongs to the cache alone. At 32 MB, or what you say, the files go that nobody has used for the longest time. Another place than a folder: `new JsCache(build, read, write)`.
- **Who can write into the folder can change what the scripts do.** `WithKey` puts a hash with a key on each file. [Bytecode.md](Bytecode.md#a-text-that-is-compiled-once) says what that helps against.

## Which function takes the time?

```csharp
JsProfile profile = engine.StartProfiling();

for (int frame = 0; frame < 300; frame++)
	update.Call(0.016);

profile.Stop();
Debug.Log(profile.ToString(10));                                         // the ten most expensive functions, with their lines
System.IO.File.WriteAllText(path + ".cpuprofile", profile.ToCpuProfile()); // for VS Code, or Chrome's page Performance
```

It looks at the scripts about a thousand times a second and costs next to nothing; before `StartProfiling` and after `Stop` it costs nothing at all. [Profiler.md](Profiler.md) says how to read the numbers.

## Who keeps this alive?

```csharp
using var engine = new Engine();
engine.RecordHeap();                                            // before the first script, and only in development
engine.Run("class Enemy { }\nconst listeners = [];\nfunction round() { const enemy = new Enemy(); listeners.push(() => enemy); }", "enemy.js");
JsValue round = engine.Global.Get("round");
round.Call();

JsHeap before = engine.CountHeap();

for (int k = 0; k < 10; k++)
	round.Call();

Debug.Log(engine.CountHeap().Since(before));                    // +10 Enemy made at round (enemy.js:3)
Debug.Log(engine.WhoKeepsAll("Enemy"));                         // 11  listeners[*] -> function (anonymous) (enemy.js:3) -> enemy
```

`CountHeap` runs the garbage collector and counts what is left, by the class of the objects and by the place that made them. `Since` is the difference of two counts. `WhoKeeps(value)` gives the
shortest way to one object, of a script or of C#, and `WhoKeepsAll(kind)` those to all objects of a kind. A way that starts with `C#` is an event, a delegate or a `JsValue` of the game that holds something of a script.
`WriteHeapSnapshot` writes a `.heapsnapshot` for the page *Memory* of Chrome's developer tools. [Heap.md](Heap.md) says how to read them, and what they do not see. A finished Unity game does not contain any of it: these
calls belong in `#if UNITY_EDITOR || DEVELOPMENT_BUILD`.

## Threads

An engine is for one thread at a time, and it does not care which. Two engines share nothing that changes, so two threads can each have their own.

| From where | What a host may do |
|---|---|
| The main thread, between two scripts | Everything |
| A loading thread that has the engine for itself | Everything: make it, `Run`, `Compile`, `Import`, hand it over when it is done. Not what Unity allows only on its main thread, if a script calls that |
| A function of C# that a script calls | Everything but `Dispose` and `Reload`. A script that it calls in turn has the time and the memory of the outer one |
| Another thread while a script runs | Nothing. It is an `InvalidOperationException`, as a help and not as a lock: two threads that come at the same moment can both get in. That holds for reading a `JsValue` that is an object too |
| A thread that ends a download or a `Task` | Nothing of the engine. Keep the result, and call `JsPromise.Resolve` from the main thread, before `Tick`. A `Task` that an exported method gives needs nothing: `Tick` looks at it |
| The debugger's own thread | It takes care of itself: a script answers it where it looks at its limits |

Numbers, booleans and texts that came out of an engine belong to nobody and can go anywhere. A timer or an `await` goes on in `Tick`, or in `Import` and `Reload` for the top of a module: no script ever starts on another thread, or in the
middle of a frame.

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
| Sharing compiled scripts between engines | the code has names of its engine in it; the bytes of a saved one serve all |
| Turning `eval` and `new Function` off | `engine.Run("delete globalThis.eval; delete (() => 1).__proto__.constructor; delete globalThis.Function")` |
| How much memory is used | |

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

## The same numbers on every device

The [module](Modules/README.md) DeterministicMath, `Libraries = { JsDeterministicMath.Library }`, makes `Math.sin`, `Math.pow`, `**` and the like the same to the last digit on every phone, PC and browser. For a game that runs in lockstep or replays inputs;
[what else it needs](README.md#numbers), the table of who differs how much, and [what it costs](Modules/DeterministicMath/README.md).

## A debugger

`engine.StartDebugger(port)`, before the first script is read, lets VS Code stop the scripts, over the Debug Adapter Protocol and a socket of this machine; `Dispose` closes it. **A finished game of Unity does not contain it**, 127 KB of download, and the method is an exception there that says where the tick for it is. The editor and development builds have it. It is a method and no option
of `EngineOptions`, so a game that does not call it does not contain the code. `engine.WaitForDebugger(ms)` is for scripts that run at the start.

## In Unity

[Unity](Unity) is the package; its [README](Unity/README.md) is what a game's author reads. `Unity/stage.sh OUT ZIP` writes it, as a folder and as a zip for `Packages`. `Unity/check.sh` checks it,
with `UNITY_DATA` also with Unity's own compilers and assemblies, which are never in the repository.

- **Three assemblies:** `JsEngine`, which does not refer to Unity, `JsEngine.Unity` with the public types below, and `JsEngine.Editor` with the importer.
- **`JsFile`**, the asset for a `.js` or `.ts` file, and not `TextAsset`: it knows its path, for errors and for links in the Console, and holds the files that it imports, so a player needs no list of modules.
- **`JsGame`**, the engine that all components share, and not one engine for each: a hundred enemies would be a hundred standard libraries. It has `Engine`, `Options`, `Add(exports)` and `Import(file)`.
- **A saved file in the editor** goes through `Reload`. The rule of the package is that the game then behaves as after a new start, but for the variables. What `Reload` leaves as it was, such as a field that only
  the next `new` gets, would be an edit without an effect, so there all scripts start again and the Console says why. `start()` is such a case only when its own text has changed. A game in the store always
  starts new scripts from the beginning (`JsGame.Start`).
- **`JsBehaviour`**, the component: one object of the file's default class for each, `export default class Player extends JsBehaviour`. The object is the component for the script, by `Attach`. There is no second form, such as a constructor that gets the component: two forms would only be a question for whoever begins, and this one is `MonoBehaviour` in JavaScript. One loop calls them all.
- **`UnityTypes.AddTo(engine)`** gives an engine of your own what `JsGame` has: `Vector3`, `Transform`, `Input` and what else games call often, and `getComponent`. `JsPhysics` and `JsPhysics2D` add collisions; they are assemblies of their own, so that a game without the line does not keep
  Unity's physics.
- **`JsScripts` and `JsGame.Start(scripts, done)`**: files with a version, a hash and a signature, in place of those of the build. When one fails at its start that did not fail before, those of the build start again.
- **No `link.xml`:** generated code names every member that scripts can use, and the engine uses no reflection. What no code names may be stripped.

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
CompiledScript.Save(Stream stream, JsBytecode parts = 1): public void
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
Engine.CanLoad(byte[] bytes): public static bool
Engine.Compile(string code, string fileName = "script.js"): public CompiledScript
Engine.CompileModule(string code, string name): public CompiledScript
Engine.CountHeap(): public JsHeap
Engine.Dispose(): public void
Engine.Export(object o): public JsValue
Engine.Global: public JsValue { get; }
Engine.Import(string specifier): public JsValue
Engine.Load(byte[] bytes): public CompiledScript
Engine.NewArray(): public JsValue
Engine.NewBytes(ArraySegment<byte> bytes): public JsValue
Engine.NewFunction(string name, JsCallback callback): public JsValue
Engine.NewObject(): public JsValue
Engine.NewPromise(): public JsPromise
Engine.RecordHeap(): public void
Engine.Reload(string name): public bool
Engine.Run(string code, string fileName = "script.js"): public JsValue
Engine.StartDebugger(int port = 0): public int
Engine.StartProfiling(): public JsProfile
Engine.Tick(double deltaSeconds = 0): public void
Engine.Version: public static Version { get; }
Engine.WaitForDebugger(int milliseconds): public bool
Engine.WhoKeeps(JsValue value): public string
Engine.WhoKeeps(object exported): public string
Engine.WhoKeepsAll(string kind, int count = 10): public string
Engine.WriteHeapSnapshot(TextWriter to): public void
Engine: sealed class : IDisposable
EngineOptions..ctor(): public constructor
EngineOptions.Cache: public JsCache { get; set; }
EngineOptions.Console: public Action<ConsoleLevel, string> { get; set; }
EngineOptions.HotReload: public bool { get; set; }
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
JsBytecode.Code:  = 0
JsBytecode.Places:  = 1
JsBytecode.Source:  = 2
JsBytecode: enum : int
JsCache..ctor(string build, Func<string, byte[]> read, Action<string, byte[]> write): public constructor
JsCache.Compiled: public int { get; }
JsCache.InFolder(string folder, string build, long mostBytes = 33554432): public static JsCache
JsCache.LastError: public Exception { get; }
JsCache.Loaded: public int { get; }
JsCache.WithKey(byte[] key): public JsCache
JsCache.Write(): public void
JsCache: sealed class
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
JsHeap.Bytes: public long { get; }
JsHeap.Lines: public IReadOnlyList<JsHeapLine> { get; }
JsHeap.Since(JsHeap before): public JsHeap
JsHeap.ToString(): public override string
JsHeap.ToString(int count): public string
JsHeap: sealed class
JsHeapLine.Bytes: public long { get; }
JsHeapLine.Count: public int { get; }
JsHeapLine.Kind: public string { get; }
JsHeapLine.Place: public string { get; }
JsHeapLine.ToString(): public override string
JsHeapLine: sealed class
JsHiddenAttribute..ctor(): public constructor
JsHiddenAttribute: sealed class : Attribute
JsLibrary.BigIntegers: public static JsLibrary { get; }
JsLibrary.TypedArrays: public static JsLibrary { get; }
JsLibrary: sealed class
JsNameAttribute..ctor(string name): public constructor
JsNameAttribute.Name: public string { get; }
JsNameAttribute: sealed class : Attribute
JsProfile.Milliseconds: public double { get; }
JsProfile.Stop(): public void
JsProfile.ToCpuProfile(string folder = null): public string
JsProfile.ToString(): public override string
JsProfile.ToString(int count): public string
JsProfile: sealed class
JsPromise.Reject(string message): public void
JsPromise.Resolve(JsValue result = default): public void
JsPromise.Value: public JsValue { get; }
JsPromise: sealed class
JsScripts..ctor(string version, IEnumerable<JsSource> files): public constructor
JsScripts..ctor(string version, IEnumerable<KeyValuePair<string, string>> files): public constructor
JsScripts.Bytecode: public IReadOnlyDictionary<string, JsSource> { get; }
JsScripts.Files: public IReadOnlyDictionary<string, string> { get; }
JsScripts.Read(byte[] data, Func<byte[], byte[], bool> isSigned = null): public static JsScripts
JsScripts.ToBytes(Func<byte[], byte[]> sign = null): public byte[]
JsScripts.Version: public string { get; }
JsScripts: sealed class
JsSource..ctor(string name, byte[] bytecode): public constructor
JsSource..ctor(string name, string code): public constructor
JsSource.Bytecode: public byte[] { get; }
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
