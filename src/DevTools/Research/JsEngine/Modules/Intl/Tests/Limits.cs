// intl-tests limits [FIRST COUNT]: what a host has to be able to stop, as ../../../Tests/limits.sh asks of the engine. Each call here is one whose work or text a script can make as large as it wants.
using System;
using System.Diagnostics;
using JsEngine;

static class Limits
{
	const int Ms = 100, Late = 400; // so long after the limit at most: the machine can have other work
	const long Bytes = 100000000;

	const string Head = "const v = []; for (let k = 0; k < 6000; k++) v.push('a' + (100000 + k)); const tag = 'en-u-' + v.join('-'); const digits = '123456789'.repeat(200000);"
		+ "const keys = 'en-u-' + 'abc'.concat('-abc'.repeat(100000)); const list = []; for (let k = 0; k < 20000; k++) list.push('en-' + v[k % 6000]);";

	static readonly string[] s_Endless =
	{
		"while (true) Intl.getCanonicalLocales(tag)",
		"while (true) new Intl.Locale(tag).maximize()",
		"while (true) try { Intl.getCanonicalLocales('en-' + v.join('-')) } catch (e) { }",
		"while (true) Intl.getCanonicalLocales(keys)",
		"while (true) Intl.getCanonicalLocales(list)",
		"while (true) new Intl.NumberFormat(list)",
		"while (true) Intl.NumberFormat.supportedLocalesOf(list)",
		"while (true) new Intl.NumberFormat('en').format(digits)",
		"while (true) new Intl.NumberFormat('en', { maximumFractionDigits: 100 }).format('0.' + digits)",
		"while (true) new Intl.NumberFormat('hi', { style: 'unit', unit: 'kilometer-per-hour', unitDisplay: 'long' }).formatRange(1, 2)",
		"while (true) new Intl.PluralRules('ar').select(digits)",
		"while (true) (10n ** 100000n).toLocaleString()",
		"while (true) new Intl.ListFormat('en').format(v)",
		"while (true) new Intl.ListFormat('en').formatToParts(v)",
		"const e = { next: () => ({ value: 'a' }) }; new Intl.ListFormat('en').format({ [Symbol.iterator]: () => e })",
		"while (true) try { new Intl.DurationFormat('en').format('P1Y' + digits) } catch (e) { }",
		"while (true) try { new Intl.DurationFormat('en').format('P' + digits + 'Y') } catch (e) { }",
		"while (true) new Intl.DateTimeFormat('de', { dateStyle: 'full', timeStyle: 'full' }).formatRange(0, 1e12)",
		"while (true) new Date(0).toLocaleString('de')",
		"while (true) new Intl.DisplayNames('de', { type: 'calendar' }).of(tag.slice(5))",
		"while (true) new Intl.DisplayNames('de', { type: 'region' }).of('DE')",
		"while (true) Intl.supportedValuesOf('currency')",
		"while (true) digits.toLocaleUpperCase('tr')",
		"const some = digits.slice(0, 300000); while (true) some.localeCompare(some + '1')",
		"const c = new Intl.Collator('tr', { numeric: true }); while (true) c.compare('\u0327' + digits.slice(0, 300000), digits.slice(0, 300000))",
		"const c = new Intl.Collator('en'); const marks = 'a' + '\u0301\u0323'.repeat(100000); while (true) c.compare(marks, 'a')",
		"while (true) list.slice().sort(new Intl.Collator('en').compare)",
		"const s = new Intl.Segmenter('en', { granularity: 'word' }).segment(('a' + '\u0301'.repeat(100000)).repeat(9)); while (true) s.containing(800000)",
		"const s = new Intl.Segmenter('en', { granularity: 'word' }).segment('\u6f22'.repeat(500000)); while (true) { s.containing(499999); s.containing(0); }",
		"const s = new Intl.Segmenter('en').segment(digits); while (true) for (const p of s);",
		"while (true) digits.toLocaleLowerCase('lt')",
		"while (true) new Uint8Array(1000000).toLocaleString()",
		"while (true) v.toLocaleString()",
		"[].toLocaleString.call({ length: 2 ** 53 - 1 })",
		"Intl.getCanonicalLocales({ length: 2 ** 53 - 1 })",
		"while (true) (1).toLocaleString(tag)"
	};

	static readonly string[] s_Large =
	{
		"const e = { next: () => ({ value: 'a' }) }; new Intl.ListFormat('en').format({ [Symbol.iterator]: () => e })",
		"const e = { next: () => ({ value: digits }) }; new Intl.ListFormat('en').format({ [Symbol.iterator]: () => e })",
		"const all = []; while (true) all.push(new Intl.NumberFormat('en'))",
		"const all = []; while (true) all.push(new Intl.DateTimeFormat('en'))",
		"const all = []; while (true) all.push(new Intl.DurationFormat('en'))",
		"const all = []; while (true) all.push(new Intl.Locale(tag))",
		"const all = []; while (true) all.push(new Intl.NumberFormat('en').format)",
		"const all = []; while (true) all.push(new Intl.DisplayNames('en', { type: 'region' }))",
		"const all = []; while (true) all.push(new Intl.Collator('en'))",
		"digits.repeat(10).localeCompare(digits)",
		"const all = [], s = new Intl.Segmenter('en'); while (true) all.push(s.segment(''))",
		"[...new Intl.Segmenter('en').segment(digits.repeat(10))]",
		"const all = [], s = new Intl.Segmenter('en', { granularity: 'word' }).segment('some words '); while (true) all.push(s.containing(5))",
		"const all = []; while (true) all.push(new Intl.PluralRules('en', { notation: 'compact' }))",
		"const all = []; while (true) all.push(new Intl.RelativeTimeFormat('en'))",
		"const all = []; while (true) all.push(Intl.supportedValuesOf('unit'))",
		"let s = '\\u0130'; while (true) s = (s + s).toLocaleLowerCase('en')",
		"const all = [], big = 10n ** 10000n; while (true) all.push(new Intl.NumberFormat('en').formatToParts(big))",
		"const big = 'a'.repeat(1000000), a = Array(1000).fill(big); a.toLocaleString()",
		"const big = 'a'.repeat(1000000), a = Array(1000).fill(big); new Intl.ListFormat('en').format(a)"
	};

	// Only every count-th case from the first on: the parts can run at the same time.
	public static int Run(JsLibrary intl, int first, int count)
	{
		int bad = 0, done = 0;

		// What .NET compiles first is not what is asked here.
		using (var warm = new Engine(new EngineOptions { Libraries = { JsLibrary.TypedArrays, JsLibrary.BigIntegers, intl } }))
			warm.Run("Intl; " + Head + "new Intl.DateTimeFormat('de').format(0) + (1).toLocaleString('hi')");

		for (int k = first; k < s_Endless.Length + s_Large.Length; k += count, done++)
			bad += k < s_Endless.Length ? Check(intl, s_Endless[k], Ms, "the time limit is over") : Check(intl, s_Large[k - s_Endless.Length], 20000, "out of memory");

		Console.WriteLine(bad == 0 ? "LIMITS_PASS " + done : "LIMITS_FAIL " + bad);
		return bad == 0 ? 0 : 1;
	}

	// The limit counts for the preparation too, which takes 20 ms and on a busy machine more than all.
	static Engine Prepared(JsLibrary intl, int ms)
	{
		for (int tries = 0; ; tries++)
		{
			var engine = new Engine(new EngineOptions { Libraries = { JsLibrary.TypedArrays, JsLibrary.BigIntegers, intl }, TimeLimitMs = ms, MemoryLimit = Bytes });

			try
			{
				engine.Run("Intl"); // the kind in TypeScript comes at the first touch
				engine.Run(Head);
				return engine;
			}
			catch (JsException) when (tries < 5)
			{
				engine.Dispose();
			}
		}
	}

	static int Check(JsLibrary intl, string script, int ms, string expected)
	{
		using Engine engine = Prepared(intl, ms);
		string got = "nothing";
		long before = GC.GetTotalMemory(true);
		var watch = Stopwatch.StartNew();

		try
		{
			engine.Run("{ " + script + " }");
		}
		catch (JsException e)
		{
			got = e.Message;
		}

		long taken = watch.ElapsedMilliseconds, held = GC.GetTotalMemory(true) - before;
		bool good = got.Contains(expected) && (ms != Ms || taken < Ms + Late) && held < 3 * Bytes;
		if (!good || taken > 5000)
			Console.WriteLine((good ? "slow " : "WRONG ") + taken + " ms, " + held / 1000000 + " MB: " + script + " -> " + got.Substring(0, Math.Min(got.Length, 200)));
		return good ? 0 : 1;
	}
}
