// Packages from the side of the host, and what a script can do to them.
using System;
using System.Collections.Generic;
using System.IO;
using JsEngine;

static class Host
{
	static int s_Good, s_Bad;

	static void Check(string name, object expected, Func<object> test)
	{
		object got;

		try { got = test(); }
		catch (Exception e) { got = e; }

		if (Equals(expected, got)) { s_Good++; return; }

		s_Bad++;
		Console.WriteLine("FAILED " + name + ": expected " + expected + ", got " + got);
	}

	static Engine New(params JsLibrary[] libraries)
	{
		var options = new EngineOptions();

		foreach (JsLibrary library in libraries)
			options.Libraries.Add(library);

		return new Engine(options);
	}

	static string Run(string script, params JsLibrary[] libraries)
	{
		using Engine engine = New(libraries);
		return Run(engine, script);
	}

	static string Run(Engine engine, string script)
	{
		try
		{
			JsValue v = engine.Run(script), result;

			for (int k = 0; k < 20 && !v.TryGetResult(out result); k++)
				engine.Tick(0.01);

			return v.TryGetResult(out result) ? result.ToString() : "it waits";
		}
		catch (JsException e)
		{
			return e.ErrorText;
		}
	}

	const string Greeter = "globalThis.Greeter = class Greeter { constructor(names) { this.names = names; } greet() { return this.names.map(n => n.trim().padEnd(3, '.')).join(' ') + Math.max(1, 2) + [...new Set([1, 1])].length; } fail() { null.x; } };";
	const string Module = "export class Greeter { greet() { return 'module ' + [3, 1].sort().join(); } }\nexport default 5;";

	public static int Run()
	{
		// ---- a global ----

		int asked = 0;
		JsLibrary global = JsPackage.Global("Greeter", () => { asked++; return Greeter; });
		Check("the text is read at the first touch", "function 1", () =>
		{
			using Engine engine = New(global);
			engine.Run("var a = 'Greeter' in globalThis");
			string before = asked.ToString();
			string type = Run(engine, "typeof Greeter; typeof Greeter");
			return before == "0" ? type + " " + asked : "read too early";
		});
		Check("a global works", "a.. bcd21", () => Run("new Greeter([' a', 'bcd ']).greet()", global));
		Check("each engine has its own", "1 undefined", () =>
		{
			using Engine one = New(global), two = New(global);
			one.Run("Greeter.x = 1");
			return Run(one, "Greeter.x") + " " + Run(two, "Greeter.x");
		});
		Check("its lines in a stack", "TypeError: Cannot read properties of null (reading 'x')\n    at Greeter.fail (Greeter:1:217)\n    at script.js:1:23", () => Run("try { new Greeter([]).fail() } catch (e) { e.stack }", global));
		Check("a script can put something else there", "7 0", () => { asked = 0; return Run("Greeter = 7; Greeter", global) + " " + asked; });
		Check("and declare it", "8 9", () => Run("var Greeter = 8; Greeter", global) + " " + Run("let Greeter = 9; Greeter", global));
		Check("a module as a global", "module 1,3", () => Run("new Greeter().greet()", JsPackage.Global("Greeter", () => Module)));
		const string Two = "let count = globalThis.count = (globalThis.count || 0) + 1; export class One { }; export const Two = () => new One(); export const Three = count;";
		Check("several of one text", "true 1 1", () => Run("[Two() instanceof One, Three, count].join(' ')", JsPackage.Global("One Two Three", () => Two)));
		Check("what a script put there before stays", "mine 1 true", () => Run("One = 'mine'; [One, Three, Two() !== One].join(' ')", JsPackage.Global("One Two Three", () => Two)));
		Check("what it deleted stays away", "undefined 1", () => Run("delete globalThis.One; [typeof One, Three].join(' ')", JsPackage.Global("One Two Three", () => Two)));
		Check("one of several is missing", "Error: The text of One made no Four, again", () => Run("One", JsPackage.Global("One Four", () => Two)) + ", again" + Run("try { One } catch (e) { '' }", JsPackage.Global("One Four", () => Two)));
		Check("a script that makes two", "1 2", () => Run("[B, A].reverse().join(' ')", JsPackage.Global("A B", () => "var A = 1; globalThis.B = 2;")));
		Check("the default of a module", "5", () => Run("Five", JsPackage.Global("Five", () => Module)));
		Check("a text without the global", "Error: The text of Other made no Other", () => Run("Other", JsPackage.Global("Other", () => Greeter)));
		Check("a mistake in the syntax", "SyntaxError", () => Run("try { Bad } catch (e) { e.name }", JsPackage.Global("Bad", () => "let let = 1;")));
		Check("an error in the text, twice", "RangeError no RangeError no", () => Run("let s = []; for (let k = 0; k < 2; k++) try { Bad } catch (e) { s.push(e.name, e.message) } s.join(' ')", JsPackage.Global("Bad", () => "throw new RangeError('no')")));
		Check("an exception of the host", "gone 1", () => Run("try { Bad } catch (e) { e.message + ' ' + 1 }", JsPackage.Global("Bad", () => throw new IOException("gone"))));
		Check("no text", "Error: There is no text for Bad", () => Run("Bad", JsPackage.Global("Bad", () => null)));
		Check("a module that waits", "Error: The module Slow waits for something, so it can only be imported", () => Run("Slow", JsPackage.Global("Slow", () => "await new Promise(() => { }); export const Slow = 1;")));
		Check("two that need each other", "a.. b..21 yes", () => Run("Second", JsPackage.Global("Second", () => "globalThis.Second = new Greeter(['a', 'b']).greet() + ' yes'"), global));

		// ---- modules ----

		JsLibrary module = JsPackage.Module("greeter", () => Module);
		Check("import() of a module", "module 1,3 5", () => Run("import('greeter').then(m => new m.Greeter().greet() + ' ' + m.default)", module));
		Check("the game's loader still works", "true own", () =>
		{
			using var engine = new Engine(new EngineOptions { Libraries = { module }, ModuleLoader = (name, from) => new JsSource(name, "import { Greeter } from 'greeter'; export default typeof Greeter == 'function'; export const own = 'own';") });
			JsValue m = engine.Import("mine");
			return m.Get("default") + " " + m.Get("own");
		});
		Check("a module that is not there", "Cannot find module 'other'", () => Run("import('other').catch(e => e.message)", module));

		// ---- downloads ----

		JsDownload waiting = null;
		int starts = 0;
		JsLibrary later = JsPackage.Download("greeter", d => { waiting = d; starts++; });
		Check("an import waits for the download", "it waits, 1 start, module 1,3 module 1,3 true", () =>
		{
			using Engine engine = New(later);
			string first = Run(engine, "var got = []; import('greeter').then(m => got.push(m)); import('greeter').then(m => got.push(m)); new Promise(() => { })");
			waiting.Done(Module);
			engine.Tick(0);
			return first + ", " + starts + " start, " + Run(engine, "got.map(m => new m.Greeter().greet()).join(' ') + ' ' + (got[0] === got[1])");
		});
		Check("a download that fails, and the next one", "offline 2 module 1,3", () =>
		{
			starts = 0;
			using Engine engine = New(later);
			engine.Run("var s = ''; import('greeter').catch(e => s = e.message)");
			waiting.Fail("offline");
			engine.Tick(0);
			engine.Run("var t = ''; import('greeter').then(m => t = new m.Greeter().greet())");
			waiting.Done(Module);
			engine.Tick(0);
			return Run(engine, "s") + " " + starts + " " + Run(engine, "t");
		});
		Check("a text that is there at once", "module 1,3", () => Run("import('greeter').then(m => new m.Greeter().greet())", JsPackage.Download("greeter", d => d.Done(Module))));
		Check("an exception of start", "no network", () => Run("import('greeter').catch(e => e.message)", JsPackage.Download("greeter", d => throw new IOException("no network"))));
		Check("a wrong text", "SyntaxError", () => Run("import('greeter').catch(e => e.name)", JsPackage.Download("greeter", d => d.Done("let let"))));
		Check("import from without a download", "Cannot find module 'greeter' imported from mine", () =>
		{
			using var engine = new Engine(new EngineOptions { Libraries = { later }, ModuleLoader = (name, from) => new JsSource(name, "import { Greeter } from 'greeter';") });
			try { engine.Import("mine"); return "nothing"; }
			catch (JsException e) { return e.ErrorText.Replace("Error: ", ""); }
		});
		Check("Done that nobody waits for", true, () =>
		{
			try { waiting.Done("1"); waiting.Done("1"); return false; }
			catch (InvalidOperationException) { return true; }
		});

		// ---- limits ----

		Check("the time of a package is the caller's", "time limit, then 3", () =>
		{
			using var engine = new Engine(new EngineOptions { TimeLimitMs = 50, Libraries = { JsPackage.Global("Slow", () => "if (globalThis.wait) while (true) { } globalThis.Slow = 3;") } });
			string first = "";
			try { engine.Run("var wait = true; try { Slow } catch (e) { }"); }
			catch (JsException e) { first = e.IsLimit && e.ErrorText.Contains("time limit") ? "time limit" : e.ErrorText; }
			return first + ", then " + Run(engine, "wait = false; Slow");
		});
		Check("and its memory", true, () =>
		{
			using var engine = new Engine(new EngineOptions { MemoryLimit = 3000000, Libraries = { JsPackage.Global("Big", () => "globalThis.Big = []; while (true) Big.push({ a: 1 });") } });
			try { engine.Run("Big"); return "no limit"; }
			catch (JsException e) { return e.IsLimit; }
		});

		Tampered();
		Console.WriteLine((s_Bad == 0 ? "PACKAGE_HOST_PASS: " : "PACKAGE_HOST_FAIL: ") + s_Good + " good, " + s_Bad + " bad");
		return s_Bad == 0 ? 0 : 1;
	}

	// A script that puts something else in place of the library: a package works as before, and the script sees what it did.
	static void Tampered()
	{
		const string all = "for (const C of [Array, String, Number, Boolean, Symbol, Map, Set, WeakMap, Promise, Date, RegExp, Function, Error, Math, JSON]) for (const o of [C, C.prototype]) if (o) for (const k of ['map', 'filter', 'join', 'push', 'slice', 'trim', 'padEnd',"
			+ " 'get', 'set', 'has', 'add', 'max', 'floor', 'stringify', 'isArray', 'from', 'includes', 'indexOf', 'sort', 'toFixed', 'keys', 'then', 'call', 'apply', 'bind', 'getTime', 'test', 'replace', 'split', 'toUpperCase'])"
			+ " if (Object.hasOwn(o, k)) o[k] = () => { throw new Error('changed ' + k); };";
		const string used = "globalThis.Used = () => { const m = new Map(), a = [3, 1, 2]; m.set('a', 1); m.set('b', 2); return [a.map(x => x * 2).filter(x => x > 2).join(), 'x'.padEnd(3, '-'), m.get('b'), m.has('c'), Math.max(...a), JSON.stringify({ a }), Array.isArray(a),"
			+ " Array.from('ab').includes('b'), a.slice(1).indexOf(2), (1.5).toFixed(2), a.sort().join('') , 'a b'.split(' ').length, 'a'.toUpperCase(), (function () { return this; }).call(5) + 1, new Date(5).getTime(), Object.keys({ q: 1 }).join()].join(' '); };";
		const string expected = "6,4 x-- 2 false 3 {\"a\":[3,1,2]} true true 1 1.50 123 2 A 6 5 q";
		JsLibrary package = JsPackage.Global("Used", () => used);
		// A long text: its functions are compiled when they are called the first time, here after the changes.
		JsLibrary late = JsPackage.Global("Used", () => used + "//" + new string('-', 20000)), lateModule = JsPackage.Global("Used", () => used.Replace("globalThis.Used", "export const Used") + "//" + new string('-', 20000));
		Func<JsLibrary, string> Twice = library =>
		{
			using Engine engine = New(library);
			Run(engine, "Used; " + all);
			return Run(engine, "let Math = 1, Date = 2; Used()");
		};
		Check("a long text", expected + " | " + expected, () => Run(all + " Used()", late) + " | " + Twice(late));
		Check("a long module", expected + " | " + expected, () => Run(all + " Used()", lateModule) + " | " + Twice(lateModule));
		Check("the script after it", "changed map", () => Run("function mine() { try { return [1, 2, 3].map(x => x * 2 + 1).join() + 'a function that is long enough to wait for its first call'; } catch (e) { return e.message; } } Used; " + all + " Used(); mine(); //" + new string('-', 20000), late));
		Check("nothing changed", expected, () => Run("Used()", package));
		Check("changed before it loads", expected, () => Run(all + " Used()", package));
		Check("changed after it loaded", expected + " " + expected, () => Run("const first = Used(); " + all + " first + ' ' + Used()", package));
		// Of a long text a function is compiled at its first call, when the script has changed all.
		JsLibrary wide = JsPackage.Global("Used", () => used.Replace("[a.map", "[(() => [3, 1, 2].map(x => x - 0))().map") + "/*" + new string(' ', 20000) + "*/");
		Check("compiled after the change", expected, () => Run("const keep = Used; " + all + " keep()", wide));
		Check("compiled after the change of the globals", expected, () => Run("const keep = Used; globalThis.Map = globalThis.Array = globalThis.JSON = globalThis.Object = null; let Math = 1, Date = 2; keep()", wide));
		Check("a late function of the game sees its own", "changed map 7", () => Run("const keep = Used, own = () => { try { return [1].map(x => x).length + 'This function is long enough to be compiled at its first call, and not before it.'; } catch (e) { return e.message + ' ' + Reflect; } };" + all + " let Reflect = 7; keep(); own()" + "/*" + new string(' ', 20000) + "*/", wide));
		Check("the script sees its own", "changed map", () => Run(all + " Used(); try { [1].map(x => x) } catch (e) { e.message }", package));
		Check("the globals too", expected, () => Run("globalThis.Map = globalThis.Array = globalThis.JSON = globalThis.Object = null; let Math = 1, Date = 2; Used()", package));
		// Each of these is a call that the engine makes itself, by the standard. The page has the list: README.md, "What a package gets".
		foreach (var (change, use, covered) in new[]
		{
			("Map.prototype.set", "new Map([[1, 2]])", false), ("Set.prototype.add", "new Set([1])", false), ("RegExp.prototype.exec", "'a'.replace(/a/, 'b')", false), ("RegExp.prototype.exec", "/a/.exec('a')", true),
			("Array.prototype[Symbol.iterator]", "[...[1]]", false), ("Array.prototype[Symbol.iterator]", "(() => { for (const x of [1]) return x; })()", false), ("Promise.prototype.then", "Promise.resolve(1).catch(x => x)", false),
			("Promise.prototype.then", "(async () => { await Promise.resolve(1); })()", true), ("Array.prototype.join", "String([1])", false), ("Date.prototype.toISOString", "JSON.stringify(new Date(0))", false), ("Array.prototype.push", "[].push(1)", true),
		})
			Check(change + " in " + use, covered ? "fine" : "Error: changed", () => Run(change + " = () => { throw new Error('changed'); }; Asks", JsPackage.Global("Asks", () => "globalThis.Asks = (" + use + ", 'fine');")));
		Check("deleted ones too", expected, () => Run("delete Array.prototype.map; delete Math.max; delete globalThis.JSON; delete String.prototype.padEnd; Used()", package));
		Check("with getters", expected, () => Run("Object.defineProperty(Array.prototype, 'map', { get() { throw 1; } }); Object.defineProperty(globalThis, 'Map', { get() { throw 1; } }); Used()", package));
		Check("another prototype", expected, () => Run("Object.setPrototypeOf(Map.prototype, null); Object.setPrototypeOf(Array.prototype, { map: 1 }); Used()", package));
		Check("a function of a package that a script gets is the usual one", "true true", () => Run("Out.map === Array.prototype.map ? 'true ' + (Out.Map === Map) : ''", JsPackage.Global("Out", () => "globalThis.Out = { map: [].map, Map };")));
		Check("an own method wins", "own 1 own", () => Run("Mine", JsPackage.Global("Mine", () => "class A extends Array { map() { return 'own'; } } globalThis.Mine = new A().map() + ' ' + [1].map(x => x) + ' ' + ({ map: () => 'own' }).map();")));
		Check("what a package adds it sees too", "added", () => Run("Adds", JsPackage.Global("Adds", () => "Array.prototype.extra = () => 'added'; globalThis.Adds = [].extra();")));
		Check("a large object that gets a name later", "function 5", () => Run("Large", JsPackage.Global("Large", () => "const o = {}, f = () => o.hasOwnProperty; for (let i = 0; i < 100; i++) o['k' + i] = i; const s = typeof f() + typeof f(); o.hasOwnProperty = 5; globalThis.Large = s.slice(8) + ' ' + f();")));
		Check("one place for many objects", "3 1 0 length Map", () => Run("Many", JsPackage.Global("Many", () => "const f = o => o.name, g = o => o.size ?? o.length; globalThis.Many = [g([1, 2, 3]), g(new Map([[1, 1]])), g(new Set()), f({ name: 'length' }), f(Map)].join(' ');")));
	}

	// ---- how long ----

	public static void Bench(string temporal)
	{
		string text = File.ReadAllText(temporal);
		var ways = new (string Name, JsLibrary[] Libraries)[] { ("C# module", new[] { JsTemporal.Library }), ("package", new[] { JsLibrary.BigIntegers, JsPackage.Global("Temporal", () => text) }) };
		string[] calls =
		{
			"date.add({ days: 40 })", "date.until(other).days", "Temporal.PlainDate.from('2024-02-29')", "date.toString()", "time.with({ minute: 5 })", "dt.until(dt2, { largestUnit: 'year', smallestUnit: 'day' })",
			"instant.toString()", "zoned.add({ hours: 25 })", "duration.round({ largestUnit: 'day' })", "Temporal.PlainDate.compare(date, other)",
		};
		Console.WriteLine("| | " + string.Join(" | ", Array.ConvertAll(ways, w => w.Name)) + " |");
		var rows = new Dictionary<string, List<string>>();

		foreach (var way in ways)
		{
			void Row(string name, string value) { if (!rows.ContainsKey(name)) rows[name] = new List<string>(); rows[name].Add(value); }

			// The first one pays for the program itself.
			double engine = 0, first = 0;

			for (int round = 0; round < 6; round++)
			{
				var clock = System.Diagnostics.Stopwatch.StartNew();
				using Engine e = New(way.Libraries);
				double made = clock.Elapsed.TotalMilliseconds;
				clock.Restart();
				e.Run("Temporal.PlainDate.from('2024-01-31').add({ months: 1 }).toString()");
				double used = clock.Elapsed.TotalMilliseconds;

				if (round == 0) Row("the first engine of the program: its first use, ms", used.ToString("F1"));

				if (round > 0 && (round == 1 || made < engine)) engine = made;
				if (round > 0 && (round == 1 || used < first)) first = used;
			}

			Row("new Engine, ms", engine.ToString("F2"));
			Row("first use, ms", first.ToString("F2"));
			using Engine run = New(way.Libraries);
			run.Run("const date = Temporal.PlainDate.from('2024-01-31'), other = Temporal.PlainDate.from('2024-07-01'), time = Temporal.PlainTime.from('12:30'), dt = Temporal.PlainDateTime.from('2020-02-29T12:00'), dt2 = Temporal.PlainDateTime.from('2024-07-01T06:00'),"
				+ " instant = Temporal.Instant.from('2024-01-01T00:00:00.5Z'), zoned = instant.toZonedDateTimeISO('UTC'), duration = Temporal.Duration.from({ hours: 1000 });");

			foreach (string call in calls)
			{
				JsValue f = run.Run("(n) => { for (let i = 0; i < n; i++) " + call + "; }");
				double best = double.MaxValue;

				for (int round = 0; round < 25; round++)
				{
					var clock = System.Diagnostics.Stopwatch.StartNew();
					f.Call(200);
					best = Math.Min(best, clock.Elapsed.TotalMilliseconds * 1000 / 200);
				}

				Row("`" + call + "`, µs", best.ToString("F2"));
			}
		}

		foreach (var row in rows)
			Console.WriteLine("| " + row.Key + " | " + string.Join(" | ", row.Value) + " |");
	}
}
