#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Linq;
using JsEngine;

// A module gets another text while its objects live: Engine.Reload.
static partial class Tests
{
	sealed class Reloader : IDisposable
	{
		public readonly Dictionary<string, string> Files = new Dictionary<string, string>();
		public readonly List<string> Said = new List<string>();
		public readonly Engine Engine;

		public Reloader(params string[] files)
		{
			for (int k = 0; k < files.Length; k += 2)
				Files[files[k]] = files[k + 1];

			Engine = new Engine(new EngineOptions
			{
				HotReload = true, UnhandledError = e => Said.Add("unhandled " + e.ErrorText),
				ModuleLoader = (name, from) => Files.TryGetValue(name, out string code) ? new JsSource(name, code) : null,
			});
			Engine.Global.Set("say", Engine.NewFunction("say", a => { Said.Add(a[0].ToString()); return default; }));
			Main = Engine.Import(files[0]);
		}

		public JsValue Main { get; }

		// Replaces a piece of a file and loads it again.
		public bool Change(string file, string from, string to)
		{
			Check.That(Files[file].Contains(from), "no such text: " + from);
			Files[file] = Files[file].Replace(from, to);
			return Engine.Reload(file);
		}

		public string Take() { string s = string.Join(" ", Said); Said.Clear(); return s; }
		public void Dispose() { Engine.Dispose(); }
	}

	static void ReloadOfDecorated()
	{
		using var r = new Reloader("game", @"
			const twice = (f, c) => function (...a) { return 2 * f.apply(this, a); };
			const plus = (_, c) => x => x + 1;
			export class Unit { @twice hit() { return 5; } @plus life = 10; }
			export class Plain { hit() { return 1; } }
			export const old = new Unit(), plain = new Plain();
			export const now = () => say([old.hit(), old.life, new Unit().hit(), new Unit().life, plain.hit()].join());");
		void Now(string expected) { r.Main.Invoke("now"); Check.Same(expected, r.Take()); }
		Now("10,11,10,11,1");
		Check.That(r.Change("game", "return 1;", "return 3;"), "changed"); // the class beside it: this one stays as it is
		Now("10,11,10,11,3");
		Check.That(r.Change("game", "return 5;", "return 7;"), "changed"); // another class: the old object keeps the old one
		Now("10,11,14,11,3");
		Check.That(r.Change("game", "@plus life = 10", "life = 10"), "changed");
		Now("10,11,14,10,3");
	}

	static void ReloadKeepsWhatLives()
	{
		using var r = new Reloader("game", @"
			import { damage } from 'rules';
			export const SPEED = 5;
			export const FAST = SPEED * 2;
			export let score = 0;
			const enemies = new Map();
			say('runs');
			export class Enemy {
				static count = 0; static LIMIT = 3; #hp = 10;
				constructor(name) { this.name = name; Enemy.count++; this.shout = () => this.name + '!'; }
				hit() { this.#hp -= damage(1); return this.#hp; }
				get text() { return this.name; }
				old() { return 'old'; }
			}
			export function spawn(name) { const e = new Enemy(name); enemies.set(name, e); score++; return e; }
			export const all = () => [...enemies.keys()].join();
			export const timer = (step) => { let n = 0; return () => { n += step; return n; }; };
			export function* walk() { yield 'a'; yield 'b'; }
			export async function wait(p) { const v = await p; say('old ' + v); }
			export default SPEED;
		", "rules", "export function damage(n) { return n; } export const NAME = 'rules';");
		JsValue game = r.Main;
		Check.Same("runs", r.Take());
		JsValue enemy = game.Get("spawn").Call("orc"), type = game.Get("Enemy"), shout = enemy.Get("shout"), spawn = game.Get("spawn");
		JsValue tick = game.Get("timer").Call(1), walk = game.Get("walk").Call();
		Check.Same("9", enemy.Invoke("hit").ToString());
		Check.Same("1", tick.Call().ToString());
		Check.Same("a", walk.Invoke("next").Get("value").ToString());
		var later = r.Engine.NewPromise();
		game.Get("wait").Call(later.Value);
		Check.Same(false, r.Engine.Reload("game"));
		Check.Same(false, r.Engine.Reload("nothing"));

		// Methods, private names, functions that C# holds, closures with their variables
		Check.Same(true, r.Change("game", "this.#hp -= damage(1); return this.#hp;", "this.#hp -= damage(2); return 'hp ' + this.#hp + this.more();"));
		Check.That(Check.Throws<JsException>(() => enemy.Invoke("hit")).Message.Contains("more is not a function"), "no more yet");
		r.Change("game", "old() { return 'old'; }", "more() { return ' and ' + SPEED; } static make() { return new Enemy('made'); }");
		Check.Same("hp 5 and 5", enemy.Invoke("hit").ToString());
		Check.Same("Undefined", enemy.Get("old").Type.ToString());
		Check.Same("hp 8 and 5", type.Invoke("make").Invoke("hit").ToString());
		Check.That(game.Get("Enemy").Equals(type) && game.Get("spawn").Equals(spawn), "the same class and function");
		r.Change("game", "this.name + '!'", "this.name + '?' + Enemy.count");
		Check.Same("orc?2", shout.Call().ToString());
		r.Change("game", "n += step; return n;", "n += step * 10; return 'n ' + n;");
		Check.Same("n 11", tick.Call().ToString());
		r.Change("game", "get text() { return this.name; }", "get text() { return this.name + ' the enemy'; }");
		Check.Same("orc the enemy", enemy.Get("text").ToString());
		Check.Same("", r.Take());

		// State stays; what changed at the top runs, and what is computed from it
		Check.Same("orc", game.Get("all").Call().ToString());
		Check.Same("1", game.Get("score").ToString());
		r.Change("game", "const SPEED = 5", "const SPEED = 7");
		Check.Same("7 14 7 1", string.Join(" ", game.Get("SPEED"), game.Get("FAST"), game.Get("default"), game.Get("score")));
		Check.Same("orc", game.Get("all").Call().ToString());
		r.Change("game", "static LIMIT = 3", "static LIMIT = 4; static NEW = SPEED");
		Check.Same("4 7 2", string.Join(" ", type.Get("LIMIT"), type.Get("NEW"), type.Get("count")));
		r.Change("game", "say('runs');", "say('runs again'); let added = 'new'; export function extra() { return added; }");
		Check.Same("runs again", r.Take());
		Check.Same("new", r.Engine.Import("game").Get("extra").Call().ToString());

		// Another module that this one uses
		r.Change("rules", "return n;", "return n * 0;");
		Check.Same("hp 5 and 7", enemy.Invoke("hit").ToString());

		// What waits ends as it began
		r.Change("game", "yield 'b'", "yield 'c'");
		r.Change("game", "say('old ' + v)", "say('new ' + v)");
		Check.Same("b", walk.Invoke("next").Get("value").ToString());
		Check.Same("c", string.Join("", Enumerable.Range(0, 2).Select(k => new { k, w = k == 0 ? walk = game.Get("walk").Call() : walk }).Select(x => x.w.Invoke("next").Get("value").ToString())).Substring(1));
		later.Resolve("x"); r.Engine.Tick();
		game.Get("wait").Call("y"); r.Engine.Tick();
		Check.Same("old x new y", r.Take());
	}

	// What looks like a comment and is none: a change behind it counts.
	static void ReloadBehindPatterns()
	{
		using var r = new Reloader("m", @"
			export const a = { url: /https?:\/\//, speed: 1 };
			export const b = { quote: /['""]/, speed: 1 }; // it's
			export const c = { class: /[/*]/, speed: 1 };
			export const d = { text: `x ${1 ? `// ${'`'}` : '//'} `, speed: 1 };
			export const e = 8 / 2 / 1; /* / */ export const f = [4 / 2, /a/g, 1];
			export const g = { is: x => x / 2 // ' `
				, speed: 1 };
			say('runs');");
		r.Take();

		foreach (string name in new[] { "a", "b", "c", "d", "g" })
		{
			int at = r.Files["m"].IndexOf("const " + name), speed = r.Files["m"].IndexOf("speed: 1", at);
			r.Files["m"] = r.Files["m"].Substring(0, speed) + "speed: 2" + r.Files["m"].Substring(speed + 8);
			Check.Same(true, r.Engine.Reload("m"));
			Check.Same(name + "2", name + r.Main.Get(name).Get("speed"));
		}

		JsValue f = r.Main.Get("f");
		r.Change("m", "/* / */", "/* ' // ` */");
		Check.That(f.Equals(r.Main.Get("f")), "only a comment");
		r.Change("m", "/a/g, 1]", "/a/g, 3]");
		Check.Same("3", r.Main.Get("f").Get(2).ToString());
		Check.Same("", r.Take());
	}

	static void ReloadThatFails()
	{
		// A loader that throws leaves nothing half loaded behind.
		int asked = 0;
		string code = "export const a = 1;";
		using var gone = new Engine(new EngineOptions { HotReload = true, ModuleLoader = (name, from) => name == "a" ? new JsSource(name, code) : name == "b" ? new JsSource(name, "import 'c'; export const b = 2;") : asked++ == 0 ? throw new InvalidOperationException("no disk") : new JsSource(name, "") });
		gone.Import("a");
		code = "import { b } from 'b'; export const a = b;";
		Check.That(Check.Throws<InvalidOperationException>(() => gone.Reload("a")).Message == "no disk", "the host's own exception");
		Check.Same("2", gone.Import("b").Get("b").ToString());
		Check.Same(true, gone.Reload("a"));
		Check.Same("2", gone.Import("a").Get("a").ToString());

		using var r = new Reloader("m", "export let n = 1; export function f() { return 'one ' + n; } n = 2; say('a');", "x", "export const a = 1;");
		JsValue f = r.Main.Get("f");
		Check.Same("a", r.Take());

		foreach (string wrong in new[] { "'one ' + ;", "import { b } from 'x'; 'one ' + n;", "import 'missing'; 'one ' + n;" })
		{
			string good = r.Files["m"];
			r.Files["m"] = wrong.StartsWith("import") ? wrong.Substring(0, wrong.IndexOf(';') + 1) + good.Replace("one", "wrong") : good.Replace("'one ' + n;", wrong);
			Check.Throws<JsException>(() => r.Engine.Reload("m"));
			Check.Same("one 2", f.Call().ToString());
			r.Files["m"] = good;
			Check.Same(false, r.Engine.Reload("m"));
		}

		// The functions have their new code; what threw runs again the next time, although it is as before.
		r.Files["m"] = r.Files["m"].Replace("one", "two") + " say('b'); if (globalThis.bad !== false) throw new Error('at the top'); say('c');";
		Check.Same("Error: at the top", Check.Throws<JsException>(() => r.Engine.Reload("m")).ErrorText);
		Check.Same("two 2", f.Call().ToString());
		r.Engine.Global.Set("bad", false);
		Check.Same(true, r.Engine.Reload("m"));
		Check.Same("b b c", r.Take());
		Check.Same(false, r.Engine.Reload("m"));

		// A module that failed when it was imported
		r.Files["late"] = "let q = 1; export const v = q; if (true) throw new Error('first');";
		Check.Throws<JsException>(() => r.Engine.Import("late"));
		r.Files["late"] = "let q = 2; export const v = q;";
		Check.Same(true, r.Engine.Reload("late"));
		Check.Same("2", r.Engine.Import("late").Get("v").ToString());

		using var plain = new Engine();
		Check.Throws<InvalidOperationException>(() => plain.Reload("m"));
		r.Engine.Global.Set("again", r.Engine.NewFunction("again", a => r.Engine.Reload("m")));
		Check.That(Check.Throws<JsException>(() => r.Engine.Run("again()")).Message.Contains("between two frames"), "from a script");
	}

	static void ReloadOfOtherForms()
	{
		using var r = new Reloader("m.ts", @"
			import data from 'data' with { type: 'json' };
			enum Kind { A = 1, B }
			export const kind = () => Kind.B;
			export const read = () => data.x;
			export const [p, q] = [1, 2], { z } = { z: 3 };
			class Base { who(): string { return 'base'; } }
			export class Child extends Base { who(): string { return 'child of ' + super.who(); } }
			export const list = [1, 2, 3].map(x => x + 1).map(x => x * 2);
			const handlers: Array<() => string> = [];
			export const on = (f: () => string) => { handlers.push(f); };
			export const fire = () => handlers.map(f => f()).join();
			on(() => 'first'); on(() => 'second');
			await null;
			export const late = 'late';
		", "data", "{\"x\": 1}");
		r.Engine.Tick();
		JsValue m = default; Check.That(r.Main.TryGetResult(out m), "it waits no more");
		JsValue child = r.Engine.Run("(m, c) => c = new m.Child()").Call(m);
		r.Files["data"] = "{\"x\": 2}"; r.Engine.Reload("data");
		Check.Same("2", m.Get("read").Call().ToString());
		r.Change("m.ts", "return 'base'", "return 'new base'");
		Check.Same("child of new base", child.Invoke("who").ToString());
		r.Change("m.ts", "A = 1, B", "A = 5, B");
		Check.Same("6", m.Get("kind").Call().ToString());
		r.Change("m.ts", "on(() => 'second')", "on(() => 'third')");
		Check.Same("first,third", m.Get("fire").Call().ToString());
		r.Change("m.ts", "on(() => 'first')", "on(() => 'zero'); on(() => 'first')");
		Check.Same("zero,first,third", m.Get("fire").Call().ToString());
		r.Change("m.ts", "[1, 2], {", "[4, 5], {"); r.Engine.Tick();
		Check.Same("4 5 3 late", string.Join(" ", m.Get("p"), m.Get("q"), m.Get("z"), m.Get("late")));
		// Another parent: another class, and the old object stays what it is
		r.Change("m.ts", "extends Base {", "extends (class extends Base { who() { return 'between'; } }) {"); r.Engine.Tick();
		Check.Same("child of new base", child.Invoke("who").ToString());
		Check.Same("child of between", r.Engine.Run("m => new m.Child().who()").Call(m).ToString());
		Check.Same("", r.Take());
	}
}
#endif
