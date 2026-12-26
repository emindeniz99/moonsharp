using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using JsEngine;

// JsCache: compiled scripts between two starts of a game. ../../Bytecode.md.
static partial class Tests
{
	static readonly string s_Filler = "// " + new string('x', 1000) + "\n";

	sealed class Kept
	{
		public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>();
		public JsCache Cache(string build = "1") { return new JsCache(build, name => { lock (Files) return Files.TryGetValue(name, out byte[] b) ? b : null; }, (name, bytes) => { lock (Files) Files[name] = bytes; }); }
	}

	// One start of a game: what its script gives, and how many scripts came from the cache and from the compiler.
	static string Start(JsCache cache, string code, string name = "game.js", string module = null)
	{
		using var engine = new Engine(new EngineOptions { Cache = cache, Libraries = { JsLibrary.BigIntegers }, ModuleLoader = (s, i) => new JsSource(s, module) });
		string result;

		try { result = (code != null ? engine.Run(code, name) : engine.Import(name).Get("default")).ToString(); }
		catch (JsException e) { result = e.Message + "\n" + e.ScriptStack; }

		cache.Write();
		Check.That(cache.LastError == null, cache.LastError + "");
		return result + " " + cache.Loaded + "+" + cache.Compiled;
	}

	static void CacheOfAScript()
	{
		var kept = new Kept();
		string code = s_Filler + "function f(a) { return a.b.c; } let n = 5n; [f({ b: { c: 1 } }), String(f), n * 2n, /é+/.test('é')].join()";
		Check.Same("1,function f(a) { return a.b.c; },10,true 0+1", Start(kept.Cache(), code));
		Check.Same("1,function f(a) { return a.b.c; },10,true 1+0", Start(kept.Cache(), code));
		Check.Same("1,function f(a) { return a.b.c; },10,true 1+0", Start(kept.Cache(), code, "other.js")); // the same text
		Check.Same(1, kept.Files.Count);
		Check.Same("1,function f(a) { return a.b.c; },10,true 0+1", Start(kept.Cache(), code, "game.ts"));
		Check.Same("1,function f(a) { return a.b.c; },11,true 0+1", Start(kept.Cache(), code.Replace("n * 2n", "n * 2n + 1n")));

		// The second start says of an error what the first one said, with everything that only the text knows.
		string wrong = s_Filler + "function aim(o) {\n  return o.list[0].name(1).first;\n}\naim({ list: [{}] })", said = Start(kept.Cache(), wrong, "a.js");
		Check.That(said.Contains("o.list[0].name is not a function (a.js:3:20)") && said.EndsWith(" 0+1"), said);
		Check.Same(said.Replace(" 0+1", " 1+0"), Start(kept.Cache(), wrong, "a.js"));
	}

	// Each file is compiled for itself, and a script sees what others before it have declared.
	static void CacheOfScriptsInARow()
	{
		var kept = new Kept();
		string[] scripts =
		{
			"let hp = 3; const most = 5; class Enemy { hit() { return --hp; } } var name = 'a'; function f() { try { return later; } catch (e) { return e.name; } }", "const early = f(); let later = 7; new Enemy().hit()",
			"hp += 10; let out = [hp, most, f(), early, typeof later, name]; try { most = 1; } catch (e) { out.push(e.message); } try { soon; } catch (e) { out.push(e.message); } let soon = 1; out.join()", "Math.max(hp, soon) + out.length",
		};

		for (int start = 0; start < 2; start++)
		{
			JsCache cache = kept.Cache();
			using var engine = new Engine(new EngineOptions { Cache = cache });
			var said = new List<string>();

			for (int k = 0; k < scripts.Length; k++)
				said.Add(engine.Run(s_Filler + scripts[k], k + ".js").ToString());

			cache.Write();
			Check.Same("undefined|2|12,5,7,ReferenceError,number,a,Assignment to constant variable.,Cannot access 'soon' before initialization|20", string.Join("|", said));
			Check.Same(start == 0 ? "0+4" : "4+0", cache.Loaded + "+" + cache.Compiled);
		}
	}

	static void CacheOfAModule()
	{
		var kept = new Kept();
		string module = s_Filler + "import.meta; const b = 2; export default b * 21; export { b }";
		Check.Same("42 0+1", Start(kept.Cache(), null, "a.mjs", module));
		Check.Same("42 1+0", Start(kept.Cache(), null, "a.mjs", module));
		Check.Same("undefined 0+0", Start(kept.Cache(), "1; undefined"));
		string wrong = Start(kept.Cache(), module);
		Check.That(wrong.StartsWith("SyntaxError") && wrong.EndsWith(" 0+0"), wrong); // as a script it is another file, and wrong
	}

	// The settings of JSX change the code, and a package of npm gets a function around its text.
	static void CacheOfJsxAndPackages()
	{
		var kept = new Kept();

		string Do(JsLibrary jsx, string name, string text)
		{
			JsCache cache = kept.Cache();
			var packages = new JsPackages(path => path == "node_modules/hat/index.js", path => s_Filler + "exports.size = 7; exports.file = __filename; exports.later = () => import('./missing.js');");
			using var engine = new Engine(new EngineOptions { Cache = cache, Libraries = { jsx, packages.Library }, ModuleLoader = (s, i) => s == name ? new JsSource(name, s_Filler + text) : null });
			string said;

			try { said = engine.Import(name).Get("default").ToString(); }
			catch (JsException e) { said = e.ErrorText; }

			cache.Write();
			Check.That(cache.LastError == null, cache.LastError + "");
			return said + " " + cache.Loaded + "+" + cache.Compiled;
		}

		const string code = "const h = (...a) => 'h ' + a.length, k = (...a) => 'k ' + a.length; export default <b x={1}>2</b>";

		for (int start = 0; start < 2; start++)
			foreach (string name in new[] { "h", "k" })
				Check.Same(name + " 3 " + (start == 0 ? "0+1" : "1+0"), Do(JsJsx.Classic(name, "f"), "a.tsx", code));

		Check.Same(2, kept.Files.Count);
		const string user = "import { size, file, later } from 'hat'; let e = ''; try { await later(); } catch (x) { e = x.message; } export default [size, file, e].join()";
		string first = Do(JsJsx.Library, "b.js", user);
		Check.That(first.StartsWith("7,node_modules/hat/index.js,") && first.Contains("missing.js") && first.EndsWith(" 0+2"), first);
		Check.Same(first.Replace(" 0+2", " 2+0"), Do(JsJsx.Library, "b.js", user));
	}

	// The code of a JsPackage does not see what a script has made of the library: also functions that are read from a kept file at their first call.
	static void CacheOfAPackageOfTheEngine()
	{
		var kept = new Kept();
		const string body = "function twice(list) { return (() => list.map(x => Math.max(x, 1) * 2).join())(); }", check = "import { twice } from 'double'; export default [Doubles.twice([1, 2]), twice([3])].join('|')",
			spoil = "Array.prototype.map = Array.prototype.join = Math.max = () => 'spoiled'; let Math2 = 1; { let k = 0; }";

		for (int start = 0; start < 2; start++)
		{
			JsCache cache = kept.Cache();
			using var engine = new Engine(new EngineOptions { Cache = cache, ModuleLoader = (s, i) => new JsSource(s, check),
				Libraries = { JsPackage.Global("Doubles", () => s_Filler + body + " globalThis.Doubles = { twice };"), JsPackage.Module("double", () => s_Filler + "export " + body) } });
			engine.Run(spoil);
			engine.Run("var join = 0");
			Check.Same("spoiled", engine.Run("[1].map()").AsString());
			Check.Same("2,4,6", engine.Run("Doubles.twice([1, 2, 3])").AsString());
			engine.Run("delete Array.prototype.join; Array.prototype.join = function () { return this[0] + '/' + this[1]; }");
			Check.Same("2,4/6", engine.Import("a.js").Get("default").AsString());
			cache.Write();
			Check.Same(start == 0 ? "0+2" : "2+0", cache.Loaded + "+" + cache.Compiled);
		}
	}

	static void CacheThatIsDamaged()
	{
		var kept = new Kept();
		string code = s_Filler + "let hp = 3; const f = () => hp + 1; f()";
		Check.Same("4 0+1", Start(kept.Cache(), code));
		string key = kept.Files.Keys.Single();
		byte[] good = kept.Files[key];
		var random = new Random(1);

		for (int k = 0; k < 300; k++)
		{
			byte[] bad = (byte[])good.Clone();

			if (k < 100)
				Array.Resize(ref bad, 1 + random.Next(good.Length - 1));
			else
				bad[random.Next(bad.Length)] ^= (byte)(1 << random.Next(8));

			kept.Files[key] = bad;
			Check.Same("4 0+1", Start(kept.Cache(), code));
			Check.Same(Convert.ToHexString(good), Convert.ToHexString(kept.Files[key])); // written anew
		}

		// One of another script, under this name.
		Start(kept.Cache(), code + " + 100");
		kept.Files[key] = kept.Files.Values.First(b => b != good && !b.SequenceEqual(good));
		Check.Same("4 0+1", Start(kept.Cache(), code));
		// Another build does not look at it.
		Check.Same("4 0+1", Start(kept.Cache("2"), code));
		Check.Same("4 1+0", Start(kept.Cache("1"), code));
	}

	static void CacheThatDoesNotWork()
	{
		string code = s_Filler + "7";
		var cache = new JsCache("1", name => throw new IOException("no reading"), (name, bytes) => throw new IOException("no writing"));

		for (int k = 0; k < 2; k++)
		{
			using var engine = new Engine(new EngineOptions { Cache = cache });
			Check.Same(7.0, engine.Run(code).AsNumber());
			Check.Same("no reading", cache.LastError.Message);
			cache.Write();
			Check.Same(k == 0 ? "no writing" : "no reading", cache.LastError.Message); // it does not try to write the same again
		}

		Check.Throws<ArgumentException>(() => new JsCache("", name => null, (name, bytes) => { }));
	}

	// What cannot be kept is not tried again, and what a script does to others is as before.
	static void CacheAndTheRest()
	{
		var kept = new Kept();
		string eval = s_Filler + "(function () { let a = 6; return eval('a + 1'); })()";
		Check.Same("7 0+1", Start(kept.Cache(), eval));
		Check.Same("7 0+0", Start(kept.Cache(), eval));
		Check.Same(0, kept.Files.Values.Single().Length);
		string wrong = Start(kept.Cache(), s_Filler + "let let = 1");
		Check.That(wrong.StartsWith("SyntaxError") && wrong.EndsWith(" 0+0"), wrong);
		Check.Same(1, kept.Files.Count);

		for (int k = 0; k < 2; k++)
		{
			JsCache cache = kept.Cache();
			using var engine = new Engine(new EngineOptions { Cache = cache });
			engine.Run(s_Filler + "const fixed = 1; let count = 1;", "a.js");
			Check.Same(2.0, engine.Run(s_Filler + "count += fixed", "b.js").AsNumber()); // of another script
			Check.Same("TypeError: Assignment to constant variable.", Fails(() => engine.Run(s_Filler + "fixed = 2")).ErrorText);
			Check.Same("SyntaxError: Identifier 'fixed' has already been declared", Fails(() => engine.Run(s_Filler + "const fixed = 1; let count = 1;")).ErrorText);
			Check.Same(2.0, engine.Run("count").AsNumber());
			cache.Write();
			Check.Same(k == 0 ? "0+3" : "3+0", cache.Loaded + "+" + cache.Compiled);
		}

		// HotReload works from the text, also when the cache has the module.
		string module = s_Filler + "export default 1";
		Start(kept.Cache(), null, "a", module);
		JsCache idle = kept.Cache();
		using var editor = new Engine(new EngineOptions { Cache = idle, HotReload = true, ModuleLoader = (s, i) => new JsSource(s, module) });
		Check.Same(1.0, editor.Import("a").Get("default").AsNumber());
		Check.Same("0+0", idle.Loaded + "+" + idle.Compiled);
	}

	static void CacheInAFolder()
	{
		string folder = Path.Combine(Path.GetTempPath(), "js-cache-" + Guid.NewGuid().ToString("N")), code = s_Filler + "1 + 1", big = "// " + new string('y', 20000) + "\n";

		try
		{
			// Written by Tick, on another thread; the script does not wait.
			JsCache cache = JsCache.InFolder(folder, "1");

			using (var engine = new Engine(new EngineOptions { Cache = cache }))
			{
				Check.Same(2.0, engine.Run(code).AsNumber());
				Check.That(!Directory.Exists(folder), "written before Tick");
				engine.Tick();

				for (int k = 0; k < 500 && Files(folder).Length == 0; k++)
					Thread.Sleep(10);
			}

			Check.Same(1, Files(folder).Length);
			Check.Same("2 1+0", Start(JsCache.InFolder(folder, "1"), code));

			// The game ended while it wrote: half a file under a name that nobody reads. The next one takes its place.
			string first = Files(folder).Single(), half = first + ".tmp", mine = Path.Combine(folder, "../" + Path.GetFileName(folder) + ".jsbc");
			byte[] whole = File.ReadAllBytes(first);
			File.Move(first, half);
			File.WriteAllBytes(half, new byte[10]);
			Check.Same("2 0+1", Start(JsCache.InFolder(folder, "1"), code));
			Check.That(!File.Exists(half) && File.ReadAllBytes(first).SequenceEqual(whole), "the half file");
			// The list names a file that is not the cache's own.
			File.WriteAllBytes(mine, new byte[10]);
			File.SetLastWriteTimeUtc(mine, DateTime.UtcNow.AddDays(-20));
			File.AppendAllText(Path.Combine(folder, "list.txt"), "../" + Path.GetFileName(folder) + " 10\n\n??? x\n");

			// Three quarters of 100 KB stay, and those that somebody used.
			for (int k = 0; k < 10; k++)
			{
				if (k == 3)
				{
					File.SetLastWriteTimeUtc(first, DateTime.UtcNow.AddDays(-9));
					Check.Same("2 1+0", Start(JsCache.InFolder(folder, "1"), code)); // used today
				}

				Start(JsCache.InFolder(folder, "1", 100000), big + k);
				string last = Files(folder).OrderBy(File.GetLastWriteTimeUtc).Last();
				File.SetLastWriteTimeUtc(last, DateTime.UtcNow.AddHours(k - 20));
				Check.That(Files(folder).Sum(f => new FileInfo(f).Length) <= 100000, "too much");
			}

			Check.That(File.Exists(mine), "a file that is not of the cache");
			File.Delete(mine);
			Check.That(File.Exists(first), "the one that is used");
			Check.That(Files(folder).Length < 6, Files(folder).Length + " files");
		}
		finally
		{
			if (Directory.Exists(folder))
				Directory.Delete(folder, true);
		}
	}

	static string[] Files(string folder) { return Directory.Exists(folder) ? Directory.GetFiles(folder, "*.jsbc") : new string[0]; }

	static void CacheWithAKey()
	{
		var kept = new Kept();
		string code = s_Filler + "'mine'";
		byte[] key = { 1, 2, 3 };
		Check.Same("mine 0+1", Start(kept.Cache().WithKey(key), code));
		Check.Same("mine 1+0", Start(kept.Cache().WithKey(key), code));
		string name = kept.Files.Keys.Single();
		byte[] good = kept.Files[name];

		// Without the key, or with another one, nobody writes a file that the game takes.
		kept.Files.Clear();
		Check.Same("mine 0+1", Start(kept.Cache(), code));
		Check.Same("mine 0+1", Start(kept.Cache().WithKey(key), code));
		Check.Same("mine 0+1", Start(kept.Cache().WithKey(new byte[] { 1, 2, 4 }), code));
		// Nor is a good one good under another name: here that of the next build, with the same text.
		kept.Files.Clear();
		Check.Same("mine 0+1", Start(kept.Cache("2").WithKey(key), code));
		kept.Files[kept.Files.Keys.Single()] = good;
		Check.Same("mine 0+1", Start(kept.Cache("2").WithKey(key), code));
		kept.Files[name] = new byte[5];
		Check.Same("mine 0+1", Start(kept.Cache().WithKey(key), code));
	}

	static void CacheOfManyThreads()
	{
		var kept = new Kept();
		JsCache cache = kept.Cache();
		var wrong = new List<string>();
		var all = Enumerable.Range(0, 4).Select(t => new Thread(() =>
		{
			for (int k = 0; k < 100; k++)
				using (var engine = new Engine(new EngineOptions { Cache = cache }))
				{
					double got = engine.Run(s_Filler + "const a = " + k % 20 + "; class A { #x = a; get() { return this.#x; } } new A().get()").AsNumber();
					engine.Tick();

					if (got != k % 20)
						lock (wrong)
							wrong.Add(got + " and not " + k % 20);
				}
		})).ToArray();

		foreach (Thread t in all)
			t.Start();

		foreach (Thread t in all)
			t.Join();

		cache.Write();
		Check.Same("", string.Join(", ", wrong));
		Check.That(cache.LastError == null && cache.Loaded + cache.Compiled == 400, cache.LastError + " " + cache.Loaded + " " + cache.Compiled);
	}
}
