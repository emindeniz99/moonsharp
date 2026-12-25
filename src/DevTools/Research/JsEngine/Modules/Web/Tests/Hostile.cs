// hostile SEED COUNT: scripts that call the parts of the web with values that do harm (hostile.js), with limits for time and memory and a network that answers at the wrong time, twice, with nonsense or
// not at all. The host may get a JsException and nothing else, soon, and the engine works afterwards. JOBS=1: one after the other.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using JsEngine;

static class Hostile
{
	const int Limit = 150, Memory = 12 << 20, Late = 700; // ms, bytes, and ms after which a call was too long

	public static int Run(int seed, int count)
	{
		int next = seed, bad = Cases();
		long most = 0, limits = 0, threw = 0;
		var threads = new List<Thread>();
		var kinds = new HashSet<string>();
		string script = WebTests.Text("hostile.js")();

		for (int w = 0; w < Math.Min(int.Parse(Environment.GetEnvironmentVariable("JOBS") ?? "3"), Environment.ProcessorCount); w++)
		{
			var thread = new Thread(() =>
			{
				for (int n; (n = Interlocked.Increment(ref next) - 1) < seed + count;)
				{
					var one = new Case(n);

					try { one.Run(script); }
					catch (Exception e)
					{
						Interlocked.Increment(ref bad);
						string[] lines = e.ToString().Split('\n');
						string kind = string.Join("\n", lines, 1, Math.Min(lines.Length - 1, 4));

						// Each kind once.
						lock (threads)
							if (kinds.Add(kind) || count == 1)
								Console.WriteLine("WRONG " + n + ": " + string.Join("\n", lines, 0, Math.Min(lines.Length, count == 1 ? 60 : 9)));
					}

					lock (threads)
					{
						most = Math.Max(most, one.Longest);
						limits += one.Limits;
						threw += one.Threw;
					}
				}
			}, 1 << 20);
			threads.Add(thread);
			thread.Start();
		}

		foreach (Thread t in threads)
			t.Join();

		Console.WriteLine($"{count} scripts, {threw} calls that threw, {limits} ended by a limit, the longest {most} ms, {bad} wrong");
		return bad == 0 ? 0 : 1;
	}

	// What the random scripts found, each for itself.
	static int Cases()
	{
		int bad = 0;

		foreach (var (name, script, answer, expected) in new (string, string, Action<JsRequest>, string)[]
		{
			("a header without a value", "fetch('http://a/').then(r => `${r.headers.get('x')}|${r.headers.get('y')}`)", r => r.Answer(200, headers: new[] { "x", null, "y", "z" }), "|z"),
			("a header without a name", "fetch('http://a/').then(r => 'no error', e => 'an error')", r => r.Answer(200, headers: new[] { null, "z" }), "an error"),
			("URL.parse of the script's own", "URL.parse = () => ({ href() { } }); fetch('http://a/').then(r => 'an answer', e => 'an error')", r => r.Answer(200), "an error"),
			("a list that is none", "Object.defineProperty(Array, Symbol.species, { value: function () { } }); fetch('http://a/', { headers: { b: 'c' } }).then(r => 'an answer', e => e.name)", r => r.Answer(200), "TypeError"),
			("a list with 2 ** 32 - 1 places", "Object.defineProperty(Array, Symbol.species, { value: function () { return new Array(4294967295); } }); fetch('http://a/', { headers: { b: 'c' } }).then(r => 'an answer', e => e.name)", r => r.Answer(200), "TypeError"),
			("the bytes of a Blob stay its own", "const b = new Blob(['abc']); new Response(b).bytes().then(u => { u[0] = 65; return b.text(); })", r => { }, "abc"),
			("URL.parse without href", "URL.parse = () => ({ }); fetch('http://a/').then(r => 'an answer', e => 'an error')", r => r.Answer(200), "an error"),
		})
		{
			string got;

			try
			{
				using Engine engine = WebTests.Make(s => { }, answer, s => { });
				JsValue promise = engine.Run(script);
				engine.Tick();
				got = promise.TryGetResult(out JsValue v) ? v.ToString() : "waits";
			}
			catch (Exception e) { got = e.ToString().Split('\n')[0]; }

			if (got == expected)
				continue;

			bad++;
			Console.WriteLine("WRONG " + name + ": " + got + " and not " + expected);
		}

		return bad;
	}

	sealed class Case
	{
		readonly Random m_Random;
		readonly int m_Seed;
		readonly List<Action> m_Later = new List<Action>();
		Engine m_Engine;
		public long Longest, Limits, Threw;

		public Case(int seed)
		{
			m_Seed = seed;
			m_Random = new Random(seed);
		}

		T Pick<T>(params T[] all) { return all[m_Random.Next(all.Length)]; }

		void Later(Action a)
		{
			if (m_Random.Next(3) == 0) a();
			for (int k = m_Random.Next(3); k > 0; k--) m_Later.Add(a);
		}

		string Text() { return Pick("", null, "OK", "a\0b", "\ud800", new string('x', 100000), "http://a/", "sp ace"); }

		void Send(JsRequest r)
		{
			if (r.Method == null || r.Url == null || r.Headers == null)
				throw new NotImplementedException("a request without its parts");

			if (m_Random.Next(4) == 0) r.Aborted = () => { if (m_Random.Next(2) == 0) throw new InvalidOperationException("the host's own"); r.Fail("aborted"); };

			Later(() =>
			{
				if (m_Random.Next(4) == 0) r.Fail(Text());
				else r.Answer(Pick(200, 204, 304, 404, 0, -1, 1000, int.MaxValue, 101), Text(), Pick(null, new[] { "a", "b" }, new[] { "set-cookie", "x", "set-cookie", "y" }, new[] { "a" }, new[] { null, "x" }, new[] { "\n", "\ud800" }), Pick(null, new byte[0], new byte[100], new byte[3000000]), Text());
			});

			if (m_Random.Next(9) == 0) throw new InvalidOperationException("no network");
		}

		void Connect(JsSocket s)
		{
			if (m_Random.Next(3) != 0) s.SendText = t => { if (m_Random.Next(5) == 0) throw new InvalidOperationException("closed"); s.Received(t); };
			if (m_Random.Next(3) != 0) s.SendBytes = b => s.Received(b);
			if (m_Random.Next(3) != 0) s.Close = (code, reason) => s.Closed(code, reason, true);
			Later(() => s.Opened(Text()));

			for (int k = m_Random.Next(5); k > 0; k--)
				Later(Pick<Action>(() => s.Received("text"), () => s.Received(new byte[m_Random.Next(100)]), () => s.Closed(Pick(1000, 1006, -5, int.MaxValue), Text(), m_Random.Next(2) == 0), () => s.Opened()));

			if (m_Random.Next(9) == 0) throw new InvalidOperationException("no network");
		}

		void Do(Action what)
		{
			long start = Stopwatch.GetTimestamp(), bytes = GC.GetTotalMemory(false); // (IL2CPP ends the program at GetAllocatedBytesForCurrentThread.)

			try { what(); }
			catch (JsException e)
			{
				if (e.IsLimit) Limits++;

				if (e.ErrorText == null || e.Message == null || e.ScriptStack == null)
					throw new Exception("an error without its texts", e);

				for (Exception x = e.InnerException; x != null; x = x.InnerException)
					if (!(x is JsException) && !(x is InvalidOperationException && (x.Message == "no network" || x.Message == "closed" || x.Message == "the host's own")))
						throw new Exception("inside: " + x.GetType().Name + ": " + x.Message, e);
			}

			long time = (Stopwatch.GetTimestamp() - start) * 1000 / Stopwatch.Frequency;
			Longest = Math.Max(Longest, time);
			bytes = GC.GetTotalMemory(false) - bytes;

			if (time > Late)
				throw new Exception("took " + time + " ms, " + (bytes >> 20) + " MB");
		}

		public void Run(string script)
		{
			m_Engine = WebTests.Make(s => { }, Send, Connect, o => { o.TimeLimitMs = Limit; o.MemoryLimit = Memory; o.UnhandledError = e => { if (e.IsLimit) Limits++; }; });
			Do(() => m_Engine.Run("const SEED = " + m_Seed + ";" + script, "hostile.js"));

			for (int k = 0; k < 25; k++)
			{
				Do(() => Threw = (long)m_Engine.Run("typeof step === 'function' ? step(" + Pick(5, 20, 60) + ") : 0").AsNumber());
				Do(() => m_Engine.Tick());

				for (int m = Math.Min(3, m_Later.Count); m > 0; m--)
				{
					Action a = m_Later[m_Random.Next(m_Later.Count)];
					m_Later.Remove(a);
					Do(a);
				}
			}

			Do(() =>
			{
				if (m_Engine.Run("(() => { let n = 0; for (let k = 1; k < 4; k++) n += k; return n; })()").AsNumber() != 6)
					throw new Exception("6 is something else now");
			});

			m_Engine.Dispose();

			foreach (Action a in m_Later)
				try { Do(a); }
				catch (ObjectDisposedException) { }
		}
	}
}
