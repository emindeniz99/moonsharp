// intl-tests bench FILE.ts..: how long the parts in C# take and these in TypeScript in place of them.
using System;
using System.Diagnostics;
using System.IO;
using JsEngine;

static class Bench
{
	const string Make = "const f = new Intl.RelativeTimeFormat('tr'), auto = new Intl.RelativeTimeFormat('ar', { numeric: 'auto', style: 'short' }), n = new Intl.NumberFormat('tr'), money = new Intl.NumberFormat('de', { style: 'currency', currency: 'EUR' }), p = new Intl.PluralRules('ar'), d = new Intl.DateTimeFormat('tr', { timeZone: 'UTC' }), full = new Intl.DateTimeFormat('de', { dateStyle: 'full', timeStyle: 'short', timeZone: 'UTC' }), date = new Date(1e12);";

	static readonly string[] s_Calls =
	{
		"f.format(3, 'day')", "auto.format(-1, 'day')", "auto.format(-11, 'minutes')", "f.formatToParts(-1234.5, 'hour')", "new Intl.RelativeTimeFormat('tr')", "n.format(1234567.89)", "money.format(1234.5)", "p.select(11)",
		"new Intl.NumberFormat('tr')", "d.format(1e12)", "full.format(1e12)", "full.formatToParts(1e12)", "full.formatRange(1e12, 1.001e12)", "date.toLocaleDateString('tr')", "date.toLocaleDateString('tr', { month: 'long', day: 'numeric' })",
		"new Intl.DateTimeFormat('tr')", "new Intl.DateTimeFormat('de', { dateStyle: 'full', timeStyle: 'short' })"
	};

	public static int Run(string[] files, string[] scripts)
	{
		var both = new string[files.Length + scripts.Length];
		files.CopyTo(both, 0);

		for (int k = 0; k < scripts.Length; k++)
			both[files.Length + k] = File.ReadAllText(scripts[k]);

		foreach (string[] way in new[] { files, both })
		{
			Console.WriteLine(way == files ? "C#" : "TypeScript");
			double made = double.MaxValue, first = double.MaxValue;

			for (int round = 0; round < 10; round++)
			{
				var clock = Stopwatch.StartNew();
				using Engine one = New(way);
				made = Math.Min(made, clock.Elapsed.TotalMilliseconds);
				clock.Restart();
				one.Run("new Intl.RelativeTimeFormat('tr').format(3, 'day'); new Intl.DateTimeFormat('tr').format(0)");
				double used = clock.Elapsed.TotalMilliseconds;
				first = Math.Min(first, used);

				if (round == 0)
					Console.WriteLine("  first use in the program " + used.ToString("F2") + " ms");
			}

			Console.WriteLine("  new Engine " + made.ToString("F2") + " ms, first use " + first.ToString("F2") + " ms");
			using Engine engine = New(way);
			engine.Run(Make);

			foreach (string call in s_Calls)
			{
				JsValue f = engine.Run("(most) => { for (let i = 0; i < most; i++) " + call + "; }");
				double best = double.MaxValue;

				for (int round = 0; round < 60; round++)
				{
					var clock = Stopwatch.StartNew();
					f.Call(500);
					best = Math.Min(best, clock.Elapsed.TotalMilliseconds * 1000 / 500);
				}

				Console.WriteLine("  " + best.ToString("F2").PadLeft(8) + " us  " + call);
			}
		}

		return 0;
	}

	static Engine New(string[] files) { return new Engine(new EngineOptions { Libraries = { JsLibrary.TypedArrays, JsLibrary.BigIntegers, JsIntl.For("en-US", files) } }); }
}
