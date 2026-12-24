using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using MoonSharp.Interpreter;

namespace MoonSharp.PhoneTest
{
	/// <summary>
	/// Times calls from Lua to C# (a static method, an instance method, a property and a struct argument through
	/// generated descriptors, and the instance method through reflection) and the game programs. One repetition
	/// per Step, so that PhoneTest draws between them.
	/// </summary>
	public sealed class PhoneBench
	{
		public const int Repetitions = 7;
		const double TargetMs = 50; // of one repetition

		sealed class Case
		{
			public string Name;
			public Action<double> Run;
			public double Count;
			public readonly List<double> Times = new List<double>();
		}

		readonly List<Case> m_Cases = new List<Case>();
		int m_Step;

		public PhoneBench()
		{
			Script script = PhoneChecks.NewScript();
			Add(script, "empty loop", "return function(n) for i = 1, n do end end");
			Add(script, "static", "local f = Api.Add return function(n) for i = 1, n do f(i, 1) end end");
			Add(script, "instance", "local o = Api.__new() return function(n) for i = 1, n do o:Plus(1) end end");
			Add(script, "property", "local o = Api.__new() return function(n) for i = 1, n do local x = o.Prop end end");
			Add(script, "struct", "local f, v = Api.Scale, Vec.__new() return function(n) for i = 1, n do f(v, 1) end end");
			Add(script, "instance, reflection", "local o = Reflected.__new() return function(n) for i = 1, n do o:Plus(1) end end");
			foreach (KeyValuePair<string, Func<double, DynValue>> game in PhoneChecks.Games())
			{
				Func<double, DynValue> run = game.Value;
				m_Cases.Add(new Case { Name = game.Key, Run = n => run(n) });
			}
		}

		void Add(Script script, string name, string source)
		{
			Closure f = script.DoString(source).Function;
			m_Cases.Add(new Case { Name = name, Run = n => f.Call(n) });
		}

		public int Steps { get { return m_Cases.Count * (Repetitions + 1); } }

		/// <summary>
		/// The first round finds how many turns take TargetMs and warms up; the others are timed, all cases in
		/// turn, so that a phone that slows down slows them alike.
		/// </summary>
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

		/// <summary>"static 58.1 ns (57.9 to 60.2, 7 runs)", one line per case.</summary>
		public List<string> Results()
		{
			var lines = new List<string>();
			foreach (Case c in m_Cases)
			{
				c.Times.Sort();
				int n = c.Times.Count;
				if (n > 0)
					lines.Add(string.Format(CultureInfo.InvariantCulture, "{0} {1:F1} ns ({2:F1} to {3:F1}, {4} runs)", c.Name, c.Times[n / 2], c.Times[0], c.Times[n - 1], n));
			}
			return lines;
		}
	}
}
