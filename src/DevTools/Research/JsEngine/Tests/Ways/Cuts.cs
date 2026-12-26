using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using JsEngine;

// The programs of a case, ended by a limit at some step.
sealed class Cuts
{
	public static int Cut;
	static readonly FieldInfo s_Countdown = typeof(Runtime).GetField("m_Countdown", BindingFlags.NonPublic | BindingFlags.Instance), s_Deadline = typeof(Runtime).GetField("m_Deadline", BindingFlags.NonPublic | BindingFlags.Instance);

	readonly Case m_Case;
	readonly Random m_Random;
	[ThreadStatic] static int s_Hits, s_CutAt, s_Steps;
	[ThreadStatic] static bool s_Ran, s_IsLate; // s_IsLate: the time is over, and the countdown says when somebody looks

	public Cuts(Case one, int seed) { m_Case = one; m_Random = new Random(seed); }

	// HIT, which the programs call all the time. The limit comes in it, or some steps later.
	static bool Hit(Runtime r, int at, int count, int to)
	{
		if (r.IsStopped)
			s_Ran = true;

		s_Hits++;

		if (s_IsLate)
			s_Deadline.SetValue(r, 0L);

		if (s_Hits == s_CutAt)
		{
			Interlocked.Increment(ref Cut);

			if (s_Steps == 0)
				return r.Rethrow(r.NewError("cut"), true);

			if (s_Steps < 0)
				r.MemoryLimit = 1000; // less than there is
			else
			{
				s_Countdown.SetValue(r, s_Steps);
				s_Deadline.SetValue(r, 0L);
			}
		}

		r.Stack[to].SetEmpty(Tag.Undefined);
		return true;
	}

	const int MostSteps = 1500;

	// Each function alone, ended after 1 step, after 2, and so on to its end. A step is what the engine counts: a jump back, a call, work of the library.
	public IEnumerable<string> RunEach(Func<string, bool> begin)
	{
		var wrong = new List<string>();

		if (m_Case.IsTop)
			return wrong;

		m_Case.Prepare = r => r.Define("HIT", Hit);

		foreach (Case.Way way in Case.Ways.Where(w => w.With == "" && (w.Name == "script from text" || w.Name == "module from code" || w.Name == "script from cache")))
		{
			try
			{
				s_CutAt = -1;
				using Case.Live live = m_Case.Start(way);

				if (live == null)
					continue;

				JsValue all = live.Tests;

				for (int f = 0; f < (int)all.Get("length").AsNumber(); f++)
				{
					if (!begin(way.Name + " function " + f))
						continue;

					live.Tests = live.Engine.NewArray();
					live.Tests.Set(0, all.Get(f));
					string whole = m_Case.Drive(live);
					int step = 1, ends = 0;

					// Over long ones it goes with larger steps.
					for (; ends < 60 && wrong.Count < 4; step += step < MostSteps ? 1 : m_Random.Next(1, step / 20))
					{
						s_Ran = live.IsCut = false;
						s_IsLate = true;
						live.Engine.Used.TaskDeadline = 0; // for the call; HIT does it in what promises have waiting
						s_Countdown.SetValue(live.Engine.Used, step);
						string first = m_Case.Drive(live);
						s_IsLate = false;
						live.Engine.Used.TaskDeadline = long.MaxValue;
						bool isCut = first.StartsWith("!") || first == "waits" || live.IsCut;
						Cut += isCut ? 1 : 0;
						ends = isCut ? 0 : ends + 1;
						m_Case.After(live);
						string next = m_Case.Drive(live), what = way.Name + " function " + f + " after " + step + " steps: ";

						if (s_Ran)
							wrong.Add(what + "the script ran after it");

						if (next != whole)
							wrong.Add(what + "the next run is another, " + Case.Difference(whole, next));

						if (!isCut && first != whole)
							wrong.Add(what + "not cut and another, " + Case.Difference(whole, first));
					}
				}
			}
			catch (Exception e) { wrong.Add(way.Name + ": exception " + e.ToString().Substring(0, Math.Min(1500, e.ToString().Length))); }
			finally { s_IsLate = false; }
		}

		return wrong;
	}

	static void CutAll(Runtime r, Func<JsValue> f, int steps)
	{
		r.TaskDeadline = 0;
		s_Countdown.SetValue(r, steps);

		try { f(); }
		catch (JsException e) when (e.InnerException == null) { Interlocked.Increment(ref Cut); }
		finally { r.TaskDeadline = long.MaxValue; }
	}

	public IEnumerable<string> Run(Func<string, bool> begin)
	{
		var wrong = new List<string>();

		if (m_Case.IsTop)
			return wrong;

		m_Case.Prepare = r => r.Define("HIT", Hit);
		var cuts = new int[6];
		var wanted = new Dictionary<bool, string[]>();

		foreach (Case.Way way in Case.Ways)
		{
			if (!begin(way.Name))
				continue;

			try
			{
				s_CutAt = -1;
				using Case.Live live = m_Case.Start(way);

				if (live == null)
					continue;

				s_Hits = 0;
				string whole = m_Case.Drive(live);
				int hits = s_Hits;

				// The first run in an engine: code that nobody has called yet, and what is still on its way when it loads.
				long load = m_Random.Next(1 << m_Random.Next(3, 15));
				m_Case.CutLoad = (r, f) => CutAll(r, f, (int)load);
				s_CutAt = m_Random.Next(1, Math.Max(2, hits / 4));
				s_Hits = 0;
				s_Steps = m_Random.Next(0, 80);
				s_Ran = false;

				using (Case.Live cold = m_Case.Start(way))
				{
					m_Case.CutLoad = null;
					m_Case.Drive(cold);
					string at = way.Name + " cut in the loading at " + load + ", at " + s_CutAt + " and " + s_Steps + ": ";
					s_CutAt = -1;
					m_Case.After(cold);
					string next = m_Case.Drive(cold);

					if (next != whole)
						wrong.Add(at + "the next run is another, " + Case.Difference(whole, next));

					if (s_Ran)
						wrong.Add(at + "the script ran after it");
				}

				if (cuts[0] == 0)
					for (int k = 0; k < cuts.Length; k++)
						cuts[k] = m_Random.Next(1, Math.Max(2, hits));

				long memory = live.Engine.Used.MemoryLimit;
				var said = new string[cuts.Length];

				for (int k = 0; k < cuts.Length; k++)
				{
					s_Hits = 0;
					s_CutAt = cuts[k];
					s_Steps = k % 2 == 0 ? 0 : m_Random.Next(-15, 60);
					s_Ran = false;
					string first = m_Case.Drive(live);
					s_CutAt = -1;
					live.Engine.Used.MemoryLimit = memory;
					said[k] = k % 2 == 0 ? first + "\n" + m_Case.After(live) : "";

					if (k % 2 != 0)
						m_Case.After(live);

					string next = m_Case.Drive(live), what = way.Name + " cut at " + cuts[k] + " and " + s_Steps + ": ";

					if (s_Ran)
						wrong.Add(what + "the script ran after it");

					if (next != whole)
						wrong.Add(what + "the next run is another, " + Case.Difference(whole, next));

					if (wrong.Count > 3)
						return wrong;
				}

				if (!wanted.ContainsKey(way.IsStrict))
					wanted[way.IsStrict] = said;
				else
					for (int k = 0; k < cuts.Length; k += 2)
						if (said[k] != wanted[way.IsStrict][k])
						{
							wrong.Add(way.Name + " cut at " + cuts[k] + ": " + Case.Difference(wanted[way.IsStrict][k], said[k]));
							break;
						}
			}
			catch (NotSupportedException) { Interlocked.Increment(ref Case.Refused); }
			catch (Exception e) { wrong.Add(way.Name + ": exception " + e.ToString().Substring(0, Math.Min(1500, e.ToString().Length))); }
		}

		return wrong;
	}
}
