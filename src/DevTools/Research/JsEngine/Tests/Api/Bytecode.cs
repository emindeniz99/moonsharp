using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JsEngine;

// Files with compiled code: ../../Bytecode.md.
static partial class Tests
{
	static byte[] Saved(string code, string name = "script.js", JsBytecode parts = JsBytecode.Places, bool isModule = false, EngineOptions options = null)
	{
		using var engine = new Engine(options ?? new EngineOptions());
		return Saved(isModule ? engine.CompileModule(code, name) : engine.Compile(code, name), parts);
	}

	static byte[] Saved(CompiledScript script, JsBytecode parts = JsBytecode.Places)
	{
		var stream = new MemoryStream();
		script.Save(stream, parts);
		return stream.ToArray();
	}

	static JsException Fails(Action f)
	{
		try { f(); }
		catch (JsException e) { return e; }

		throw new Exception("no JsException");
	}

	static void BytecodeRuns()
	{
		byte[] bytes = Saved("var runs = (globalThis.runs || 0) + 1; let hidden = 5; const fixed = 6; class Enemy { #hp = 3; hit() { return --this.#hp; } } function add(a, b = hidden) { return a + b; } [runs, add(1), new Enemy().hit()].join()");
		using var engine = new Engine();
		CompiledScript script = engine.Load(bytes);
		Check.Same("1,6,2", script.Run().AsString());
		Check.Same("2,6,2", script.Run().AsString()); // the class is made again, with private names of its own
		Check.Same(11.0, engine.Global.Get("add").Call(5, 6).AsNumber());
		// Scripts after it, as texts and as files, see its variables.
		Check.Same("5 6 2", engine.Run("hidden + ' ' + fixed + ' ' + new Enemy().hit()").AsString());
		Check.Same("TypeError: Assignment to constant variable.", Fails(() => engine.Run("fixed = 1")).ErrorText);
		Check.Same("TypeError: Assignment to constant variable.", Fails(() => engine.Load(Saved("fixed = 1")).Run()).ErrorText);
		Check.Same(8.0, engine.Load(Saved("hidden += 3")).Run().AsNumber());
		Check.Same("SyntaxError: Identifier 'hidden' has already been declared", Fails(() => engine.Load(bytes)).ErrorText);
	}

	static void BytecodeOfAScriptAfterAnother()
	{
		var stream = new MemoryStream();

		using (var build = new Engine())
		{
			build.Compile("let count = 1", "a.js");
			build.Compile("() => ++count", "b.js").Save(stream);
		}

		using var engine = new Engine();
		Check.Same("Error: b.js was compiled after a script that declares 'count', and no script of this engine does", Fails(() => engine.Load(stream.ToArray())).ErrorText);
		engine.Run("let count = 5");
		Check.Same(6.0, engine.Load(stream.ToArray()).Run().Call().AsNumber());
		Check.Same(6.0, engine.Run("count").AsNumber());
	}

	static void BytecodeIsTheSameEachTime()
	{
		const string code = "function f({ a, b: [c] }) { return `${a} ${c} ${/x+/g.test('x')}`; } class A { #x = 1; static y = 2; get x() { return this.#x; } } let t = [1, 2, 3], s = 'é€'; f";

		foreach (JsBytecode parts in new[] { JsBytecode.Code, JsBytecode.Places, JsBytecode.Source })
		{
			byte[] first = Saved(code, "a.js", parts);
			Check.Same(Convert.ToHexString(first), Convert.ToHexString(Saved(code, "a.js", parts)));

			// Also from what was loaded, before and after it ran, and with less in it.
			using var engine = new Engine();
			CompiledScript script = engine.Load(first);

			for (int k = 0; k < 2; k++)
			{
				var stream = new MemoryStream();
				script.Save(stream, parts);
				Check.Same(Convert.ToHexString(first), Convert.ToHexString(stream.ToArray()));
				script.Run();
			}

			var less = new MemoryStream();
			script.Save(less, JsBytecode.Code);
			Check.Same(Convert.ToHexString(Saved(code, "a.js", JsBytecode.Code)), Convert.ToHexString(less.ToArray()));

			if (parts != JsBytecode.Source)
				Check.Throws<InvalidOperationException>(() => script.Save(new MemoryStream(), JsBytecode.Source));
		}
	}

	// The compiler makes a NaN of 0 / 0, whose sign is not the same on each processor.
	static void BytecodeIsTheSameOnEachMachine()
	{
		string bytes = Convert.ToHexString(Saved("0 / 0"));
		Check.That(bytes.Contains("000000000000F87F") && !bytes.Contains("000000000000F8FF"), bytes);
	}

	static void BytecodeAndPlaces()
	{
		const string code = "function aim(target) {\n  return target.name.first;\n}\nfunction f() { return Math.nothing(); }\n[aim, f, f.toString()]";
		string stack = "", expected = "";

		foreach (JsBytecode parts in new[] { JsBytecode.Code, JsBytecode.Places, JsBytecode.Source })
		{
			using var engine = new Engine();
			JsValue all = engine.Load(Saved(code, "enemy.js", parts)).Run();
			JsException e = Fails(() => all.Get(0).Call(engine.NewObject()));
			stack += e.Message + " " + e.FileName + " " + e.Line + " " + e.Column + "\n" + e.ScriptStack + "\n" + Fails(() => all.Get(1).Call()).Message + "\n" + all.Get(2).AsString() + "\n";
			string place = parts == JsBytecode.Code ? "enemy.js" : "enemy.js:2:22";
			expected += "TypeError: Cannot read properties of undefined (reading 'first') (" + place + ") enemy.js " + (parts == JsBytecode.Code ? "0 0" : "2 22") + "\nTypeError: Cannot read properties of undefined (reading 'first')\n    at aim (" + place + ")\n"
				+ "TypeError: Math.nothing is not a function (" + (parts == JsBytecode.Code ? "enemy.js" : "enemy.js:4:28") + ")\n" + (parts == JsBytecode.Source ? "function f() { return Math.nothing(); }" : "function f() { [native code] }") + "\n";
		}

		Check.Same(expected, stack);

		// Every way to end a line; \r\n ends one.
		const string lines = "1;\r\n2;\r3;\n4;\u20285;\u2029\r\n  nothing";

		foreach (JsBytecode parts in new[] { JsBytecode.Places, JsBytecode.Source })
		{
			using var engine = new Engine();
			CompiledScript script = engine.Load(Saved(lines, "a.js", parts));
			Check.Same("ReferenceError: nothing is not defined (a.js:7:3)", Fails(() => script.Run()).Message);
		}
	}

	static void BytecodeInAProfile()
	{
		const string code = "function work() { let n = 0; for (let k = 0; k < 3000000; k++) n += k % 7; return n; }\nwork()";

		foreach (JsBytecode parts in new[] { JsBytecode.Code, JsBytecode.Places })
		{
			using var engine = new Engine();
			CompiledScript script = engine.Load(Saved(code, "enemy.js", parts));
			Profiled(engine, () => script.Run(), "work (" + (parts == JsBytecode.Code ? "enemy.js" : "enemy.js:1") + ")\n");
		}
	}

	// Without bytecode too: the function that a promise gives to its script has none.
	static void ProfileOfAFunctionWithoutAName()
	{
		using var engine = new Engine();
		Profiled(engine, () => engine.Run("{ let n = 0; const slow = { get then() { for (let k = 0; k < 3000000; k++) n += k % 7; } }; new Promise(done => done(slow)); }"), "(anonymous) (C#)\n");
	}

	// On a busy machine a run can count as one of the JIT compiler.
	static void Profiled(Engine engine, Action run, string line)
	{
		string table = "";

		for (int k = 0; k < 20 && !table.Contains(line); k++)
		{
			JsProfile profile = engine.StartProfiling();
			run();
			profile.Stop();
			table = profile.ToString(10);
			Check.That(profile.ToCpuProfile("").Length > 100, "a profile");
		}

		Check.That(table.Contains(line), table);
	}

	static void BytecodeOfModules()
	{
		var texts = new Dictionary<string, string>
		{
			["main.js"] = "export const own = 'build/main.js'; import def, { add as plus, count } from './lib.js'; import * as all from './lib.js'; import data from './data.json' with { type: 'json' }; export * from './more.js'; export { plus };\n"
				+ "export const result = [plus(1, 2), def.name, count, Object.keys(all).join(' '), data.x, import.meta.url]; export const later = import('./late.js').then(m => m.default); export default class Main { #a = 7; get a() { return this.#a; } }",
			["lib.js"] = "export function add(a, b) { count++; return a + b; } export let count = 0; export default class Lib { }",
			["more.js"] = "export const more = await Promise.resolve('waited');",
			["late.js"] = "export default import.meta.url + ' late';",
			["data.json"] = "{ \"x\": 9 }",
		};

		// All as text, all as bytecode, and mixed.
		for (int mixed = 0; mixed < 16; mixed++)
		{
			using var engine = new Engine(new EngineOptions
			{
				ModuleLoader = (specifier, importer) =>
				{
					string name = specifier.Substring(2);
					int k = Array.IndexOf(new[] { "main.js", "lib.js", "more.js", "late.js" }, name);
					Check.That(importer == "" || importer == "game/main.js", "the importer is " + importer); // the name of the loader and not the one that it was compiled with
					return k < 0 || (mixed & 1 << k) == 0 ? new JsSource("game/" + name, texts[name]) : new JsSource("game/" + name, Saved(texts[name], "build/" + name, JsBytecode.Code, true));
				}
			});
			JsValue main = engine.Import("./main.js"), given;

			for (int k = 0; k < 9; k++)
				engine.Tick();

			Check.That(main.TryGetResult(out main), "it waits");
			Check.Same("3,Lib,1,add count default,9,game/main.js", main.Get("result").Invoke("join").AsString());
			Check.Same("waited", main.Get("more").AsString());
			Check.Same("build/main.js", main.Get("own").AsString()); // a text that is the name by chance stays as it is
			Check.That(main.Get("later").TryGetResult(out given), "it waits");
			Check.Same("game/late.js late", given.AsString());
			Check.Same(7.0, engine.Run("M => new M().a").Call(main.Get("default")).AsNumber());
		}
	}

	static void BytecodeOfAModuleThatDoesNotFit()
	{
		byte[] script = Saved("1"), module = Saved("\nimport { b } from './a.js';", "m.js", JsBytecode.Places, true), empty = Saved("", "a.js", JsBytecode.Places, true);
		using var engine = new Engine(new EngineOptions { ModuleLoader = (s, i) => new JsSource(s, s == "m" ? module : s == "s" ? script : empty) });
		Check.Same("SyntaxError: The requested module './a.js' does not provide an export named 'b' (m:2:10)", Fails(() => engine.Import("m")).Message);
		Check.Same("Error: s is bytecode of a script and not of a module", Fails(() => engine.Import("s")).ErrorText);
		Check.Same("Error: m.js is bytecode of a module: give it to EngineOptions.ModuleLoader", Fails(() => engine.Load(module)).ErrorText);
		Check.Same("TypeError: ./a.js is bytecode and no text", Fails(() => engine.Run("import('./a.js', { with: { type: 'json' } })").TryGetResult(out _)).ErrorText);
		Check.Throws<InvalidOperationException>(() => engine.CompileModule("1", "x.js").Run());
		Check.Same("SyntaxError: Unexpected token ')' (x.js:2:1)", Fails(() => engine.CompileModule("\n)", "x.js")).Message);
	}

	static void BytecodeOfAnotherVersion()
	{
		byte[] bytes = Saved("1 + 1");
		Check.That(Engine.CanLoad(bytes), "CanLoad");
		bytes[4]++;
		Check.That(!Engine.CanLoad(bytes) && !Engine.CanLoad(null) && !Engine.CanLoad(new byte[0]) && !Engine.CanLoad(new byte[100]), "another version");
		using var engine = new Engine(new EngineOptions { ModuleLoader = (s, i) => new JsSource(s, bytes) });
		string all = Fails(() => engine.Load(bytes)).ErrorText + "\n" + Fails(() => engine.Import("enemy.js")).ErrorText + "\n" + Fails(() => engine.Load(new byte[0])).ErrorText + "\n" + Fails(() => engine.Load(new byte[99])).ErrorText;
		Check.That(System.Text.RegularExpressions.Regex.IsMatch(all, @"^Error: This is bytecode of version \d+, and this engine reads version \d+: compile it again, or give the engine the text
Error: enemy.js is bytecode of version \d+, and this engine reads version \d+: compile it again, or give the engine the text
Error: This is no bytecode
Error: This is no bytecode$"), all);
		Check.Same(2.0, engine.Run("1 + 1").AsNumber());
	}

	// Each byte of a file, and each end of it: found when it is loaded.
	static void BytecodeThatIsDamaged()
	{
		byte[] good = Saved("let x = 1; function f() { return x + 'é'; } f()");
		using var engine = new Engine();

		for (int k = 0; k < good.Length; k++)
		{
			var bad = (byte[])good.Clone();
			bad[k] ^= (byte)(1 << k % 8);
			string text = Fails(() => engine.Load(bad)).ErrorText;
			Check.That(k < 4 ? text.EndsWith("no bytecode") : k < 6 ? text.Contains("version") : text.EndsWith("is damaged: its hash is another one"), k + ": " + text);
			Fails(() => engine.Load(good.AsSpan(0, k).ToArray()));
		}

		Check.Same("1é", engine.Load(good).Run().AsString());
	}

	static void BytecodeAndEval()
	{
		const string code = "function f(a) {\n  let b = 2;\n  return eval('a + b');\n}\nf(1)";
		JsException e = Fails(() => Saved(code, "e.js"));
		Check.Same("SyntaxError: eval(..) by its name reads the variables around it and needs the text of the script: save it with JsBytecode.Source (e.js:3:10)", e.Message);
		using var engine = new Engine();
		Check.Same(3.0, engine.Load(Saved(code, "e.js", JsBytecode.Source)).Run().AsNumber());
		Check.Same(5.0, engine.Load(Saved("var g = 5; (0, eval)('g')")).Run().AsNumber()); // only the globals
	}

	// In a long text a function is compiled at its first call, or by Save.
	static void BytecodeOfWhatNobodyCalled()
	{
		string rest = "; return " + string.Join(" + ", Enumerable.Range(0, 40)) + " }\n", all = string.Concat(Enumerable.Range(0, 200).Select(k => "function f" + k + "(a) { const g = b => { let c = a + b; return c" + rest + " return g(" + k + ") }\n"));
		using var engine = new Engine();
		CompiledScript script = engine.Compile(all + "[f3(1), f4]");
		Check.Same("4,6", script.Run().Get(0) + "," + script.Run().Get(1).Call(2));
		byte[] saved = Saved(script);
		Check.That(saved.SequenceEqual(Saved(all + "[f3(1), f4]")), "the same file after two calls");

		using var other = new Engine();
		Check.Same(6.0, other.Load(saved).Run().Get(1).Call(2).AsNumber());

		JsException e = Fails(() => Saved(engine.Compile(all + "function late() { return eval('1')" + rest)));
		Check.That(e.Message.StartsWith("SyntaxError: eval(..) by its name"), e.Message);
	}

	static void BytecodeAndLibraries()
	{
		var with = new EngineOptions { Libraries = { JsLibrary.BigIntegers } };
		byte[] bytes = Saved("[12345678901234567890123n, -(2n ** 70n), 5n].join()", "big.js", JsBytecode.Places, false, with);
		using var without = new Engine();
		using var engine = new Engine(with);
		Check.Same("Error: This has big integers, and the engine does not: JsLibrary.BigIntegers in EngineOptions.Libraries (BigInt is not available)", Fails(() => without.Load(bytes)).ErrorText);
		Check.Same("12345678901234567890123,-1180591620717411303424,5", engine.Load(bytes).Run().AsString());
	}

	static void BytecodeAndReload()
	{
		string text = "export let n = 0; export function f() { n++; return 'old ' + n; }";
		JsBytecode parts = JsBytecode.Source;
		using var engine = new Engine(new EngineOptions { HotReload = true, ModuleLoader = (s, i) => new JsSource(s, Saved(text, s, parts, true)) });
		JsValue m = engine.Import("a.js"), f = m.Get("f");
		Check.Same("old 1", f.Call().AsString());
		Check.That(!engine.Reload("a.js"), "nothing is new");
		text = text.Replace("old", "new");
		Check.That(engine.Reload("a.js"), "Reload");
		Check.Same("new 2", f.Call().AsString());
		parts = JsBytecode.Places;
		text = text.Replace("new", "newer");
		Check.Same("Error: a.js was compiled without its text, and Reload needs that: JsBytecode.Source", Fails(() => engine.Reload("a.js")).ErrorText);
		Check.Same("new 3", f.Call().AsString());
		Check.Throws<InvalidOperationException>(() => engine.CompileModule("export let a = 1;", "b.js").Save(new MemoryStream()));
	}

	static void BytecodeHasLimits()
	{
		using var engine = new Engine(new EngineOptions { TimeLimitMs = 1000, MemoryLimit = 8 << 20 });
		JsValue all = engine.Load(Saved("[() => { for (;;) { } }, () => { const a = []; for (;;) a.push([]); }, () => { try { (function f() { f(); })(); } catch (e) { return e.message; } }]")).Run();
		Check.That(Fails(() => all.Get(0).Call()).IsLimit, "time");
		Check.That(Fails(() => all.Get(1).Call()).IsLimit, "memory");
		Check.Same("Maximum call stack size exceeded", all.Get(2).Call().AsString());
		// The file itself is too large.
		byte[] large = Saved("const list = [" + string.Join(",", Enumerable.Range(0, 1000000)) + "];");
		JsException e = Fails(() => engine.Load(large).Run());
		Check.That(e.IsLimit && e.ErrorText == "RangeError: out of memory", e.ErrorText);
		Check.Same(2.0, engine.Run("1 + 1").AsNumber());

		// Its functions are, once they are read: 200 with 200 patterns each, which nobody runs. The file has 300 KB.
		string body = string.Concat(Enumerable.Range(0, 200).Select(k => "/a+" + k + "/; "));
		byte[] functions = Saved("globalThis.all = [" + string.Join(",", Enumerable.Range(0, 200).Select(k => "x => { if (x) { " + body + "} return " + k + "; }")) + "]");
		using var second = new Engine(new EngineOptions { MemoryLimit = 4 << 20 });
		all = second.Load(functions).Run();
		Check.Same(3.0, all.Get(3).Call().AsNumber());
		e = Fails(() => { for (int k = 0; k < 200; k++) all.Get(k).Call(); });
		Check.That(e.IsLimit && e.ErrorText == "RangeError: out of memory", e.ErrorText + " " + functions.Length);
	}

	// What the host's own code throws is not taken for a mistake of the file.
	static void BytecodeAndExceptionsOfTheHost()
	{
		using var engine = new Engine(new EngineOptions { Console = (level, text) => throw new InvalidCastException("the console"), ModuleLoader = (s, i) => throw new NullReferenceException("the loader") });
		using var other = new Engine();
		engine.Global.Set("bad", engine.NewFunction("bad", a => throw new IndexOutOfRangeException("the function")));
		JsValue all = engine.Load(Saved("[() => console.log(1), () => { try { bad(); } catch (e) { return e.message; } }, x => x]")).Run();
		Check.Same("the console", ((Exception)Check.Throws<InvalidCastException>(() => all.Get(0).Call())).Message);
		Check.Same("the loader", ((Exception)Check.Throws<NullReferenceException>(() => engine.Import("x"))).Message);
		Check.Same("the function", all.Get(1).Call().AsString());
		Check.Throws<ArgumentException>(() => all.Get(2).Call(other.NewObject()));
		Check.Same(1.0, all.Get(2).Call(1).AsNumber());
	}
}
