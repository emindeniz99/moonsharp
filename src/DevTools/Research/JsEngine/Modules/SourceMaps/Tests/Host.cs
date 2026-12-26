// The module from the side of the host: when a map is read, from where, and what a broken one does.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using JsEngine;

static class Host
{
	static int s_Good, s_Bad;

	static void Is(string name, object got, object expected)
	{
		if (Equals(expected, got))
		{
			s_Good++;
			return;
		}

		s_Bad++;
		Console.WriteLine("FAILED " + name + ":\n  expected " + expected + "\n  got      " + got);
	}

	// ---- making maps ----

	const string Digits = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";

	static void Put(StringBuilder s, int n)
	{
		n = n < 0 ? -n << 1 | 1 : n << 1;

		for (; n > 31; n >>= 5)
			s.Append(Digits[n & 31 | 32]);

		s.Append(Digits[n]);
	}

	// Each place: line and column in the code, then file, line, column and name, all from 0; file or name -1 for none.
	public static string Mappings(IEnumerable<int[]> places)
	{
		var s = new StringBuilder();
		int line = 0, column = 0, file = 0, fileLine = 0, fileColumn = 0, name = 0;
		bool isFirst = true;

		foreach (int[] p in places)
		{
			if (p[0] > line)
			{
				s.Append(';', p[0] - line);
				line = p[0];
				column = 0;
				isFirst = true;
			}

			if (!isFirst)
				s.Append(',');

			isFirst = false;
			Put(s, p[1] - column);
			column = p[1];

			if (p[2] < 0)
				continue;

			Put(s, p[2] - file); Put(s, p[3] - fileLine); Put(s, p[4] - fileColumn);
			file = p[2]; fileLine = p[3]; fileColumn = p[4];

			if (p[5] < 0)
				continue;

			Put(s, p[5] - name);
			name = p[5];
		}

		return s.ToString();
	}

	public static string Json(string mappings, string sources = "\"../src/enemy.ts\"", string names = "\"spawn\"", string more = "")
	{
		return "{\"version\":3,\"sources\":[" + sources + "],\"names\":[" + names + "],\"mappings\":\"" + mappings + "\"" + more + "}";
	}

	public static string Inline(string map) { return "\n//# sourceMappingURL=data:application/json;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(map)); }

	// The code that most tests run: "function a(b){null.x}a()", where the source has `spawn` at 10:5, the error at 11:3 and the call at 20:1.
	const string Code = "function a(b){null.x}a()";
	static readonly string s_Map = Json(Mappings(new[] { new[] { 0, 0, 0, 9, 4, -1 }, new[] { 0, 9, 0, 9, 13, 0 }, new[] { 0, 11, 0, 9, 18, -1 }, new[] { 0, 14, 0, 10, 2, -1 }, new[] { 0, 21, 0, 19, 0, 0 } }));

	static JsException Error(string code, string file = "dist/game.js", Func<string, string, JsSource> loader = null, Action<EngineOptions> change = null)
	{
		var options = new EngineOptions { Libraries = { JsSourceMaps.Library }, ModuleLoader = loader };
		change?.Invoke(options);
		using var engine = new Engine(options);

		try { engine.Run(code, file); }
		catch (JsException e) { return e; }

		throw new Exception("no error");
	}

	static string FromBytecode(JsBytecode parts)
	{
		var stream = new MemoryStream();

		using (var build = new Engine())
			build.Compile(Code + Inline(s_Map), "dist/game.js").Save(stream, parts);

		using var engine = new Engine(new EngineOptions { Libraries = { JsSourceMaps.Library } });

		try { engine.Load(stream.ToArray()).Run(); }
		catch (JsException e) { return e.ScriptStack; }

		throw new Exception("no error");
	}

	static string Place(string code, Func<string, string, JsSource> loader = null)
	{
		JsException e = Error(code, "dist/game.js", loader);
		return e.FileName + ":" + e.Line + ":" + e.Column;
	}

	public static int Run()
	{
		JsException e = Error(Code + Inline(s_Map));
		Is("the place", e.FileName + " " + e.Line + " " + e.Column, "src/enemy.ts 11 3");
		Is("the message", e.Message, "TypeError: Cannot read properties of null (reading 'x') (src/enemy.ts:11:3)");
		Is("the stack", e.ScriptStack, "TypeError: Cannot read properties of null (reading 'x')\n    at spawn (src/enemy.ts:11:3)\n    at src/enemy.ts:20:1");
		Is("without the module", Error(Code + Inline(s_Map), change: o => o.Libraries.Clear()).ScriptStack.Split('\n')[1], "    at a (dist/game.js:1:20)");
		Is("e.stack in a script", Error("function a(b){null.x}try{a()}catch(e){throw e.stack.split('\\n')[1]}" + Inline(s_Map)).ErrorText, "    at spawn (src/enemy.ts:11:3)");
		Is("a class", Error("class t{b(){null.x}}new t().b()" + Inline(Json(Mappings(new[] { new[] { 0, 0, 0, 0, 0, -1 }, new[] { 0, 6, 0, 0, 6, 0 }, new[] { 0, 7, 0, 0, 9, -1 } }), names: "\"Enemy\""))).ScriptStack.Split('\n')[1], "    at Enemy.b (src/enemy.ts:1:10)");
		Is("a name that a bundler gave back", Error("class t{static{Object.defineProperty(this,'name',{value:'Enemy'})}static b(){null.x}}t.b()").ScriptStack.Split('\n')[1], "    at Enemy.b (dist/game.js:1:83)");
		Is("a function without a name", Error("var q={};q.b=()=>{null.x};q.b()" + Inline(Json(Mappings(new[] { new[] { 0, 0, 0, 0, 0, -1 }, new[] { 0, 26, 0, 5, 0, 0 } })))).ScriptStack.Split('\n')[1], "    at spawn (src/enemy.ts:1:1)");
		Is("a limit", Place("for(;;);" + Inline(Json(Mappings(new[] { new[] { 0, 0, 0, 6, 0, -1 } }))), null, 50), "Truesrc/enemy.ts:7:1");

		// ---- who holds an object: ../../../Heap.md ----

		foreach (bool isMapped in new[] { true, false })
		{
			// The source has spawn at 10:5 and `new Enemy` in it at 11:12, and `boss = () => enemy` at 20:1.
			const string made = "class Enemy{}function a(b){return{x:new Enemy}}var c=a().x;var boss=(e=>()=>e)(a().x);c=0";
			using var counts = new Engine(isMapped ? new EngineOptions { Libraries = { JsSourceMaps.Library } } : new EngineOptions());
			counts.RecordHeap();
			counts.Run(made + Inline(Json(Mappings(new[] { new[] { 0, 0, 0, 0, 0, -1 }, new[] { 0, 13, 0, 9, 4, -1 }, new[] { 0, 23, 0, 9, 13, 0 }, new[] { 0, 36, 0, 10, 11, -1 }, new[] { 0, 46, 0, 19, 0, -1 } }))), "dist/game.js");
			Is("who holds it", counts.WhoKeeps(counts.Run("boss()")), isMapped ? "globalThis.boss -> function (anonymous) (src/enemy.ts:20) -> e = Enemy, made at spawn (src/enemy.ts:11)"
				: "globalThis.boss -> function (anonymous) (dist/game.js:1) -> e = Enemy, made at a (dist/game.js:1)");
		}

		// ---- the same script as compiled code ----

		Is("a file with the text", FromBytecode(JsBytecode.Source), "TypeError: Cannot read properties of null (reading 'x')\n    at spawn (src/enemy.ts:11:3)\n    at src/enemy.ts:20:1");
		Is("a file without it has no map", FromBytecode(JsBytecode.Places).Split('\n')[1], "    at a (dist/game.js:1:20)");
		var files = new Dictionary<string, byte[]>();
		var cache = new JsCache("1", name => files.TryGetValue(name, out byte[] bytes) ? bytes : null, (name, bytes) => files[name] = bytes);

		for (int k = 0; k < 2; k++)
		{
			Is("a kept text, start " + k, Error(Code + new string(' ', 1000) + Inline(s_Map), change: o => o.Cache = cache).ScriptStack.Split('\n')[1], "    at spawn (src/enemy.ts:11:3)");
			cache.Write();
			Is("start " + k, cache.Loaded + " " + files.Count, k + " 1");
		}

		// ---- where the map is from, and when ----

		var asked = new List<string>();
		Func<string, string, JsSource> loader = (name, from) => { asked.Add(name + " in " + from); return new JsSource("dist/game.js.map", s_Map); };
		const string Linked = Code + "\n//# sourceMappingURL=game.js.map\n";
		var engine = new Engine(new EngineOptions { Libraries = { JsSourceMaps.Library }, ModuleLoader = loader });
		engine.Run("try{" + Code + "}catch(e){this.error=e}" + "\n//# sourceMappingURL=game.js.map\n", "dist/game.js");
		Is("not at load, and not when an error is made", asked.Count, 0);
		engine.Run("error.stack");
		engine.Run("error.stack; try { null.x } catch (e) { e.stack }");
		Is("asked once", string.Join(", ", asked), "./game.js.map in dist/game.js");
		engine.Dispose();
		Is("from the loader", Place(Linked, loader), "src/enemy.ts:11:3");

		foreach (string url in new[] { "/maps/a.map", "../maps/a.map", "https://x.y/a.map", "./a.map" })
		{
			asked.Clear();
			Place(Code + "\n//# sourceMappingURL=" + url, loader);
			Is("asked for " + url, asked[0], url + " in dist/game.js");
		}

		Is("no loader", Place(Linked), "dist/game.js:1:20");
		Is("no such map", Place(Linked, (name, from) => null), "dist/game.js:1:20");
		Is("the loader fails", Place(Linked, (name, from) => throw new InvalidOperationException()), "dist/game.js:1:20");
		Engine inner = null;
		inner = new Engine(new EngineOptions { Libraries = { JsSourceMaps.Library }, ModuleLoader = (name, from) => { string text = "none"; try { inner.Run("null.y", "b.js"); } catch (JsException x) { text = x.Message; } asked.Add(text); return new JsSource(name, s_Map); } });
		asked.Clear();
		try { inner.Run(Linked, "dist/game.js"); } catch (JsException x) { asked.Add(x.FileName); }
		Is("the loader runs a script that fails", string.Join(" | ", asked), "TypeError: Cannot read properties of null (reading 'y') (b.js:1:6) | src/enemy.ts");
		inner.Dispose();

		using (var modules = new Engine(new EngineOptions { Libraries = { JsSourceMaps.Library }, ModuleLoader = (name, from) => name == "./m.js.map" ? new JsSource("lib/m.js.map", s_Map) : name == "main" ? new JsSource("main.js", "import './lib/m.js'") : new JsSource("lib/m.js", Code + "\n//# sourceMappingURL=m.js.map") }))
			try { modules.Import("main"); } catch (JsException x) { Is("a module", x.ScriptStack.Split('\n')[1], "    at spawn (src/enemy.ts:11:3)"); }

		// ---- the line in the script ----

		string data = Inline(s_Map).Substring(1);
		Is("lines after it", Place(Code + "\n" + data + "\n\n// built today\n"), "src/enemy.ts:11:3");
		Is("/*# */", Place(Code + "\n/*" + data.Substring(2) + " */\n"), "src/enemy.ts:11:3");
		Is("/*# */ with nothing between", Place(Code + "\n/*" + data.Substring(2) + "*/"), "src/enemy.ts:11:3");
		Is("not in the middle", Place(Code + "\n" + data + "\n;var z"), "dist/game.js:1:20");
		Is("not in a text", Place(Code + ";'" + data + "'"), "dist/game.js:1:20");
		Is("the last of two", Place(Code + Inline("{}") + "\n" + data), "src/enemy.ts:11:3");
		Is("nothing after it", Place(Code + "\n//# sourceMappingURL="), "dist/game.js:1:20");
		Is("as it is", Place(Code + "\n//# sourceMappingURL=data:application/json," + Uri.EscapeDataString(s_Map)), "src/enemy.ts:11:3");
		Is("as it is, in small letters and with a % that is none", Place(Code + "\n//# sourceMappingURL=data:application/json," + Uri.EscapeDataString(s_Map.Replace("enemy", "é%zz%")).Replace("%C3%A9", "%c3%a9").Replace("%25", "%")), "src/é%zz%.ts:11:3");
		Is("with a charset", Place(Code + "\n" + data.Replace("json;", "json;charset=utf-8;")), "src/enemy.ts:11:3");
		Is("no base64", Place(Code + "\n//# sourceMappingURL=data:application/json;base64,%%%"), "dist/game.js:1:20");
		Is("no comma", Place(Code + "\n//# sourceMappingURL=data:application/json"), "dist/game.js:1:20");

		// ---- what is in a map ----

		string places = Mappings(new[] { new[] { 0, 0, 0, 0, 0, -1 }, new[] { 0, 14, 0, 10, 2, -1 } });
		Is("a line before it", Place(Code + Inline(")]}'\n" + s_Map)), "src/enemy.ts:11:3");
		Is("a mark of the order of bytes", Place(Code + Inline("\uFEFF" + s_Map)), "src/enemy.ts:11:3");
		Is("a root", Place(Code + Inline(Json(places, "\"enemy.ts\"", more: ",\"sourceRoot\":\"/game/src\""))), "/game/src/enemy.ts:11:3");
		Is("a root with a slash", Place(Code + Inline(Json(places, "\"enemy.ts\"", more: ",\"sourceRoot\":\"../src/\""))), "src/enemy.ts:11:3");
		Is("webpack", Place(Code + Inline(Json(places, "\"webpack://game/./src/enemy.ts\""))), "src/enemy.ts:11:3");
		Is("a file of the disk", Place(Code + Inline(Json(places, "\"file:///C:/my%20game/enemy.ts\""))), "C:/my game/enemy.ts:11:3");
		Is("a file of the disk of Linux", Place(Code + Inline(Json(places, "\"file:///home/enemy.ts\""))), "/home/enemy.ts:11:3");
		Is("above the top", Place(Code + Inline(Json(places, "\"../../../src/enemy.ts\""))), "../../src/enemy.ts:11:3");
		Is("letters with a backslash", Place(Code + Inline(Json(places.Replace("/", "\\/"), "\"\\u00e9\\n\\\"\\/x.ts\""))), "dist/\u00e9\n\"/x.ts:11:3");
		Is("a slash in the mappings", Error("null.x" + Inline(Json("AAg\\/BA"))).Line, 1009);
		Is("no source there", Place(Code + Inline(Json(places, "null"))), "dist/game.js:1:20");
		Is("code of the bundler", Place(Code + Inline(Json(Mappings(new[] { new[] { 0, 0, 0, 0, 0, -1 }, new[] { 0, 14, -1, 0, 0, 0 } })))), "dist/game.js:1:20");
		Is("a line without places", Place("\n" + Code + Inline(s_Map)), "dist/game.js:2:20");
		Is("a file that is not there", Place(Code + Inline(Json("ACAA"))), "dist/game.js:1:20");
		Is("a line before the first", Place(Code + Inline(Json("AADA"))), "dist/game.js:1:20");
		Is("a number of 32 bits", Place(Code + Inline(Json("AAggggggE"))), "dist/game.js:1:20");

		string Section(int line, int column, string map) { return "{\"offset\":{\"line\":" + line + ",\"column\":" + column + "},\"map\":" + map + "}"; }
		string two = "{\"version\":3,\"sections\":[" + Section(0, 0, Json("AAAA", "\"a.ts\"")) + "," + Section(0, 14, Json("AAEA", "\"b.ts\"")) + "," + Section(1, 2, Json("AAIA;AAAA", "\"c.ts\"")) + "]}";
		Is("sections", Error(Code + Inline(two)).ScriptStack.Split('\n')[1], "    at a (dist/b.ts:3:1)");
		Is("sections before a column", Place("null.x" + Inline(two)), "dist/a.ts:1:1");
		Is("sections, another line", Place("\n  null.x" + Inline(two)), "dist/c.ts:5:1");
		Is("sections, a line on", Place("\n\nnull.x" + Inline(two)), "dist/c.ts:5:1");
		Is("sections in the wrong order", Place(Code + Inline("{\"sections\":[" + Section(1, 0, Json("AAAA")) + "," + Section(0, 0, Json("AAAA")) + "]}")), "dist/game.js:1:20");
		Is("sections in sections", Place(Code + Inline("{\"sections\":[" + Section(0, 0, two) + "]}")), "dist/game.js:1:20");

		foreach (string broken in new[] { "", "{", "null", "[]", "{}", "<html>", "{\"mappings\":5,\"sources\":[]}", "{\"mappings\":\"AAAA\"}", "{\"mappings\":\"AAAA", Json("AA*A"), Json("AA"), Json("AAA"), Json("AAAAAA"), Json("D"), Json("AAAg"), Json("AAAA").TrimEnd('}'),
			"{\"sections\":5}", "{\"sections\":[5]}", "{\"sections\":[{}]}", new string('[', 1000000), "{\"a\":" + new string('[', 1000000), "{\"mappings\":\"\",\"sources\":[" + new string(',', 100000) + "]}",
			Json("AAAA", string.Join(",", Enumerable.Repeat("\"\"", 100000)), more: ",\"sourceRoot\":\"" + new string('x', 100000) + "\"") })
			Is("broken: " + broken.Substring(0, Math.Min(40, broken.Length)), Place(Code + Inline(broken)), "dist/game.js:1:20");

		// ---- the profiler ----

		using (var profiled = new Engine(new EngineOptions { Libraries = { JsSourceMaps.Library } }))
		{
			JsProfile profile = profiled.StartProfiling();
			profiled.Run("function a(b){for(var k=0;k<3e6;k++);}a()" + Inline(Json(Mappings(new[] { new[] { 0, 0, 0, 9, 4, -1 }, new[] { 0, 9, 0, 9, 13, 0 }, new[] { 0, 11, 0, 9, 18, -1 }, new[] { 0, 14, 0, 10, 2, -1 } }))), "dist/game.js");
			profile.Stop();
			string table = profile.ToString(), chrome = profile.ToCpuProfile("/home/me");
			Is("the profile names the function", table.Contains("  spawn (src/enemy.ts:10)"), true);
			Is("the profile names the line", table.Contains("  line 11\n"), true);
			Is("the profile for Chrome", chrome.Contains("\"functionName\":\"spawn\",\"scriptId\":\"1\",\"url\":\"file:///home/me/src/enemy.ts\",\"lineNumber\":9,\"columnNumber\":4"), true);
		}

		Random();
		Large();
		Console.WriteLine(s_Good + " good, " + s_Bad + " bad");
		return s_Bad == 0 ? 0 : 1;
	}

	static string Place(string code, Func<string, string, JsSource> loader, int milliseconds)
	{
		JsException e = Error(code, "dist/game.js", loader, o => o.TimeLimitMs = milliseconds);
		return e.IsLimit + e.FileName + ":" + e.Line + ":" + e.Column;
	}

	// Random maps against a search that looks at each place.
	static void Random()
	{
		var r = new Random(1);
		int bad = 0, count = 0;

		for (int n = 0; n < 2000; n++)
		{
			int lines = 1 + r.Next(r.Next(2) == 0 ? 3 : 40), width = r.Next(2) == 0 ? 20 : 2000, files = 1 + r.Next(3);
			string code = string.Join(r.Next(3) == 0 ? "\r\n" : "\n", Enumerable.Range(0, lines).Select(_ => new string(' ', r.Next(width))));
			var all = new List<int[]>();

			for (int line = 0; line < lines; line++)
				for (int column = r.Next(6); r.Next(40) != 0 && column < width; column += r.Next(6))
					all.Add(new[] { line, column, r.Next(8) == 0 ? -1 : r.Next(files), r.Next(3) == 0 ? r.Next(1 << 28) : r.Next(100), r.Next(200), r.Next(3) == 0 ? r.Next(3) : -1 });

			string json;

			if (r.Next(2) == 0)
				json = Json(Mappings(all), "\"0\",\"1\",\"2\"", "\"x\",\"y\",\"z\"");
			else
			{
				// The same in several maps, each with its own files.
				var parts = new List<string>();

				for (int from = 0; from < all.Count || from == 0; )
				{
					int to = Math.Min(all.Count, from + 1 + r.Next(200)), line = all.Count == 0 ? 0 : all[from][0], column = all.Count == 0 ? 0 : all[from][1];

					while (to < all.Count && all[to][0] == all[to - 1][0] && all[to][1] == all[to - 1][1])
						to++;

					parts.Add(Section(all.Skip(from).Take(to - from).Select(p => new[] { p[0] - line, p[0] == line ? p[1] - column : p[1], p[2], p[3], p[4], p[5] }), line, column));
					from = Math.Max(to, 1);
				}

				json = "{\"sections\":[" + string.Join(",", parts) + "]}";
			}

			MapFile map = MapFile.Read(json, code, "");

			for (int k = 0; k < 100; k++)
			{
				int position = r.Next(code.Length + 1), line, column;
				Places.LineOf(code, position, out line, out column);
				int[] best = all.FindLast(p => p[0] == line - 1 && p[1] <= column - 1);
				string expected = best == null || best[2] < 0 ? "" : best[2] + ":" + (best[3] + 1) + ":" + (best[4] + 1) + (best[5] >= 0 ? "xyz"[best[5]].ToString() : "");
				int file, l, c;
				string name, got = map.Find(position, out file, out l, out c, out name) ? map.Files[file] + ":" + l + ":" + c + name : "";
				count++;

				if (got != expected && bad++ == 0)
					Console.WriteLine("FAILED random map " + n + " at " + line + ":" + column + ": expected " + expected + ", got " + got);
			}
		}

		Is("random maps, " + count + " searches", bad, 0);
	}

	static string Section(IEnumerable<int[]> places, int line, int column) { return "{\"offset\":{\"line\":" + line + ",\"column\":" + column + "},\"map\":" + Json(Mappings(places), "\"0\",\"1\",\"2\"", "\"x\",\"y\",\"z\"") + "}"; }

	// A bundle of 4 MB in one line with a million places.
	static void Large()
	{
		var all = new List<int[]>();

		for (int k = 0; k < 1000000; k++)
			all.Add(new[] { 0, 4 * k, 0, k / 10, k % 10 * 5, k % 5 == 0 ? 0 : -1 });

		string json = Json(Mappings(all)), code = new string(' ', 4000000);
		int file, line, column;
		string name;
		MapFile.Read(s_Map, "", "").Find(0, out file, out line, out column, out name);
		long before = GC.GetAllocatedBytesForCurrentThread();
		var watch = Stopwatch.StartNew();
		MapFile map = MapFile.Read(json, code, "");
		double read = watch.Elapsed.TotalMilliseconds;
		long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
		watch.Restart();

		for (int k = 0; k < 1000; k++)
			map.Find(k * 3997, out file, out line, out column, out name);

		Console.WriteLine($"a map of {json.Length / 1024} KB with 1,000,000 places: read in {read:0} ms with {bytes / 1024} KB, a search {watch.Elapsed.TotalMilliseconds:0.0} us");
		Is("a large map", line + ":" + column, "99826:1");
	}
}
