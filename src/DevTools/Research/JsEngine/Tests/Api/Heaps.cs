#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || JSENGINE_HEAP
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using JsEngine;

// Planted leaks of each kind, and what CountHeap and WhoKeeps say of them.
static partial class Tests
{
	const string Leaky = "class Enemy {\n\tconstructor(name) { this.name = name; }\n}\nfunction spawn(name) {\n\treturn new Enemy(name);\n}\n";

	// The way to the object that `what` gives after `code`; both run in a new engine. C# holds none of it when it looks.
	static string Way(string code, string what, bool records = true)
	{
		using var engine = new Engine();

		if (records)
			engine.RecordHeap();

		engine.Run(Leaky + code, "enemy.ts");
		engine.Tick(0);
		return engine.WhoKeeps(engine.Run(what));
	}

	const string Made = " = Enemy, made at spawn (enemy.ts:5)";

	static void HeapWays()
	{
		Check.Same("globalThis.boss" + Made, Way("globalThis.boss = spawn('a');", "boss"));
		Check.Same("globalThis.boss = Enemy", Way("globalThis.boss = spawn('a');", "boss", false));
		Check.Same("game.enemies[2]" + Made, Way("const game = { enemies: [1, spawn('a'), spawn('b')] };", "game.enemies[2]"));
		Check.Same("game[\"the boss\"]" + Made, Way("const game = { 'the boss': spawn('a') };", "game['the boss']"));
		Check.Same("many.e6" + Made, Way("const many = { }; for (let k = 0; k < 9; k++) many['e' + k] = spawn(k);", "many.e6")); // beyond the four in the object itself
		Check.Same("game[Symbol(boss)]" + Made, Way("const boss = Symbol('boss'), game = { [boss]: spawn('a') };", "game[boss]"));
		// Some of the first hundred have no object, so the number among those that have one is another.
		Check.Same("game.all[77]" + Made, Way("const game = { all: [] }; for (let k = 0; k < 100; k++) game.all.push(k % 7 ? k : spawn(k));", "game.all[77]"));
		Check.Same("byId.get(77)" + Made, Way("const byId = new Map(); for (let k = 0; k < 100; k++) byId.set(k, k % 7 ? k : spawn(k));", "byId.get(77)"));
		Check.Same("globalThis.boss = Troll, made at enemy.ts:7", Way("class Troll extends Enemy { } globalThis.boss = new Troll('a'); globalThis.boss = (x => x)(boss);", "boss"));
		// Shorter would be cave.__proto__.boss, which nobody means.
		Check.Same("game.a.b.c.d.e.boss" + Made, Way("const cave = Object.create({ boss: spawn('a') }), game = { a: { b: { c: { d: { e: { boss: cave.boss } } } } } };", "cave.boss"));
		// The shortest one.
		Check.Same("near.x" + Made, Way("const far = { a: { b: { c: spawn('a') } } }; const near = { x: far.a.b.c };", "near.x"));
		Check.Same("near.x" + Made, Way("const near = { x: spawn('a') }; const far = { a: { b: { c: near.x } } };", "near.x"));
	}

	static void HeapWaysThroughFunctions()
	{
		// A variable that somebody assigns to is a cell, another one a value in the closure.
		Check.Same("listeners[0] -> function onHit (enemy.ts:9) -> enemy" + Made,
			Way("const listeners = [];\nfunction watch(enemy) {\n\tlisteners.push(function onHit() { return enemy; });\n}\nwatch(spawn('a'));", "listeners[0]()"));
		Check.Same("listeners[0] -> function onHit (enemy.ts:9) -> enemy" + Made,
			Way("const listeners = [];\nfunction watch(enemy) {\n\tlisteners.push(function onHit() { return enemy; }); enemy = spawn('b');\n}\nwatch(spawn('a'));", "listeners[0]()"));
		Check.Same("listeners[0] -> function onHit (enemy.ts:9) -> a variable = Enemy",
			Way("const listeners = [];\nfunction watch(enemy) {\n\tlisteners.push(function onHit() { return enemy; }); enemy = spawn('b');\n}\nwatch(spawn('a'));", "listeners[0]()", false));
		Check.Same("bound -> function bound f -> what it is bound to (this)" + Made, Way("function f() { return this; } const bound = f.bind(spawn('a'));", "bound()"));
		Check.Same("f -> function f (enemy.ts:7).last" + Made, Way("const f = function f() { }; f.last = spawn('a');", "f.last"));
		Check.Same("o.x (getter) -> function get x (enemy.ts:7) -> enemy" + Made, Way("const o = (enemy => ({ get x() { return enemy; } }))(spawn('a'));", "o.x"));
		Check.Same("Cave -> class Cave (enemy.ts:7).boss" + Made, Way("class Cave { static boss = spawn('a'); }", "Cave.boss"));
		Check.Same("cave.#boss" + Made, Way("class Cave { #boss = spawn('a'); get() { return this.#boss; } } const cave = new Cave();", "cave.get()"));
		Check.Same("cave.__proto__.boss" + Made, Way("const cave = Object.create({ boss: spawn('a') });", "cave.boss"));
	}

	// Without a recorder a long function of a long text is compiled at its first call.
	static void HeapWaysInALongText()
	{
		string wide = "\n\t// " + new string('-', 100) + "\n\t", far = " //" + new string('-', 20000);
		Check.Same("globalThis.boss = Enemy, made at spawnFar (enemy.ts:9)", Way("function spawnFar(name) {" + wide + "return new Enemy(name);\n}\nglobalThis.boss = spawnFar('a');" + far, "boss"));

		foreach (bool records in new[] { true, false })
			Check.Same("listeners[0] -> function onHit (enemy.ts:9) -> " + (records ? "enemy" + Made : "a variable = Enemy"),
				Way("const listeners = [];\nfunction watch(enemy) {\n\tlisteners.push(function onHit() {" + wide + "return enemy; });\n}\nwatch(spawn('a'));" + far, "listeners[0]()", records));
	}

	// What an earlier start has kept has no notes of the places, and neither has a file. The text has them.
	static void HeapWaysAndCompiledCode()
	{
		var kept = new Kept();
		string code = s_Filler + Leaky + "globalThis.boss = spawn('a');", made = " = Enemy, made at spawn (enemy.ts:6)";

		foreach (string starts in new[] { "0+1", "1+0", "records 0+0", "1+0" })
		{
			JsCache cache = kept.Cache();
			using var engine = new Engine(new EngineOptions { Cache = cache });

			if (starts.StartsWith("records"))
				engine.RecordHeap();

			engine.Run(code, "enemy.ts");
			Check.Same("globalThis.boss" + (starts.StartsWith("records") ? made : " = Enemy"), engine.WhoKeeps(engine.Run("boss")));
			cache.Write();
			Check.Same(starts.Split(' ').Last(), cache.Loaded + "+" + cache.Compiled);
		}

		foreach (JsBytecode parts in new[] { JsBytecode.Source, JsBytecode.Places })
		{
			using var engine = new Engine();
			byte[] bytes = Saved(code, "enemy.ts", parts);
			engine.RecordHeap();
			engine.Load(bytes).Run();
			Check.Same("globalThis.boss" + (parts == JsBytecode.Source ? made : " = Enemy"), engine.WhoKeeps(engine.Run("boss")));
			Check.Throws<InvalidOperationException>(() => Saved(engine.Compile("1", "one.js"), parts));
		}

		foreach (JsBytecode parts in new[] { JsBytecode.Places, JsBytecode.Code })
		{
			using var engine = new Engine();
			engine.Load(Saved("class Enemy { }\nfunction last() { }\nlast.boss = new Enemy();", "enemy.ts", parts)).Run();
			Check.Same("globalThis.last -> function last (enemy.ts" + (parts == JsBytecode.Places ? ":2" : "") + ").boss = Enemy", engine.WhoKeeps(engine.Run("last.boss")));
		}
	}

	static void HeapWaysThroughCollections()
	{
		Check.Same("byName.get(\"a\")" + Made, Way("const byName = new Map([['a', spawn('a')]]);", "byName.get('a')"));
		Check.Same("byName.get(7)" + Made, Way("const byName = new Map([[1, 1], [7, spawn('a')]]);", "byName.get(7)"));
		Check.Same("scores.keys()" + Made, Way("const scores = new Map([[spawn('a'), 1]]);", "[...scores.keys()][0]"));
		Check.Same("alive.values()" + Made, Way("const alive = new Set([spawn('a')]);", "[...alive][0]"));
		Check.Same("target.link -> its value in a WeakMap" + Made, Way("const target = { link: { } }, extra = new WeakMap([[target.link, spawn('a')]]);", "extra.get(target.link)"));
		Check.Same("ready -> its result" + Made, Way("const ready = Promise.resolve(spawn('a')); let got; ready.then(v => got = v);", "(() => { const v = got; got = null; return v; })()"));
	}

	static void HeapWaysOfWaiting()
	{
		Check.Same("a timer -> function (anonymous) (enemy.ts:7) -> enemy" + Made, Way("let last; (enemy => { setInterval(() => enemy.name, 1); last = new WeakRef(enemy); })(spawn('a'));", "last.deref()"));
		Check.Same("an argument of a timer" + Made, Way("let last; (enemy => { setInterval(e => 1, 1, enemy); last = new WeakRef(enemy); })(spawn('a'));", "last.deref()"));
		Check.Same("never -> what waits for it -> a variable of the waiting function fight (enemy.ts:7)" + Made,
			Way("async function fight(enemy) { await never; return enemy; } const never = new Promise(() => { }); let last = spawn('a'); fight(last); last = new WeakRef(last);", "last.deref()"));
		Check.Same("turns -> a variable of the waiting function rounds (enemy.ts:7)" + Made,
			Way("function* rounds(enemy) { yield 1; yield enemy; } const turns = rounds(spawn('a')); turns.next(); let last;", "last = new WeakRef(turns.next().value); last.deref()"));
	}

	static void HeapWaysOfModules()
	{
		using var engine = new Engine(new EngineOptions { ModuleLoader = (name, from) => new JsSource(name, "const enemies = [{ name: 'a' }]; export const first = () => enemies[0];") });
		engine.RecordHeap();
		JsValue module = engine.Import("cave.js");
		Check.Same("cave.js: first -> function first (cave.js:1) -> enemies[0] = Object, made at cave.js:1", engine.WhoKeeps(module.Get("first").Call()));
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	static JsValue SpawnKept(Engine engine) { return engine.Run("spawn('kept')"); }

	// What only a JsValue holds.
	static void HeapOfHost()
	{
		using var engine = new Engine();
		engine.RecordHeap();
		engine.Run(Leaky, "enemy.ts");
		JsValue kept = SpawnKept(engine);
		Check.Same("C#" + Made, engine.WhoKeeps(kept));
		Check.Same(1, CountOf(engine.CountHeap(), "Enemy"));
		// One that holds others, also in a ring: C# holds the first.
		JsValue list = engine.Run("(() => { const a = { all: [spawn('a')] }; a.all[0].list = a.all; return a; })()");
		Check.Same("C#.all[0]" + Made, engine.WhoKeeps(list.Get("all").Get(0)));
		Check.Same("1 x Enemy made at spawn (enemy.ts:5)", engine.WhoKeepsAll("Enemy made at spawn (enemy.ts:5)").Split('\n')[0].Replace("2 x", "1 x"));
		GC.KeepAlive(kept);
		GC.KeepAlive(list);
	}

	static int CountOf(JsHeap heap, string kind) { return heap.Lines.Where(l => l.Kind == kind).Sum(l => l.Count); }

	// The collector of IL2CPP takes a number on the stack that looks like an address for one.
	static void Gone(Engine engine)
	{
		int count = CountOf(engine.CountHeap(), "Enemy");
#if ENABLE_IL2CPP
		Check.That(count <= 2, count.ToString());
#else
		Check.Same(0, count);
#endif
	}

	static void HeapCountAndDifference()
	{
		using var engine = new Engine();
		engine.RecordHeap();
		engine.Run(Leaky + "const all = []; let texts = [];\nfunction round() { const e = spawn('x'); all.push(e); spawn('gone'); }", "enemy.ts");
		JsValue round = engine.Global.Get("round");
		round.Call();
		JsHeap before = engine.CountHeap();
		Check.Same("0 bytes", engine.CountHeap().Since(before).ToString().Split('\n')[0].TrimStart('+'));
		Check.Same(0, engine.CountHeap().Since(before).Lines.Count);

		for (int k = 0; k < 10; k++)
			round.Call();

		JsHeap since = engine.CountHeap().Since(before);
		JsHeapLine line = since.Lines.Single(l => l.Kind == "Enemy");
		Check.Same("spawn (enemy.ts:5)", line.Place);
		Check.Same(10, line.Count);
		Check.Same(10L * 104, line.Bytes);
		Check.That(since.ToString().Contains("+10  Enemy made at spawn (enemy.ts:5)"), since.ToString());
		Check.Same(-10, before.Since(engine.CountHeap()).Lines.Single(l => l.Kind == "Enemy").Count);
		Check.Same("11 x Enemy\n     11  all[*]\n         such as all[0]" + Made, engine.WhoKeepsAll("Enemy"));

		// The same array, but larger.
		before = engine.CountHeap();
		engine.Run("texts = []; for (let k = 0; k < 1000; k++) texts.push(k)");
		since = engine.CountHeap().Since(before);
		Check.That(since.Lines.Any(l => l.Kind == "Array" && l.Bytes > 16000), since.ToString());
		before = engine.CountHeap();
		engine.Run("for (let k = 0; k < 9000; k++) texts.push(k)");
		since = engine.CountHeap().Since(before);
		Check.That(since.Lines.Any(l => l.Kind == "Array" && l.Count == 0 && l.Bytes > 100000), since.ToString());

		// They go when nothing holds them.
		engine.Run("all.length = 0");
		Gone(engine);
#if !ENABLE_IL2CPP
		Check.Same("0 x Enemy", engine.WhoKeepsAll("Enemy"));
#endif
	}

	// The same bytes as the memory limit counts, wherever they belong.
	static void HeapBytes()
	{
		using var engine = new Engine();
		long empty = engine.CountHeap().Bytes;
		engine.Run("const texts = ['x'.repeat(100000) + 1], map = new Map(); for (let k = 0; k < 1000; k++) map.set(k, k); 0");
		JsHeap heap = engine.CountHeap();
		Check.That(heap.Bytes - empty > 230000 && heap.Bytes - empty < 300000, (heap.Bytes - empty).ToString());
		Check.That(heap.Lines.Single(l => l.Kind == "Map").Bytes > 32000, "the entries of a map belong to it");
		Check.Same(heap.Bytes, heap.Lines.Sum(l => l.Bytes));
	}

	static void HeapWeak()
	{
		using var engine = new Engine();
		engine.RecordHeap();
		engine.Run(Leaky + "const weak = [], keys = new WeakMap(), set = new WeakSet(), registry = new FinalizationRegistry(() => { });"
			+ "(() => { for (let k = 0; k < 5; k++) { const e = spawn(k); weak.push(new WeakRef(e)); keys.set(e, spawn('value')); set.add(e); registry.register(e, 1); } })(); weak.map(w => w.deref().name).join()", "enemy.ts");
		// Although nobody has called Tick since: deref() keeps them until then.
		Gone(engine);

		engine.Run("(() => registry.register({ }, spawn('held')))()");
		Check.That(engine.WhoKeepsAll("Enemy").Contains("a FinalizationRegistry"), engine.WhoKeepsAll("Enemy"));
	}

	// The places of all instructions that make an object, and errors, jumps and calls beside them.
	static void HeapPlacesOfAll()
	{
		using var engine = new Engine();
		engine.RecordHeap();
		engine.Run("const all = {\n"
			+ "literal: { a: 1 },\n" + "array: [1],\n" + "closure: () => 1,\n" + "type: class A { },\n" + "regexp: /a/,\n" + "mapped: [3].map(x => x),\n" + "json: JSON.parse('{}'),\n"
			+ "date: new Date(0),\n" + "promise: (async () => 1)(),\n" + "generator: (function* () { })(),\n" + "copied: { ...{ b: 1 } }\n};"
			+ "const { literal, ...others } = all;\n const [first, ...rest] = [1, 2];\n function caught() { try { return [{ }, null.x]; } catch (e) { return [e]; } } const error = caught();", "all.js");
		JsHeap heap = engine.CountHeap();
		var lines = new SortedSet<int>(heap.Lines.Where(l => l.Place.Contains("all.js:")).Select(l => int.Parse(l.Place.Substring(l.Place.IndexOf("all.js:") + 7).TrimEnd(')'))));
		Check.Same("1 2 3 4 5 6 7 8 9 10 11 12 13 14 15", string.Join(" ", lines));
		Check.Same("globalThis.x = Date, made at all.js:9", engine.WhoKeeps(engine.Run("globalThis.x = all.date; delete all.date; delete others.date; x")));
		Check.Same("TypeError", engine.Run("error[0].name").AsString());
		// The instruction that fails is one that makes an object.
		Check.Same("1,2,3", engine.Run("[() => new (class { constructor() { throw 1; } })(), () => (() => { throw 2; })(), () => { try { return new (class { constructor() { throw 1; } })(); } catch { throw 3; } }]"
			+ ".map(f => { try { return new Array(f()); } catch (e) { return e; } }).join()").AsString());
	}

	// A function of C# asks while the script that called it runs.
	static void HeapInsideACall()
	{
		using var engine = new Engine();
		engine.RecordHeap();
		string way = null;
		int count = 0;
		engine.Global.Set("look", engine.NewFunction("look", a => { count = CountOf(engine.CountHeap(), "Enemy"); way = engine.WhoKeepsAll("Enemy"); return default; }));
		engine.Run(Leaky + "(function () { const here = spawn('a'); look(); return here; })(); 0", "enemy.ts");
		Check.Same(1, count);
		Check.Same("1 x Enemy\n      1  a function that runs", way);
		engine.Run("(function () { const weak = (() => new WeakRef(spawn('a')))(); (() => 0)(...Array(50).fill(0)); look(); return weak; })(); 0");
		Check.Same("1 x Enemy\n      1  a WeakRef, until the call from C# ends", way);
		Gone(engine);
	}

#if !UNITY_5_3_OR_NEWER // which has no System.Text.Json
	// Chrome's tool reads it: the numbers of the nodes and edges have to fit, or it fails without a word.
	static void HeapSnapshotFile()
	{
		using var engine = new Engine();
		engine.RecordHeap();
		engine.Run(Leaky + "const all = [spawn('\"\\\\\\n\u00fc')], byName = new Map([['a', all[0]]]);", "enemy.ts");
		JsValue kept = SpawnKept(engine);
		var text = new System.IO.StringWriter();
		engine.WriteHeapSnapshot(text);
		using System.Text.Json.JsonDocument file = System.Text.Json.JsonDocument.Parse(text.ToString());
		System.Text.Json.JsonElement meta = file.RootElement.GetProperty("snapshot");
		int[] numbers(string name) => file.RootElement.GetProperty(name).EnumerateArray().Select(n => n.GetInt32()).ToArray();
		int[] nodes = numbers("nodes"), edges = numbers("edges");
		string[] strings = file.RootElement.GetProperty("strings").EnumerateArray().Select(s => s.GetString()).ToArray();
		Check.Same(meta.GetProperty("node_count").GetInt32() * 5, nodes.Length);
		Check.Same(meta.GetProperty("edge_count").GetInt32() * 3, edges.Length);
		Check.That(strings.Contains("\"\\\n\u00fc"), "texts");
		Check.Same(engine.CountHeap().Bytes, Enumerable.Range(0, nodes.Length / 5).Sum(k => (long)nodes[5 * k + 3]));

		// Each object has its bytes, also those that came when a table of the walk grew.
		for (int k = 0; k < nodes.Length; k += 5)
			Check.That(nodes[k] != 2 && nodes[k] != 4 && nodes[k] != 7 || nodes[k + 3] > 0, strings[nodes[k + 1]] + " has no bytes");

		// Who holds the two enemies: name -> the number of the edge or its text.
		var holders = new List<string>();
		int edge = 0;

		for (int k = 0; k < nodes.Length; k += 5)
			for (int n = 0; n < nodes[k + 4]; n++, edge += 3)
			{
				Check.That(edges[edge + 2] % 5 == 0 && edges[edge + 2] < nodes.Length, "an edge leads to a node");

				if (nodes[edges[edge + 2]] == 2 && strings[nodes[edges[edge + 2] + 1]] == "Enemy")
					holders.Add(strings[nodes[k + 1]] + ":" + (edges[edge] == 1 ? "#" + edges[edge + 1] : strings[edges[edge + 1]]));
			}

		Check.Same(edges.Length, edge);
		Check.Same("(part):get(\"a\") Array:#0 C#:C#", string.Join(" ", holders.OrderBy(h => h, StringComparer.Ordinal)));
		GC.KeepAlive(kept);
	}
#endif

	static void HeapWrongUse()
	{
		var engine = new Engine();
		Check.Throws<ArgumentException>(() => engine.WhoKeeps((JsValue)5));
		Check.Throws<ArgumentNullException>(() => engine.WhoKeepsAll(null));
		Check.Throws<ArgumentNullException>(() => engine.CountHeap().Since(null));
		Check.Throws<ArgumentNullException>(() => engine.WhoKeeps((object)null));
		Check.Throws<ArgumentNullException>(() => engine.WriteHeapSnapshot(null));
		Check.Same(null, engine.WhoKeeps(new object()));
		engine.Dispose();
		Check.Throws<ObjectDisposedException>(() => engine.CountHeap());
		Check.Throws<ObjectDisposedException>(() => engine.RecordHeap());
	}
}
#endif
