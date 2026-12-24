using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using MoonSharp.Interpreter;

namespace MoonSharp.PhoneTest
{
	/// <summary>
	/// Times calls from Lua to C# (through generated descriptors, and one through reflection), calls from C# to Lua and
	/// the game programs. The first engine also times a store in C# alone, which has a write barrier behind it when the
	/// collector is incremental. One repetition per Step, so that PhoneTest draws between them.
	/// </summary>
	public sealed class PhoneBench : IPhoneMeasure
	{
		public const int Repetitions = 5;
		public static double TargetMs = 40; // of one repetition; PhoneCheck, where nobody reads the times, asks for less

		sealed class Case
		{
			public string Name;
			public Action<double> Run;
			public double Count;
			public readonly List<double> Times = new List<double>();
		}

		struct Slot { public object Object; public double Number; public int Type; } // as a slot of the VM's stack

		readonly PhoneEngine m_Engine;
		readonly List<Case> m_Cases = new List<Case>();
		int m_Step;

		public PhoneBench(PhoneEngine engine)
		{
			m_Engine = engine;
			Script script = PhoneChecks.NewScript(engine);
			if (engine == PhoneEngine.All[0])
				AddStores();
			Add(script, "empty loop", "return function(n) for i = 1, n do end end");
			Add(script, "static", "local f = Api.Add return function(n) for i = 1, n do f(i, 1) end end");
			Add(script, "instance", "local o = Api.__new() return function(n) for i = 1, n do o:Plus(1) end end");
			Add(script, "property", "local o = Api.__new() return function(n) for i = 1, n do local x = o.Prop end end");
			Add(script, "struct", "local f, v = Api.Scale, Vec.__new() return function(n) for i = 1, n do f(v, 1) end end");
			Add(script, "instance through reflection", "local o = Reflected.__new() return function(n) for i = 1, n do o:Plus(1) end end");

			Closure empty = script.DoString("return function() end").Function;
			m_Cases.Add(new Case { Name = "C# calls Lua", Run = n => { for (int i = 0; i < n; i++) empty.Call(); } });
			Closure add = script.DoString("return function(a, b) return a + b end").Function;
			m_Cases.Add(new Case { Name = "C# calls Lua with 2 numbers", Run = n => { for (int i = 0; i < n; i++) add.Call<double, double, double>(i, 1); } });
			Func<int, int> next = script.DoString("return function(a) return a + 1 end").Function.ToDelegate<Func<int, int>>();
			m_Cases.Add(new Case { Name = "C# calls Lua as Func", Run = n => { for (int i = 0; i < n; i++) next(i); } });

			foreach (KeyValuePair<string, Func<double, DynValue>> game in PhoneChecks.Games(engine))
			{
				Func<double, DynValue> run = game.Value;
				m_Cases.Add(new Case { Name = game.Key, Run = n => run(n) });
			}
		}

		void AddStores()
		{
			var slots = new Slot[64];
			var numbers = new double[64];
			object one = new object(), two = new object();
			m_Cases.Add(new Case { Name = "C# stores a number", Run = n => { for (int i = 0; i < n; i++) numbers[i & 63] = i; } });
			m_Cases.Add(new Case { Name = "C# stores null in a slot", Run = n => { for (int i = 0; i < n; i++) { slots[i & 63].Object = null; slots[i & 63].Number = i; } } });
			m_Cases.Add(new Case { Name = "C# stores an object in a slot", Run = n => { for (int i = 0; i < n; i++) { slots[i & 63].Object = (i & 64) == 0 ? one : two; slots[i & 63].Number = i; } } });
		}

		void Add(Script script, string name, string source)
		{
			Closure f = script.DoString(source).Function;
			m_Cases.Add(new Case { Name = name, Run = n => f.Call(n) });
		}

		int Steps { get { return m_Cases.Count * (Repetitions + 1); } }

		public string Progress { get { return "Speed, " + m_Engine.Name + "\n" + m_Step + " of " + Steps; } }

		/// <summary>One repetition of one case; the first round finds how often each case has to run. False at the end.</summary>
		public bool Step()
		{
			if (m_Step >= Steps)
				return false;

			Case c = m_Cases[m_Step % m_Cases.Count];
			if (m_Step < m_Cases.Count)
			{
				double n = 10, ms = Time(c, n);
				while (ms < TargetMs / 4 && n < 1e8)
				{
					n *= 4;
					ms = Time(c, n);
				}
				c.Count = Math.Max(1, Math.Floor(n * TargetMs / Math.Max(ms, 0.001)));
			}
			else
			{
				GC.Collect();
				c.Times.Add(Time(c, c.Count) * 1e6 / c.Count);
			}
			return ++m_Step < Steps;
		}

		static double Time(Case c, double n)
		{
			long start = Stopwatch.GetTimestamp();
			c.Run(n);
			return (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
		}

		/// <summary>"BENCH Lua 5.2: static 58.1 ns (57.9 to 60.2)", one line per case. phone.py reads them.</summary>
		public List<string> Results()
		{
			var lines = new List<string>();
			foreach (Case c in m_Cases)
			{
				c.Times.Sort();
				int n = c.Times.Count;
				if (n > 0)
					lines.Add(string.Format(CultureInfo.InvariantCulture, "BENCH {0}: {1} {2:F1} ns ({3:F1} to {4:F1})", m_Engine.Name, c.Name, c.Times[n / 2], c.Times[0], c.Times[n - 1]));
			}
			return lines;
		}
	}
}
