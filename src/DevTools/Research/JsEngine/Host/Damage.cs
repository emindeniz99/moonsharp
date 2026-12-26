using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using JsEngine;

// app damage COUNT SEED FILE...: files with compiled code whose bytes are wrong in a way that their hash does not show, one after the other in an engine with limits. Whatever they do has to be a value or a JsException, soon, also when a profile or Save reads them.
// It says how often which. The end of the process, another exception, a run beyond the limits is a failure. JS_BYTECODE as for the tests.
static class Damage
{
	const int TimeLimit = 100;
	const long MemoryLimit = 16 << 20;

	public static int Run(int count, int seed, string[] files)
	{
		var random = new Random(seed);
		var results = new SortedDictionary<string, int>();
		var scripts = files.Select(f => (Name: f, IsModule: f.EndsWith(".mjs"), Bytes: ThroughBytecode.Compile(File.ReadAllText(f), f.EndsWith(".ts"), Path.GetFileName(f), f.EndsWith(".mjs")))).Where(f => f.Bytes != null).ToArray();
		int bad = 0;
		double slowest = 0;
		long most = 0;

		for (int k = 0; k < count; k++)
		{
			var file = scripts[k % scripts.Length];
			byte[] bytes = Break(file.Bytes, random);
			long start = Stopwatch.GetTimestamp(), before = ThroughBytecode.Allocated();
			string result;
			string[] at = { "load" };

			try { result = Try(file.Name, file.IsModule, bytes, at); }
			catch (JsException e) { result = (e.ScriptStack + e.FileName + e.Line).Length > 0 && e.IsLimit ? e.ErrorText : e.ErrorText.StartsWith("The bytecode") || e.ErrorText.StartsWith("Error: The bytecode") || e.ErrorText.StartsWith("Error: This") ? "damaged, at the " + at[0] : "an error of the script"; }
			catch (Exception e)
			{
				result = e.GetType().Name;
				File.WriteAllBytes(Path.Combine(Path.GetTempPath(), "damage-" + seed + "-" + k + ".jsbc"), bytes);
				Console.WriteLine("FAILURE " + Path.GetFileName(file.Name) + " " + k + ": " + e);
				bad++;
			}

			double ms = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;

			// Three calls, each with a time of its own; the machine is shared.
			if (ms > 3 * TimeLimit + 1000)
			{
				Console.WriteLine("SLOW " + Path.GetFileName(file.Name) + " " + k + ": " + ms.ToString("F0") + " ms, " + result);
				File.WriteAllBytes(Path.Combine(Path.GetTempPath(), "damage-" + seed + "-" + k + ".jsbc"), bytes);
				bad++;
			}

			slowest = Math.Max(slowest, ms);
			most = Math.Max(most, ThroughBytecode.Allocated() - before);
			int n;
			results.TryGetValue(result, out n);
			results[result] = n + 1;
		}

		foreach (KeyValuePair<string, int> one in results)
			Console.WriteLine(one.Value.ToString().PadLeft(8) + "  " + one.Key);

		System.Threading.Thread.Sleep(50); // the threads of the last profiles: il2cpp ends the process with an error when one still runs
		Console.WriteLine(count + " damaged files of " + scripts.Length + " scripts: " + bad + " failures, the slowest " + slowest.ToString("F0") + " ms, the most garbage of one " + (most >> 20) + " MB, the most memory " + (ThroughBytecode.Peak() >> 20) + " MB");
		return bad == 0 ? 0 : 1;
	}

	static string Try(string name, bool isModule, byte[] bytes, string[] at)
	{
		var options = new EngineOptions
		{
			TimeLimitMs = TimeLimit, MemoryLimit = MemoryLimit, Console = (level, text) => { }, UnhandledError = e => { }, Libraries = { JsLibrary.TypedArrays, JsLibrary.BigIntegers },
			ModuleLoader = (s, i) => s == "main" ? new JsSource(s, bytes) : new JsSource(s, "export const a = 1; export default 2;")
		};
		using var engine = new Engine(options);
		JsValue value;
		CompiledScript script = null;
		JsProfile profile = engine.StartProfiling();

		if (isModule)
			value = engine.Import("main");
		else
		{
			script = engine.Load(bytes);
			at[0] = "run";
			value = script.Run();
		}

		at[0] = "run";

		if (value.Type == JsType.Function)
			value = value.Call(1);

		engine.Tick(1);
		profile.Stop();
		profile.ToString(10);
		profile.ToCpuProfile("");
		at[0] = "save";
		script?.Save(new MemoryStream());
		engine.Run("[1, 2].map(x => x + 1).join()"); // it goes on
		return "a value";
	}

	static readonly bool s_Says = Environment.GetEnvironmentVariable("JS_SAY") != null; // which call ended the process

	const string Functions = @"(function () {
	const seen = new Set, all = [];
	function find(o, path, depth) {
		if (o === null || typeof o !== 'object' && typeof o !== 'function' || seen.has(o) || depth > 4) return;
		seen.add(o);
		if (typeof o === 'function') all.push([path, o]);
		for (const k of Reflect.ownKeys(o)) { const d = Object.getOwnPropertyDescriptor(o, k); for (const x of [d.value, d.get, d.set]) find(x, path + '.' + String(k), depth + 1); }
		find(Object.getPrototypeOf(o), path + '^', depth + 1);
	}
	find(globalThis, '', 0);
	for (const x of [[].values(), [].values().map(x => x), new Map().entries(), new Set().values(), 'a'[Symbol.iterator](), 'a'.matchAll(/a/g), (function* () { })(), (async function* () { })()]) find(x, 'iterator', 0);
	return all.filter(([path]) => path !== '.eval' && !/Array.prototype\.(fill|splice|push|unshift|concat)$|repeat|pad/.test(path));
})()";
	const string Usual = "() => [undefined, null, 1, -1, 1.5, 'a', '', [1, , 2], {}, () => 1, class { }, Symbol(), 1n, new Map([[1, 2]]), new Set([1]), /a/g, [1].values(), new Proxy({}, {}), new Uint8Array(4), new Date(0), Promise.resolve(1), new Error('x')]";

	// Damaged code can have a value in a register that no script ever sees: each function of the library with those as its this and its arguments. Everything but a value or a JsException is a failure, and most
	// of all the end of the process: nothing catches a method that calls itself for ever.
	public static int Hidden(int rounds, int seed)
	{
		var random = new Random(seed);
		var results = new SortedDictionary<string, int>();
		var options = new EngineOptions { TimeLimitMs = TimeLimit, MemoryLimit = MemoryLimit << 2, Console = (level, text) => { }, UnhandledError = e => { }, Libraries = { JsLibrary.TypedArrays, JsLibrary.BigIntegers } };
		int bad = 0;

		for (int round = 0; round < rounds; round++)
		{
			using var engine = new Engine(options);
			engine.Used.TimeLimitMs = 5000;
			JsValue all = engine.Run(Functions), usual = engine.Run(Usual).Call();
			engine.Used.TimeLimitMs = TimeLimit;
			engine.Used.HasBytecode = true;
			Pattern pattern;
			engine.Used.MakePattern("a", "g", out pattern);
			var hidden = new List<Value>
			{
				Value.Of(Tag.Hole, null), Value.Of(Tag.Cell, new Cell()), Value.Of(Tag.Cell, new Cell { Value = Value.Of("a") }), Value.Of(Tag.Literal, pattern), Value.Of(Tag.Literal, new DataLiteral { Items = new Value[2], Count = 3 }),
				Value.Of(Tag.Literal, new Generator()), Value.Of(Tag.Object, null), Value.Of(Tag.String, null), Value.Of(Tag.Symbol, new Name(null, "#p", 1, true)),
			};
			int count = (int)all.Get("length").AsNumber();

			for (int k = 0; k < count; k++)
			{
				JsValue f = all.Get(k).Get(1);
				var arguments = new JsValue[random.Next(1, 5)];

				for (int j = 0; j < arguments.Length; j++)
					arguments[j] = random.Next(2) == 0 ? new JsValue(engine, hidden[random.Next(hidden.Count)]) : usual.Get(random.Next(22));

				if (s_Says)
					Console.WriteLine(all.Get(k).Get(0).AsString() + "(" + string.Join(", ", arguments.Select(a => a.Type)) + ")");

				string result;
				long start = Stopwatch.GetTimestamp();

				try
				{
					f.Invoke("call", arguments); // the first is this
					result = "a value";
				}
				catch (JsException e) { result = (e.ScriptStack + e.FileName + e.Line).Length > 0 && e.IsLimit ? e.ErrorText : e.ErrorText.StartsWith("The bytecode") ? "damaged" : "an error of the script"; }
				catch (Exception e)
				{
					result = e.GetType().Name;
					Console.WriteLine("FAILURE " + all.Get(k).Get(0).AsString() + ": " + e);
					bad++;
				}

				if ((Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency > TimeLimit + 1000)
				{
					Console.WriteLine("SLOW " + all.Get(k).Get(0).AsString());
					bad++;
				}

				int n;
				results.TryGetValue(result, out n);
				results[result] = n + 1;
			}
		}

		foreach (KeyValuePair<string, int> one in results)
			Console.WriteLine(one.Value.ToString().PadLeft(8) + "  " + one.Key);

		return bad == 0 ? 0 : 1;
	}

	internal static byte[] Break(byte[] good, Random random)
	{
		var bad = (byte[])good.Clone();

		// Not the head: another version or length ends at once.
		for (int more = random.Next(1, 5); more > 0; more--)
		{
			int k = random.Next(Bytecode.Header, bad.Length);

			switch (random.Next(6))
			{
				case 0: bad[k] ^= (byte)(1 << random.Next(8)); break;
				case 1: bad[k]++; break;
				case 2: bad[k]--; break;
				case 3: bad[k] = (byte)random.Next(256); break;
				case 4: bad[k] = bad[random.Next(Bytecode.Header, bad.Length)]; break;
				default:
					int length = Math.Min(random.Next(2, 12), bad.Length - k), from = random.Next(Bytecode.Header, bad.Length - length);
					Array.Copy(good, from, bad, k, length);
					break;
			}
		}

		BitConverter.GetBytes(Bytecode.HashOf(bad)).CopyTo(bad, 12);
		return bad;
	}
}
