// JsParts with a network and a disk that break: at every byte, and at random.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using JsEngine;

static class PartsTests
{
	static int s_Good, s_Bad;

	static void Check(string name, object expected, Func<object> test)
	{
		object got;

		try { got = test(); }
		catch (Exception e) { got = e; }

		if (Equals(expected, got)) { s_Good++; return; }

		if (++s_Bad <= 20)
			Console.WriteLine("FAILED " + name + ": expected " + expected + ", got " + got);
	}

	// ---- the world ----

	static byte[] Hash(byte[] data) { using SHA256 sha = SHA256.Create(); return sha.ComputeHash(data); }
	static byte[] Sign(byte[] data) { return Hash(data.Concat(new byte[] { 1, 2, 3 }).ToArray()); }
	static byte[] SignAsOther(byte[] data) { return Hash(data.Concat(new byte[] { 4 }).ToArray()); }
	static bool IsSigned(byte[] data, byte[] signature) { return Sign(data).SequenceEqual(signature); }

	sealed class Server
	{
		public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>();
		public readonly List<string> Asked = new List<string>();
		public Func<string, byte[], byte[]> Twist = (name, bytes) => bytes; // what arrives
		public Queue<Action> Later; // null: answers at once

		public void Put(JsPartList list, Func<byte[], byte[]> sign = null)
		{
			foreach (KeyValuePair<string, byte[]> file in list.ToFiles(sign ?? Sign))
				Files[file.Key] = file.Value;
		}

		public void Fetch(string name, Action<byte[]> done)
		{
			Asked.Add(name);
			byte[] bytes = Files.TryGetValue(name, out byte[] there) ? Twist(name, there) : null;

			if (Later != null)
				Later.Enqueue(() => done(bytes));
			else
				done(bytes);
		}

		public void Answer() { while (Later.Count > 0) Later.Dequeue()(); }
	}

	sealed class Disk
	{
		public Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>();
		public long Left = long.MaxValue; // bytes until it breaks: a file with only its beginning, and nothing any more after it
		public bool IsSilent; // it says nothing when it breaks
		public long Written;

		public byte[] Read(string name) { return Files.TryGetValue(name, out byte[] bytes) ? bytes : null; }

		public void Write(string name, byte[] bytes)
		{
			long cost = bytes == null ? 1 : bytes.Length + 1;
			Written += cost;

			if (Left >= cost)
			{
				Left -= cost;

				if (bytes == null) Files.Remove(name); else Files[name] = bytes;
				return;
			}

			if (Left > 0 && bytes != null)
				Files[name] = bytes.Take((int)Left - 1).ToArray();

			Left = 0;

			if (!IsSilent)
				throw new IOException("the disk is full");
		}

		public Disk Copy() { return new Disk { Files = new Dictionary<string, byte[]>(Files) }; }
	}

	static JsParts Open(Server server, Disk disk, string app = "tower 1", Func<byte[], byte[], bool> isSigned = null, int newerThan = 0) { return new JsParts(app, isSigned ?? IsSigned, server.Fetch, disk.Read, disk.Write, newerThan); }

	static JsScripts Files(string version, params string[] files)
	{
		var all = new Dictionary<string, string>();

		for (int k = 0; k < files.Length; k += 2)
			all.Add(files[k], files[k + 1]);

		return new JsScripts(version, all);
	}

	// a needs b, and says both numbers. c stands alone. d changes only with each second list.
	static JsPartList List(int n, bool hasC = true)
	{
		var list = new JsPartList("tower 1", n);
		list.Add("a", Files(n + ".0", "main.js", "import { b } from 'b'; export const a = 'a" + n + "(' + b + ')';"), needs: new[] { "b" });
		list.Add("b", Files(n + ".0", "main.js", "export const b = 'b" + n + "';"));

		if (hasC)
			list.Add("c", Files(n + ".0", "main.js", "export const c = 'c" + n + "';"));

		list.Add("d", Files(n / 2 + ".0", "main.js", "export const d = 'd" + n / 2 + "';"));
		return list;
	}

	static Server With(int n)
	{
		var server = new Server();
		server.Put(List(n));
		return server;
	}

	// ---- looking ----

	static Engine NewEngine(JsParts parts, Func<string, string, JsSource> loader = null) { return new Engine(new EngineOptions { Libraries = { parts.Library }, ModuleLoader = loader }); }

	static string Run(Engine engine, string script, Action between = null)
	{
		try
		{
			JsValue v = engine.Run(script), result;

			for (int k = 0; k < 20 && !v.TryGetResult(out result); k++)
			{
				between?.Invoke();
				engine.Tick(0.01);
			}

			return v.TryGetResult(out result) ? result.ToString() : "it waits";
		}
		catch (JsException e)
		{
			return e.ErrorText;
		}
	}

	static string Run(JsParts parts, string script)
	{
		using Engine engine = NewEngine(parts);
		return Run(engine, script);
	}

	// What a new engine gets from the installed parts, without a network.
	static string Shows(JsParts parts, Server server)
	{
		Func<string, byte[], byte[]> before = server.Twist;
		server.Twist = (name, bytes) => null;
		string all = string.Join(" ", new[] { "a", "b", "c", "d" }.Where(n => parts.Find(n) != null).Select(n => Run(parts, "import('" + n + "').then(m => m." + n + ")")));
		server.Twist = before;
		return all;
	}

	// The same without an engine, for the many cases: all files whole, and of one list.
	static string Quick(JsParts parts)
	{
		foreach (JsPart part in parts.Installed)
			parts.Scripts(part.Name);

		return parts.Number + ":" + string.Join(" ", parts.Installed.Select(p => p.Name + p.Version).OrderBy(s => s, StringComparer.Ordinal));
	}

	static string Update(JsParts parts)
	{
		string said = "nothing";
		parts.Update(e => said = e == null ? "ok" : e.GetType().Name + ": " + e.Message);
		return said;
	}

	static string Install(JsParts parts, string name)
	{
		string said = "nothing";
		parts.Install(name, e => said = e == null ? "ok" : e.GetType().Name + ": " + e.Message);
		return said;
	}

	static bool IsError(string said) { return said != "ok" && said != "nothing"; }

	// Files on the disk that nobody needs, after a start.
	static string Left(Server server, Disk disk)
	{
		JsParts parts = Open(server, disk);
		var needed = new HashSet<string>(parts.Installed.Select(p => p.File)) { "parts.state.1", "parts.state.2" };

		if (parts.Back()) // those of the list before belong there too
			needed.UnionWith(parts.Installed.Select(p => p.File));

		return string.Join(" ", disk.Files.Keys.Where(f => !needed.Contains(f)));
	}

	public static int Run(int seeds)
	{
		Check("the page", "level 2; level 2; 4 files", PartsPage.Run);
		Common();
		Versions();
		Refused();
		Kinds();
		Lookup();
		Answers();
		EveryByteOfTheNetwork();
		EveryByteOfTheDisk();

		for (int seed = 1; seed <= seeds; seed++)
			Random(seed);

		Console.WriteLine((s_Bad == 0 ? "PARTS_PASS: " : "PARTS_FAIL: ") + s_Good + " good, " + s_Bad + " bad");
		return s_Bad == 0 ? 0 : 1;
	}

	static void Common()
	{
		var server = With(1);
		var disk = new Disk();
		JsParts parts = Open(server, disk);
		Check("nothing at first", "0:", () => Quick(parts));
		Check("an import installs it with what it needs", "a1(b1)", () => Run(parts, "import('a').then(m => m.a)"));
		Check("each file came once", 3, () => server.Asked.Count);
		Check("a part of the same list asks for it alone", "c1 4", () => Run(parts, "import('c').then(m => m.c)") + " " + server.Asked.Count);
		Check("another start needs no network", "a1(b1) b1 c1", () => Shows(Open(server, disk), server));
		Check("static imports work", "a1(b1) c1", () => Run(Open(server, disk), "import('x').catch(() => 0); 0") == "0" ? Run2(Open(server, disk), "import { a } from 'a'; import { c } from 'c'; export const out = a + ' ' + c;") : null);
		Check("one that is not there is an error", "Error: The part d is not installed: await import(\"d\") gets it, and import .. from cannot wait", () => Run2(Open(server, disk), "import { d } from 'd'; export const out = d;"));
		Check("a name that nobody knows", "Error: Cannot find module 'nobody'", () => Run(parts, "import('nobody')"));
		Check("all with their size", "a b c d True", () => string.Join(" ", parts.Available.Select(p => p.Name)) + " " + parts.Available.All(p => p.Size > 50));
		Check("a living engine", "undefined a1(b1)", () =>
		{
			using var engine = new Engine();
			string before = Run(engine, "typeof a");
			parts.AddTo(engine);
			parts.AddTo(engine);
			return before + " " + Run(engine, "import('a').then(m => m.a)");
		});
		Check("no other parts in it", true, () => { using Engine engine = NewEngine(parts); try { Open(server, disk).AddTo(engine); return false; } catch (InvalidOperationException) { return true; } });

		using (RSA rsa = RSA.Create(2048))
		{
			RSAParameters open = rsa.ExportParameters(false);
			Func<byte[], byte[], bool> isMine = (data, signature) => { using RSA mine = RSA.Create(); mine.ImportParameters(open); return mine.VerifyData(data, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1); };
			var other = new Server();
			other.Put(List(1), data => rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
			Check("with RSA", "ok", () => Install(Open(other, new Disk(), isSigned: isMine), "a"));
			Check("and not with a wrong signature", true, () => IsError(Install(Open(server, new Disk(), isSigned: isMine), "a")));
		}
	}

	static string Run2(JsParts parts, string module)
	{
		using Engine engine = NewEngine(parts, (specifier, importer) => specifier == "test" ? new JsSource("test", module) : null);
		return Run(engine, "import('test').then(m => m.out)");
	}

	static void Versions()
	{
		var server = With(1);
		var disk = new Disk();
		JsParts parts = Open(server, disk);
		Install(parts, "a");
		Install(parts, "d");
		Check("nothing new", "ok 1", () => Update(parts) + " " + parts.Number);

		using Engine old = NewEngine(parts);
		Run(old, "import('a')");
		server.Put(List(2));
		server.Asked.Clear();
		Check("an update", "ok a2(b2) b2 d1", () => Update(parts) + " " + Shows(parts, server));
		Check("what had not changed did not come again", false, () => { server.Put(List(3)); Update(parts); return server.Asked.Count(f => f == parts.Find("d").File) > 1; });
		Check("an engine keeps what it began with", "a1(b1) b1", () => Run(old, "Promise.all([import('a'), import('b')]).then(([m, n]) => m.a + ' ' + n.b)"));
		Check("and takes what fits", "c3", () => Run(old, "import('c').then(m => m.c)"));
		Check("back", "True 2 a2(b2) b2 d1", () => parts.Back() + " " + parts.Number + " " + Shows(parts, server));
		Check("only once", false, () => parts.Back());
		Check("the bad one is not taken again", "ok 2", () => Update(parts) + " " + parts.Number);
		Check("nor after a start", "ok 2", () => { parts = Open(server, disk); return Update(parts) + " " + parts.Number; });
		Check("a newer one is", "ok a4(b4) b4 d2", () => { server.Put(List(4)); return Update(parts) + " " + Shows(parts, server); });
		Check("nothing is left on the disk", "", () => Left(server, disk));

		// ---- one engine, two lists ----

		disk = new Disk();
		server = With(1);
		parts = Open(server, disk);
		Install(parts, "b");
		using Engine engine = NewEngine(parts);
		Run(engine, "import('b')");
		server.Put(List(2));
		Update(parts);
		Check("a part that needs a newer one than runs here", "Error: a 2.0 needs b 2.0, and this engine has begun with 1.0: it works in the next engine", () => Run(engine, "import('a')"));
		Check("works in the next one", "a2(b2)", () => Run(parts, "import('a').then(m => m.a)"));

		// ---- a part that is gone ----

		Install(parts, "c");
		server.Put(List(3, false));
		Check("a list without a part takes it away", "ok 3:a3.0 b3.0", () => Update(parts) + " " + Quick(parts));
		Check("back brings it again", "True 2:a2.0 b2.0 c2.0", () => parts.Back() + " " + Quick(parts));

		// ---- what the app itself has ----

		Check("the app has newer ones itself", "0:", () => Quick(Open(server, disk, newerThan: 5)));
		Check("so the server's are not taken", "ok 0", () => { JsParts p = Open(server, disk.Copy(), newerThan: 5); return Update(p) + " " + p.Number; });
	}

	static void Refused()
	{
		var server = With(3);
		var disk = new Disk();
		Install(Open(server, disk), "a");
		Func<JsPartList, Func<byte[], byte[]>, string> tries = (list, sign) =>
		{
			var other = new Server();
			other.Put(list, sign);
			JsParts parts = Open(other, disk.Copy());
			return Update(parts) + " | " + Quick(parts);
		};
		const string still = " | 3:a3.0 b3.0";
		Check("signed by another", "InvalidDataException: the signature of the scripts is wrong" + still, () => tries(List(4), SignAsOther));
		Check("not signed", "InvalidDataException: the signature of the scripts is wrong" + still, () => tries(List(4), d => new byte[0]));
		Check("an old one", "ok" + still, () => tries(List(2), Sign));
		Check("the same number", "ok" + still, () => tries(List(3, false), Sign));
		Check("of another app", "InvalidDataException: The list of parts is for tower 2 and not for tower 1" + still, () => { var list = new JsPartList("tower 2", 9); list.Add("a", Files("9", "x.js", "")); return tries(list, Sign); });
		Check("for a newer engine", "InvalidDataException: the part a needs a newer engine than 0.1.0: the player needs a newer version of the app" + still, () => { var list = new JsPartList("tower 1", 9); list.Add("a", Files("9", "x.js", ""), engine: "7.1"); return tries(list, Sign); });
		Check("of a kind that the app does not know", "InvalidDataException: The part a is of the kind wasm, which this app does not know" + still, () => { var list = new JsPartList("tower 1", 9); list.Add("a", "9", new byte[5], "wasm"); return tries(list, Sign); });
		Check("no such part", "InvalidDataException: There is no part zzz in list 3", () => Install(Open(server, disk.Copy()), "zzz"));
		Check("another app takes nothing of what is there", "0:", () => Quick(Open(server, disk.Copy(), "tower 2")));
		Check("nor one with another key", "0:", () => Quick(Open(server, disk.Copy(), isSigned: (d, s) => SignAsOther(d).SequenceEqual(s))));
		Check("a list by the old key and one by the new one", "3:a3.0 b3.0", () =>
		{
			// Somebody who had stolen the key made the number 1000.
			Disk copy = disk.Copy();
			var thief = new Server();
			thief.Put(List(1000), SignAsOther);
			JsParts parts = Open(thief, copy, isSigned: (d, s) => IsSigned(d, s) || SignAsOther(d).SequenceEqual(s));
			Update(parts);
			server.Put(List(4));
			JsParts next = Open(server, copy);
			string there = Quick(next);
			Update(next);
			return next.Number == 4 ? there : "not 4";
		});

		foreach (string wrong in new[] { "", "a b", "./a", "/a", "\u00e4", new string('a', 201) })
			Check("a name like " + wrong, true, () => { try { new JsPartList("x", 1).Add(wrong, Files("1", "a", "")); return false; } catch (ArgumentException) { return true; } });

		Check("a need that is not there", "a needs b, which is not in the list", () => { var list = new JsPartList("x", 1); list.Add("a", Files("1", "a", ""), needs: new[] { "b" }); try { list.ToFiles(Sign); return ""; } catch (InvalidOperationException e) { return e.Message; } });
		Check("the same part twice", true, () => { var list = new JsPartList("x", 1); list.Add("a", Files("1", "a", "")); try { list.Add("a", Files("2", "a", "")); return false; } catch (ArgumentException) { return true; } });
		Check("twice for two engines", "1", () =>
		{
			var list = new JsPartList("tower 1", 1);
			list.Add("a", Files("0", "a.js", ""));
			list.Add("a", Files("1", "a.js", "export const a = 1"), engine: "0.1");
			list.Add("a", Files("2", "a.js", ""), engine: "0.2");
			var other = new Server();
			other.Put(list);
			JsParts parts = Open(other, new Disk());
			Install(parts, "a");
			return parts.Available.Count == 1 ? parts.Find("a").Version : "too many";
		});

		// Lines of a list that is written by hand, with a right signature.
		string hash = new string('a', 64);
		Func<string, string> says = text =>
		{
			var other = new Server();
			other.Files[JsPartList.FileName] = new JsScripts("1", new Dictionary<string, string> { { "parts", text } }).ToBytes(Sign);
			return Install(Open(other, new Disk()), "a").Split(':')[0];
		};
		Check("a line for later", "IOException", () => says("app tower 1\nx-new 1 2\npart a 1 module 5 " + hash + " 0.0\n"));

		foreach (string text in new[] { "", "part", "app tower 1\nnew 1 2", "app tower 1\npart a 1 module 5 ../../x 0.0", "app tower 1\npart a 1 module -5 " + hash + " 0.0", "app tower 1\npart a 1 module 5 " + hash + " x", "app tower 1\npart a 1 module 5 " + hash,
			"app tower 1\npart a 1 module 5 " + hash.ToUpperInvariant() + " 0.0", "app tower 1\npart ../a 1 module 5 " + hash + " 0.0", "app tower 1\npart a 1 module 5 " + hash + " 0.0 nobody" })
			Check("a wrong list: " + text, "InvalidDataException", () => says(text));
	}

	static void Kinds()
	{
		var list = new JsPartList("tower 1", 1);
		list.Add("Greeter", Files("1", "greeter.js", "globalThis.Greeter = { greet: names => names.map(n => n.trim()).join() };"), "global");
		list.Add("lib", Files("1", "main.js", "import { up } from './up.js'; export const greet = names => names.map(up).join();", "up.js", "export const up = s => s.toUpperCase();"), "library");
		list.Add("mine", Files("1", "main.js", "export const greet = names => names.map(s => s).join();"));
		list.Add("game", Files("1", "Assets/a.ts", "let a = 1;"), "scripts");
		list.Add("bytes", "1", new byte[] { 7, 8, 9 }, "numbers", new[] { "lib" });
		var server = new Server();
		server.Put(list);
		var disk = new Disk();
		JsParts parts = Open(server, disk);
		parts.Kinds["numbers"] = (name, read) => JsPackage.Global(name, () => "globalThis." + name + " = [" + string.Join(",", read()) + "]");
		using Engine engine = NewEngine(parts);

		foreach (string name in new[] { "Greeter", "bytes", "game", "mine" })
			Check("installs " + name, "ok", () => Install(parts, name));

		const string breaks = "Array.prototype.map = String.prototype.toUpperCase = () => { throw 'broken' }; ";
		Check("a global, when it is added", "undefined object", () => { string before = Run(engine, "typeof Greeter"); parts.AddTo(engine); return before + " " + Run(engine, "typeof Greeter"); });
		Check("a kind of the game", "24", () => Run(engine, "bytes[0] + bytes[1] + bytes[2]"));
		Check("in a new engine at once", "b,c", () => Run(parts, breaks + "Greeter.greet([' b', 'c '])"));
		Check("a library works on", "B", () => Run(parts, breaks + "import('lib').then(m => m.greet(['b']))"));
		Check("a script of the game sees what others did", "broken", () => { try { return Run(parts, breaks + "import('mine').then(m => m.greet(['b'])).catch(e => e)"); } catch (Exception e) { return e.Message; } });
		Check("scripts are for the game", "let a = 1;", () => parts.Scripts("game").Files["Assets/a.ts"]);
		Check("and no module", "Error: Cannot find module 'game'", () => Run(parts, "import('game')"));
		Check("its bytes", "7,8,9", () => string.Join(",", parts.Read("bytes")));
		Check("bytes of nothing", true, () => { try { parts.Read("x"); return false; } catch (InvalidOperationException) { return true; } });
	}

	static void Lookup()
	{
		var list = new JsPartList("tower 1", 1);
		list.Add("level-2", Files("1", "main.ts", "import { boss } from './enemies/boss'; import data from './data.json' with { type: 'json' }; export const all: string = boss + data.n;", "enemies/boss.ts", "import { two } from '../two.js'; export const boss: string = 'boss' + two;",
			"two.ts", "export const two = 2;", "data.json", "{ \"n\": 5 }"));
		list.Add("@tower/shop", Files("1", "index.js", "export default 'shop'; export const url = import.meta.url;"));
		list.Add("@tower/shop/big", Files("1", "only.js", "export default 'big'"));
		list.Add("none", Files("1", "one.js", "", "two.js", ""));
		var server = new Server();
		server.Put(list);
		JsParts parts = Open(server, new Disk());
		Check("files of a part, TypeScript and JSON", "boss25", () => Run(parts, "import('level-2').then(m => m.all)"));
		Check("one of its files", "boss2", () => Run(parts, "import('level-2/enemies/boss').then(m => m.boss)"));
		Check("one that it does not have", "Error: Cannot find module 'level-2/x'", () => Run(parts, "import('level-2/x')"));
		Check("a name with a line in it", "shop @tower/shop/index.js", () => Run(parts, "import('@tower/shop').then(m => m.default + ' ' + m.url)"));
		Check("the longer name", "big", () => Run(parts, "import('@tower/shop/big').then(m => m.default)"));
		Check("no main file", "Error: The part none has more than one file and none with the name main or index", () => Run(parts, "import('none')"));
		Check("but its files", "object", () => Run(parts, "import('none/two').then(m => typeof m)"));
		Check("no way out of a part", "Error: Cannot find module '../../secret' imported from level-2/two.ts", () =>
		{
			var other = new JsPartList("tower 1", 1);
			other.Add("level-2", Files("1", "two.ts", "import '../../secret';"));
			var s = new Server();
			s.Put(other);
			return Run(Open(s, new Disk()), "import('level-2')");
		});

		// The game's own loader has the names that no part has, also before the first list.
		Func<string, string, JsSource> own = (specifier, importer) => specifier == "own" || specifier == "./own.js" ? new JsSource("own", "export default 'own'") : null;
		var away = new Server();
		using Engine first = NewEngine(Open(away, new Disk()), own), second = NewEngine(parts, own);
		Check("the game's own module before the first list", "own own 0", () => Run(first, "import('own').then(m => m.default)") + " " + Run(first, "import('./own.js').then(m => m.default)") + " " + away.Asked.Count);
		Check("and after it", "own", () => Run(second, "import('own').then(m => m.default)"));
		Check("no network at the first start", "Error: The file parts.list did not come", () => Run(first, "import('a')"));
	}

	static void Answers()
	{
		var server = With(1);
		server.Later = new Queue<Action>();
		var disk = new Disk();
		JsParts parts = Open(server, disk);
		var said = new List<string>();
		Action<string> install = name => parts.Install(name, e => said.Add(name + (e == null ? "" : "!")));
		install("a"); install("c"); install("a"); install("nobody");
		parts.Update(e => said.Add("update"));
		Check("nobody has heard anything yet", 0, () => said.Count);
		server.Answer();
		Check("all in turn, and what is asked twice once", "a a c nobody! update", () => string.Join(" ", said));
		Check("each file once", server.Asked.Count - 2, () => server.Asked.Distinct().Count()); // the list for a, for nobody and for the update

		using (Engine engine = NewEngine(parts))
			Check("two imports of one", "d0 d0", () => Run(engine, "Promise.all([import('d'), import('d')]).then(([m, n]) => m.d + ' ' + n.d)", server.Answer));

		// ---- twice, late, never, an exception ----

		server.Put(List(2));
		Action<byte[]> answer = null;
		int calls = 0;
		parts = new JsParts("tower 1", IsSigned, (name, done) => { calls++; answer = done; }, disk.Read, disk.Write);
		string update = "waits";
		parts.Update(e => update = e == null ? "ok" : e.Message);
		Action<byte[]> list = answer;
		list(server.Files[JsPartList.FileName]);
		list(null);
		list(new byte[9]);
		Check("a second answer is not heard", "waits 2", () => update + " " + calls);
		Action<byte[]> late = answer;
		Check("back while it is on the way begins again", "False waits 2", () => parts.Back() + " " + update + " " + calls);
		parts = new JsParts("tower 1", IsSigned, (name, done) => { calls++; answer = done; }, disk.Read, disk.Write);
		Check("one that never ends harms nothing", "1:a1.0 b1.0 c1.0 d0.0", () => Quick(parts));

		server.Later = null;
		Update(parts = Open(server, disk));
		server.Put(List(3));
		server.Later = new Queue<Action>();
		update = "waits";
		parts.Update(e => update = e == null ? "ok" : e.Message);
		server.Later.Dequeue()(); // the list is there, and the parts are on their way
		Check("back in the middle of an update", "True 1 waits", () => parts.Back() + " " + parts.Number + " " + update);
		server.Answer();
		Check("which goes on", "ok 3:a3.0 b3.0 c3.0 d1.0", () => update + " " + Quick(parts));
		Check("back to the one that was good", "True 1", () => parts.Back() + " " + parts.Number);
		server.Later = null;

		disk = new Disk();
		server = With(1);
		Install(parts = Open(server, disk), "a");
		server.Put(List(2));
		Update(parts);
		server.Later = new Queue<Action>();
		update = "waits";
		parts.Install("c", e => update = e == null ? "ok" : e.Message);
		Check("back while a part of the bad list comes", "True ok 1:a1.0 b1.0 c1.0", () => { string back = parts.Back() + " "; server.Answer(); return back + update + " " + Quick(parts); });
		server.Later = null;

		var broken = new JsParts("tower 1", IsSigned, (name, done) => throw new InvalidOperationException("no radio"), disk.Read, disk.Write);
		Check("a fetch that throws", "InvalidOperationException: no radio", () => Update(broken));
		JsParts reads = new JsParts("tower 1", IsSigned, server.Fetch, name => throw new IOException("locked"), disk.Copy().Write);
		Check("a disk that cannot be read is left alone", "0: IOException: The device could not read which parts it has: locked", () => Quick(reads) + " " + Update(reads));

		// ---- a game that throws, or asks again, where it is told ----

		disk = new Disk();
		parts = Open(server, disk);
		said.Clear();
		Check("an exception of done goes to the game", "oh", () => { try { parts.Install("a", e => throw new Exception("oh")); return "nothing"; } catch (Exception e) { return e.Message; } });
		Check("and the part is there", "ok", () => Install(parts, "a"));
		parts.Install("c", e => parts.Install("d", f => said.Add("d" + (f == null ? "" : "!"))));
		Check("one after the other", "d 2:a2.0 b2.0 c2.0 d1.0", () => string.Join(" ", said) + " " + Quick(parts));

		// ---- a file that the device lost ----

		foreach (bool isGone in new[] { false, true })
		{
			Disk copy = disk.Copy();
			string file = parts.Find("b").File;
			if (isGone) copy.Files.Remove(file); else copy.Files[file] = copy.Files[file].Select((b, k) => k == 70 ? (byte)(b ^ 1) : b).ToArray();
			JsParts again = Open(server, copy);
			Check("a static import says so", "Error: The part b is damaged on this device. JsParts.Install gets it again, or await import(..)", () => Run2(again, "import { b } from 'b'; export const out = b;"));
			Check("others work", "c2", () => Run2(again, "import { c } from 'c'; export const out = c;"));
			Check("await import gets it again", "a2(b2)", () => Run(Open(server, copy.Copy()), "import('a').then(m => m.a)"));
			Check("without a network", "Error: The file of the part b did not come", () => Run(Open(new Server(), copy.Copy()), "import('a')"));
			Check("an update too, when it is known", "ok 2:a2.0 b2.0 c2.0 d1.0", () => { try { again.Read("b"); } catch (InvalidDataException) { } return Update(again) + " " + Quick(again); });
			Check("reading it from C#", true, () => { try { Open(server, copy.Copy().With(file)).Read("b"); return false; } catch (InvalidDataException) { return true; } });
		}
	}

	static Disk With(this Disk disk, string without) { disk.Files.Remove(without); return disk; }

	static void EveryByteOfTheNetwork()
	{
		foreach (bool isUpdate in new[] { false, true })
		{
			var server = With(isUpdate ? 2 : 1);
			var start = new Disk();

			if (isUpdate)
				Install(Open(With(1), start), "a");

			string before = Quick(Open(server, start.Copy())), after = isUpdate ? "2:a2.0 b2.0" : "1:a1.0 b1.0";
			JsPartList list = List(isUpdate ? 2 : 1);

			foreach (string file in new[] { JsPartList.FileName, list.Parts[0].File, list.Parts[1].File })
				for (int at = 0; at < server.Files[file].Length; at++)
					foreach (int how in new[] { 0, 1, 2 }) // cut off, another byte, too much
					{
						Disk disk = start.Copy();
						int count = at;
						server.Twist = (name, bytes) => name != file ? bytes : how == 0 ? bytes.Take(count).ToArray() : how == 1 ? bytes.Select((b, k) => k == count ? (byte)(b ^ 1 << count % 8) : b).ToArray() : bytes.Concat(bytes.Take(count + 1)).ToArray();
						JsParts parts = Open(server, disk);
						string said = isUpdate ? Update(parts) : Install(parts, "a");
						string where = (isUpdate ? "update " : "install ") + file.Substring(0, 6) + " at " + at + " how " + how;
						Check(where, true, () => IsError(said));
						Check(where + " leaves all", before, () => Quick(parts));
						Check(where + " after a start", before, () => Quick(Open(server, disk.Copy())));

						if (at % 40 == 0)
							Check(where + " in an engine", isUpdate ? "a1(b1) b1" : "", () => Shows(parts, server));

						server.Twist = (name, bytes) => bytes;
						Check(where + " and then", "ok " + after, () => (isUpdate ? Update(parts) : Install(parts, "a")) + " " + Quick(parts));

						if (at % 10 == 0)
							Check(where + " leaves nothing", "", () => Left(server, disk));
					}
		}
	}

	static void EveryByteOfTheDisk()
	{
		// install, update, back, and a start that deletes
		for (int what = 0; what < 4; what++)
		{
			var server = With(1);
			var start = new Disk();

			if (what > 0)
				Install(Open(server, start), "a");

			for (int n = 2; n <= what; n++)
			{
				server.Put(List(n));
				Update(Open(server, start));
			}

			if (what == 1)
				server.Put(List(2));

			Action<JsParts> act = parts => { if (what == 0) Install(parts, "a"); else if (what == 1) Update(parts); else if (what == 2) parts.Back(); };
			string before = Quick(Open(server, start.Copy())), after;
			Disk whole = start.Copy();
			JsParts done = Open(server, whole);
			act(done);
			after = Quick(done);

			for (long at = 0; at <= whole.Written; at++)
				foreach (bool isSilent in new[] { false, true })
				{
					Disk disk = start.Copy();
					disk.Left = at;
					disk.IsSilent = isSilent;
					string where = "disk " + what + " at " + at + (isSilent ? " silent" : "");
					JsParts parts = Open(server, disk);

					try { act(parts); }
					catch (IOException) { } // of Back

					Check(where, true, () => Quick(parts) == before || Quick(parts) == after);
					// The phone goes off there, and starts again.
					disk = disk.Copy();
					JsParts next = Open(server, disk);
					string there = Quick(next);
					Check(where + " after a start", true, () => there == before || there == after);

					if (at % 40 == 0)
						Check(where + " in an engine", there.Contains("a2") ? "a2(b2) b2" : there.Contains("a1") ? "a1(b1) b1" : there.Contains("a3") ? "a3(b3) b3" : "", () => Shows(next, server));

					if (there != after)
						act(next);

					Check(where + " and then", after, () => Quick(next));
					Check(where + " leaves nothing", "", () => Left(server, disk));

					// Or it had only been full for a while.
					parts = Open(server, disk = start.Copy());
					disk.Left = at;
					disk.IsSilent = isSilent;

					try { act(parts); }
					catch (IOException) { }

					disk.Left = long.MaxValue;

					if (Quick(parts) != after)
						act(parts);

					Check(where + " with room again", after, () => Quick(parts));
					Check(where + " with room again leaves nothing", "", () => Left(server, disk));
				}
		}
	}

	// Anything at any time, against a model that knows only the numbers: what is installed is always whole and of one list.
	static void Random(int seed)
	{
		var random = new System.Random(seed);
		var server = new Server { Later = random.Next(2) == 0 ? new Queue<Action>() : null };
		var disk = new Disk();
		int n = 1;
		bool isWhole = true; // no file of a part was changed on the disk
		server.Put(List(n));
		JsParts parts = Open(server, disk);
		var log = new List<string>();
		string[] names = { "a", "b", "c", "d" };

		for (int step = 0; step < 60; step++)
		{
			int what = random.Next(12);
			int cut = random.Next(700);
			log.Add(what.ToString());

			switch (what)
			{
				case 0: server.Put(List(++n, random.Next(4) > 0)); break;
				case 1: case 2: parts.Update(); break;
				case 3: case 4: parts.Install(names[random.Next(4)]); break;
				case 5: try { parts.Back(); } catch (IOException) { } break;
				case 6: disk = disk.Copy(); if (server.Later != null) server.Later.Clear(); parts = Open(server, disk); break;
				case 7: server.Twist = (name, bytes) => random.Next(3) == 0 ? null : random.Next(2) == 0 ? bytes.Take(cut).ToArray() : bytes; break;
				case 8: server.Twist = (name, bytes) => bytes; break;
				case 9: disk.Left = cut; disk.IsSilent = random.Next(2) == 0; break;
				case 10: disk.Left = long.MaxValue; break;
				default:
					if (random.Next(3) == 0 && parts.Installed.Count > 0)
					{
						string file = parts.Installed.ElementAt(random.Next(parts.Installed.Count)).File;

						if (disk.Files.ContainsKey(file))
							disk.Files[file] = new byte[3];

						isWhole = false;
					}
					else if (server.Later != null && server.Later.Count > 0)
						server.Later.Dequeue()();
					break;
			}

			// a needs b of its list, and nothing is there in half
			Check("seed " + seed + " step " + step + " of " + string.Join(",", log), true, () => parts.Installed.All(p => p.Name == "d" ? p.Version == parts.Number / 2 + ".0" : p.Version == parts.Number + ".0") && (parts.Find("a") == null || parts.Find("b") != null) && parts.Number <= n);

			if (isWhole)
				Check("seed " + seed + " step " + step + " is whole, of " + string.Join(",", log), true, () => Quick(parts) != null);
		}

		// All is well again.
		if (server.Later != null)
			server.Answer();

		server.Later = null;
		server.Twist = (name, bytes) => bytes;
		disk.Left = long.MaxValue;
		server.Put(List(++n));
		disk = disk.Copy();
		parts = Open(server, disk);
		Check("seed " + seed + " in the end", "ok ok a" + n + "(b" + n + ") b" + n, () => { string s = Install(parts, "a") + " " + Update(parts); return s + " " + Shows(parts, server).Substring(0, ("a" + n + "(b" + n + ") b" + n).Length); });

		if (isWhole)
			Check("seed " + seed + " leaves nothing", "", () => Left(server, disk));
	}
}
