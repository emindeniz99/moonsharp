using System;
using System.Collections.Generic;
using System.IO;
using JsEngine;

// The code of ../../API.md. Each ```csharp block there has to stand in this file, but for its indentation; the program compares them and runs these.
static class Samples
{
	static readonly List<string> s_Log = new List<string>();

	static class Debug
	{
		public static void Log(object text) { s_Log.Add("log " + text); }
		public static void LogError(object text) { s_Log.Add("error " + text); }
	}

	public static void Start()
	{
		using var engine = new Engine(new EngineOptions
		{
			TimeLimitMs = 100,
			MemoryLimit = 32 * 1024 * 1024,
			Console = (level, text) => Debug.Log(text),
			UnhandledError = e => Debug.LogError(e.Message),
		});

		engine.Run("function add(a, b) { return a + b; }", "math.js");
		double five = engine.Global.Get("add").Call(2, 3).AsNumber();

		Check.Same(5.0, five);
	}

	sealed class Game
	{
		Engine m_Engine;
		JsValue m_Update;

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

		public double Seconds { get { return m_Engine.Global.Get("seconds").AsNumber(); } }
	}

	public static void Frames()
	{
		var game = new Game();
		game.Awake("var seconds: number = 0; function update(dt: number): void { seconds += dt; }");

		for (int k = 0; k < 4; k++)
			game.Update(0.25f);

		Check.Same(1.0, game.Seconds);
		game.OnDestroy();
	}

	public static void Values()
	{
		using var engine = new Engine();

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

		Check.Same(70.0, hp);
		Check.Same(2.0, count);
		Check.Same("shield", second);
		Check.Same("log name: Ada|log hp: 70|log items: [ 'sword', 'shield' ]", string.Join("|", s_Log));
		Check.Same("{\"name\":\"Ada\",\"hp\":70,\"items\":[\"sword\",\"shield\"]}", json);
	}

	public static void Functions()
	{
		using var engine = new Engine();
		var sounds = new List<string>();

		engine.Global.Set("playSound", engine.NewFunction("playSound", arguments =>
		{
			sounds.Add(arguments[0].AsString());
			return default;
		}));
		engine.Run("playSound('hit')");

		Check.Same("hit", string.Join(",", sounds));
	}

	public static void Errors()
	{
		using var engine = new Engine();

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

		Check.Same("error ReferenceError: missing is not defined (enemy.js:2:10)", s_Log[0]);
		Check.Same("log enemy.js 2", s_Log[1]);
		Check.That(s_Log[2].Contains("at f (enemy.js:2:10)") && s_Log[2].Contains("at enemy.js:4:1"), s_Log[2]);
	}

	public static void Promises()
	{
		using var engine = new Engine();
		JsPromise download = null;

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

		Check.Same("log level one", s_Log[0]);
	}

	public static void Modules()
	{
		var files = new Dictionary<string, string>
		{
			["./main.ts"] = "import { hit } from './enemy.js'; export function start(): number { return hit(10); }",
			["./enemy.js"] = "export function hit(n) { return n * 2; }",
		};
		using var engine = new Engine(new EngineOptions
		{
			ModuleLoader = (specifier, importer) => files.TryGetValue(specifier, out string code) ? new JsSource(specifier, code) : null,
		});

		JsValue main = engine.Import("./main.ts");
		double damage = main.Invoke("start").AsNumber();

		Check.Same(20.0, damage);
	}

	public static void Compiled()
	{
		using var engine = new Engine(new EngineOptions { Libraries = { JsLibrary.TypedArrays } });

		CompiledScript script = engine.Compile("var runs = (globalThis.runs || 0) + 1; new Uint8Array(runs).length", "count.js");
		script.Run();
		double runs = script.Run().AsNumber();

		Check.Same(2.0, runs);
	}

	public static void AsBytecode()
	{
		string path = Path.GetTempFileName(), code = "export const hp: number = 5;";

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

		File.Delete(path);
		Check.Same(5.0, enemy.Get("hp").AsNumber());
	}

	public static void Cached()
	{
		string folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()), build = "1.0.1-257", code = "'" + new string('a', 2000) + "'.length";

		// Once in the game
		JsCache cache = JsCache.InFolder(folder, build);

		// For each engine
		using var engine = new Engine(new EngineOptions { Cache = cache });
		engine.Run(code, "enemy.js"); // compiled at the first start, read at each later one
		engine.Tick();                // once per frame, as always: it writes on another thread

		cache.Write();
		Check.Same("0 1", cache.Loaded + " " + cache.Compiled);

		for (int k = 0; k < 500 && !(Directory.Exists(folder) && Directory.GetFiles(folder, "*.jsbc").Length > 0); k++)
			System.Threading.Thread.Sleep(10);

		JsCache next = JsCache.InFolder(folder, build);
		using var later = new Engine(new EngineOptions { Cache = next });
		Check.Same(2000.0, later.Run(code, "enemy.js").AsNumber());
		Check.Same("1 0", next.Loaded + " " + next.Compiled);
		Directory.Delete(folder, true);
	}

	public static void Classes()
	{
		using var engine = new Engine();
		JsExports.AddTo(engine); // everything with [JsExport] in this assembly
		var boss = new Boss();
		engine.Global.Set("boss", engine.Export(boss));

		engine.Run("boss.name = 'Troll'; boss.onHurt(n => { boss.name += n; }); const damage = (target, power) => target.hit(2 * power);");
		Damage damage = engine.Run("damage").To<Damage>(); // once
		int left = damage(boss, 5);
		Boss same = engine.Run("boss").To<Boss>();

		Check.Same(90, left);
		Check.Same("Troll10", boss.Name);
		Check.That(ReferenceEquals(boss, same), "another object");
	}

	public static void Profile()
	{
		using var engine = new Engine();
		engine.Run("function busy() { let s = 0; for (let i = 0; i < 20000; i++) s += i; return s; } function update(seconds) { return busy(); }", "game.js");
		JsValue update = engine.Global.Get("update");
		string path = System.IO.Path.GetTempFileName();

		JsProfile profile = engine.StartProfiling();

		for (int frame = 0; frame < 300; frame++)
			update.Call(0.016);

		profile.Stop();
		Debug.Log(profile.ToString(10));                                         // the ten most expensive functions, with their lines
		System.IO.File.WriteAllText(path + ".cpuprofile", profile.ToCpuProfile()); // for VS Code, or Chrome's page Performance

		Check.That(s_Log[0].Contains("busy (game.js:1)"), s_Log[0]);
		Check.That(System.IO.File.ReadAllText(path + ".cpuprofile").StartsWith("{\"nodes\":["), "the file");
		System.IO.File.Delete(path);
		System.IO.File.Delete(path + ".cpuprofile");

		// One at a time; the next one begins from nothing, and Dispose ends it.
		profile = engine.StartProfiling();
		Check.Throws<InvalidOperationException>(() => engine.StartProfiling());
		profile.Stop();
		profile = engine.StartProfiling();
		Check.That(profile.Milliseconds < 1, "it is new");
		engine.Dispose();
		profile.Stop();
	}

#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || JSENGINE_HEAP
	public static void Heap()
	{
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

		Check.That(s_Log[0].Contains("+10  Enemy made at round (enemy.js:3)"), s_Log[0]);
		Check.That(s_Log[1].Contains("11 x Enemy\n     11  listeners[*] -> function (anonymous) (enemy.js:3) -> enemy\n"), s_Log[1]);
	}
#endif

	public static void RunAll()
	{
		foreach (Action sample in new Action[] { Start, Frames, Values, Functions, Errors, Promises, Modules, Compiled, AsBytecode, Cached, Classes,
#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || JSENGINE_DEBUGGER
			Profile
#endif
			})
		{
			s_Log.Clear();
			Check.Run("sample " + sample.Method.Name, sample);
		}
#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || JSENGINE_HEAP
		s_Log.Clear();
		Check.Run("sample Heap", Heap);
#endif
	}
}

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
