using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using JsEngine;

// app exposed COUNT SEED FILE...: what a host does with the values that damaged bytecode gives it, by all of the interface, from its own functions too, and with a module that gets other damaged bytes by Reload. Damage.cs asks
// what the files do by themselves. Whatever comes is a value or a JsException, soon. A thread has 1 MB of stack, as the main one of an iPhone.
static class Exposed
{
	const int TimeLimit = 60;

	public static int Run(int count, int seed, string[] files)
	{
		var scripts = files.Select(f => (IsModule: f.EndsWith(".mjs"), Bytes: ThroughBytecode.Compile(File.ReadAllText(f), f.EndsWith(".ts"), Path.GetFileName(f), f.EndsWith(".mjs")))).Where(f => f.Bytes != null).ToArray();
		byte[][] modules = scripts.Where(s => s.IsModule).Select(s => s.Bytes).ToArray(), plain = scripts.Where(s => !s.IsModule).Select(s => s.Bytes).ToArray();
		int next = seed, bad = Cases();
		long most = 0, damaged = 0;
		var kinds = new HashSet<string>();
		var threads = new List<Thread>();

		for (int w = 0; w < Math.Min(4, Environment.ProcessorCount); w++)
		{
			var thread = new Thread(() =>
			{
				for (int n; (n = Interlocked.Increment(ref next) - 1) < seed + count;)
				{
					var one = new Case(new Random(n), modules, plain);

					if (count == 1)
						Console.WriteLine("runs " + n);

					try { one.Run(); }
					catch (Exception e)
					{
						Interlocked.Increment(ref bad);
						string[] lines = e.ToString().Split('\n');

						lock (kinds)
							if (kinds.Add(string.Join("\n", lines, 1, Math.Min(lines.Length - 1, 3))) || count == 1)
								Console.WriteLine("FAILURE " + n + ": " + string.Join("\n", lines, 0, Math.Min(lines.Length, count == 1 ? 60 : 9)));
					}

					lock (kinds)
					{
						most = Math.Max(most, one.Longest);
						damaged += one.Damaged;
					}
				}
			}, 1 << 20);
			threads.Add(thread);
			thread.Start();
		}

		threads.ForEach(t => t.Join());
		Console.WriteLine($"{count} engines with damaged files: {damaged} calls ended in damage, the longest {most} ms, {bad} failures, the most memory {Process.GetCurrentProcess().PeakWorkingSet64 >> 20} MB");
		return bad == 0 ? 0 : 1;
	}

	// What the random engines found, each for itself.
	static int Cases()
	{
		int bad = 0;

		foreach (var (name, prepare) in new (string, Action<Engine>)[]
		{
			("a long time after the last call", e => Thread.Sleep(3 * TimeLimit)),
			("when the scripts have used all their memory", e => { try { e.Run("var all = []; for (;;) all.push('x'.repeat(1000) + all.length)"); } catch (JsException) { } }),
			("after a call that took too long", e => { try { e.Run("for (;;);"); } catch (JsException) { } }),
		})
		{
			string got;

			try
			{
				using var engine = new Engine(new EngineOptions { TimeLimitMs = TimeLimit, MemoryLimit = 2 << 20, Libraries = { JsLibrary.BigIntegers } });
				CompiledScript script = engine.Compile("const n = " + new string('7', 3000) + "n; n % 10n");
				prepare(engine);
				script.Save(new MemoryStream());
				continue;
			}
			catch (JsException) { continue; } // a limit
			catch (Exception e) { got = e.ToString().Split('\n')[0]; }

			bad++;
			Console.WriteLine("FAILURE Save of a big integer " + name + ": " + got);
		}

		return bad;
	}

	sealed class Case
	{
		readonly Random m_Random;
		readonly byte[][] m_Modules, m_Scripts;
		readonly List<JsValue> m_Values = new List<JsValue>();
		readonly List<CompiledScript> m_Compiled = new List<CompiledScript>();
		Engine m_Engine;
		int m_Depth;
		public long Longest, Damaged;

		public Case(Random random, byte[][] modules, byte[][] scripts)
		{
			m_Random = random;
			m_Modules = modules;
			m_Scripts = scripts;
		}

		byte[] Any(byte[][] files) { return m_Random.Next(5) == 0 ? files[m_Random.Next(files.Length)] : Damage.Break(files[m_Random.Next(files.Length)], m_Random); }

		void Do(Action what)
		{
			long start = Stopwatch.GetTimestamp();

			try { what(); }
			catch (JsException e)
			{
				if (e.ErrorText == null || e.Message == null || e.ScriptStack == null)
					throw new Exception("an error without its texts", e);

				Damaged += e.ErrorText.Contains("damaged") ? 1 : 0;
			}
			catch (InvalidOperationException e) when (e.Message.StartsWith("the value is ") || e.Message.StartsWith("The script came from a file that has less")) { } // the host's own mistakes

			if (m_Depth > 0)
				return;

			long time = (Stopwatch.GetTimestamp() - start) * 1000 / Stopwatch.Frequency;
			Longest = Math.Max(Longest, time);

			if (time > 1500)
				throw new Exception("took " + time + " ms");
		}

		JsValue Value() { return m_Values.Count > 0 && m_Random.Next(3) != 0 ? m_Values[m_Random.Next(m_Values.Count)] : m_Random.Next(3) == 0 ? (JsValue)"length" : m_Random.Next(2) == 0 ? (JsValue)1 : m_Engine.Global; }

		void Keep(JsValue v)
		{
			if (m_Values.Count < 60) m_Values.Add(v);
			else m_Values[m_Random.Next(60)] = v;
		}

		// Everything that a host can ask a value.
		void Look(JsValue v)
		{
			JsType type = v.Type;

			switch (m_Random.Next(16))
			{
				case 0: v.ToString(); break;
				case 1: v.GetHashCode(); v.Equals(Value()); break;
				case 2: case 3:
					if (type == JsType.Undefined || type == JsType.Null) break;
					string[] keys = v.Keys();
					foreach (string key in keys.Take(8)) Keep(v.Get(key));
					break;
				case 4: if (type != JsType.Undefined && type != JsType.Null) Keep(v.Get(m_Random.Next(4))); break;
				case 5: if (type != JsType.Undefined && type != JsType.Null) v.Set(m_Random.Next(3), Value()); break;
				case 6: if (type != JsType.Undefined && type != JsType.Null) v.Set("x", Value()); break;
				case 7: case 8: case 9: if (type == JsType.Function) Keep(m_Random.Next(2) == 0 ? v.Call() : v.Call(Value(), Value())); break;
				case 10: if (type != JsType.Undefined && type != JsType.Null) Keep(v.Invoke(m_Random.Next(2) == 0 ? "toString" : "next", Value())); break;
				case 11: if (v.TryGetResult(out JsValue result)) Keep(result); break;
				case 12: if (type == JsType.String) v.AsString().GetHashCode(); if (type == JsType.Number) v.AsNumber(); if (type == JsType.Boolean) v.AsBoolean(); break;
				case 13: foreach (string name in new[] { "constructor", "prototype", "__proto__", "a", "default" }) if (type == JsType.Object || type == JsType.Function) Keep(v.Get(name)); break;
				case 14: m_Engine.Global.Set("given", v); Keep(m_Engine.Run("try { [`${given}`, JSON.stringify(given), Object.entries(given), given === given, typeof given] } catch (e) { e }")); break;
				default: m_Engine.Global.Set("given", v); m_Engine.Run("console.log(given); structure = [...Object(given)]"); break;
			}
		}

		public void Run()
		{
			byte[] main = Any(m_Modules);
			m_Engine = new Engine(new EngineOptions
			{
				TimeLimitMs = TimeLimit, MemoryLimit = 12 << 20, HotReload = m_Random.Next(3) == 0, Console = (level, text) => { }, UnhandledError = e => { }, Libraries = { JsLibrary.TypedArrays, JsLibrary.BigIntegers },
				ModuleLoader = (s, i) => s == "main" ? new JsSource(s, main) : m_Random.Next(9) == 0 ? new JsSource(s, Any(m_Modules)) : new JsSource(s, "export const a = 1; export default 2;")
			});

			m_Engine.Global.Set("host", m_Engine.NewFunction("host", call =>
			{
				if (m_Depth < 4)
				{
					m_Depth++;
					try { for (int k = 0; k < call.Count; k++) { JsValue v = call[k]; Do(() => Look(v)); } }
					finally { m_Depth--; }
				}

				return Value();
			}));

			for (int k = 0; k < 40; k++)
				switch (m_Random.Next(12))
				{
					case 0: Do(() => { CompiledScript s = m_Engine.Load(Any(m_Scripts)); m_Compiled.Add(s); Keep(s.Run()); }); break;
					case 1: Do(() => Keep(m_Engine.Import("main"))); break;
					case 2: main = Any(m_Modules); if (m_Engine.Used.HotReload) Do(() => m_Engine.Reload("main")); break;
					case 3: Do(() => m_Engine.Tick(m_Random.NextDouble())); break;
					case 4: if (m_Compiled.Count > 0) Do(() => m_Compiled[m_Random.Next(m_Compiled.Count)].Save(new MemoryStream(), (JsBytecode)m_Random.Next(3))); break;
					case 5: if (m_Compiled.Count > 0) Do(() => Keep(m_Compiled[m_Random.Next(m_Compiled.Count)].Run())); break;
					case 6: Do(() => Keep(m_Engine.Run("Object.values(globalThis).map(f => { try { return host(f, typeof f === 'function' && f !== host ? f(host, 1) : 0); } catch (e) { return e; } })"))); break;
					default: Do(() => Look(Value())); break;
				}

			Do(() => { if (m_Engine.Run("1 + 1").AsNumber() != 2) throw new Exception("2 is something else now"); });
			m_Engine.Dispose();
		}
	}
}
