using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using JsEngine;
using Game;

namespace Game
{
	[JsExport] public delegate string Lazy(IEnumerable<int> all, string after);
	[JsExport] public delegate void OfLong(long n);

	[JsExport]
	public partial class Part
	{
		public static event Action<int> Everywhere;
		public static void Tell(int n) { Everywhere?.Invoke(n); }
		public int N { get; set; }
		public int[] Many { get; set; } = new int[1000000];
		public Action Kept;
		[JsHidden] public string Swallowed;
		public Part Clone() { return (Part)MemberwiseClone(); }
		public void Keep(Action a) { Kept = a; }
		public void Safely(Action a) { try { a(); } catch (Exception e) { Swallowed = e.GetType().Name; } }
		public void Within(Action a) { a(); }
		public Task<JsValue> Now(JsValue v) { return Task.FromResult(v); }
		public Task<JsValue> After(JsValue v) { return Task.Run(async () => { await Task.Delay(1); return v; }); }
	}
}

// What an independent reader of the border found (docs/research/2026-12-25-javascript-review.md).
static class Review
{
	static Engine Make(Part p, int timeLimit = 0, long memory = 0)
	{
		var engine = new Engine(new EngineOptions { TimeLimitMs = timeLimit, MemoryLimit = memory });
		JsExports.AddTo(engine);
		engine.Global.Set("p", engine.Export(p));
		return engine;
	}

	static string Try(Engine engine, string code)
	{
		try { return engine.Run(code).ToString(); }
		catch (JsException e) { return e.Message.Split(" (")[0] + (e.IsLimit ? ", a limit" : ""); }
	}

	public static void Run(Action<string, object, object> equal)
	{
		var part = new Part { N = 1 };
		Engine engine = Make(part);
		equal("a clone has an object of its own", Try(engine, "const c = p.clone(); c.n = 5; [c === p, p.n, c.n, p.clone() === c].join()"), "false,1,5,false");

		// C# that makes a list while the script waits for it
		var twice = engine.Run("n => { const l = [n, n, n]; return l[0] + l[1] }").To<Func<int, int>>();
		equal("a list that calls the script", engine.Run("(all, after) => all.join() + after").To<Lazy>()(Enumerable.Range(1, 3).Select(n => twice(n)), "!"), "2,4,6!");
		var longs = engine.Run("n => n").To<OfLong>();
		engine.Global.Set("over", engine.NewFunction("over", a => { longs(long.MaxValue); return default(JsValue); }));
		equal("an argument that cannot be passed", Try(engine, "(() => { const kept = [1, 2]; try { over(); } catch (e) { return e.message + kept.join() + p.n; } })()"), "9223372036854775807 is more than a number of JavaScript holds1,21");
		equal("a frozen struct", Try(engine, "(() => { 'use strict'; const v = Object.freeze(new Vector3(1, 2, 3)); try { v.set(7, 8, 9); } catch (e) { return e.message + v.x; } })()"), "Cannot assign to read only property 'x' of object1");

		// limits
		var clock = System.Diagnostics.Stopwatch.StartNew();
		equal("C# catches the error of the limit", Try(Make(part, 100), "while (true) p.safely(() => { while (true) { } })") + part.Swallowed, "Error: the time limit is over, a limitJsException");
		equal("so does an error of the script after it", Try(Make(part, 100), "let n = 0; try { p.safely(() => { while (true) { } }); null.x; } catch { n = 1; } n"), "Error: the time limit is over, a limit");
		equal("one of the memory", Try(Make(part, 0, 5000000), "while (true) p.safely(() => { const a = []; while (true) a.push({}); })"), "RangeError: out of memory, a limit");
		// Nothing was made, and neither the time nor the memory is over then: only the engine's own mark says that it has to end.
		equal("one of a text that is too large", Try(Make(part, 0, 5000000), "p.safely(() => 'x'.repeat(100000000)); 7"), "RangeError: out of memory, a limit");
		equal("a million numbers in each step", Try(Make(part, 100, 100000000), "while (true) p.many"), "Error: the time limit is over, a limit");
		equal("deep through C#", Try(Make(part, 5000), "const f = () => p.within(f); f()"), "RangeError: Maximum call stack size exceeded");
		// One that has ended is settled in the call, and the script ends right after it.
		equal("so has one that has ended", Try(Make(part, 100), "p.now({ get then() { while (true) { } } }); 7"), "Error: the time limit is over, a limit");
		equal("and fills the memory", Try(Make(part, 0, 5000000), "p.now({ get then() { const a = []; while (true) a.push({}); } }); 7"), "RangeError: out of memory, a limit");
		equal("a catch does not get it", Try(Make(part, 100), "let n = 0; try { p.now({ get then() { while (true) { } } }); } catch { n = 1; } n"), "Error: the time limit is over, a limit");
		// (Once without a limit: what .NET compiles then is not in the limit then.)
		const string start = "let got = 0; p.after(7).then(n => { got = n; })";
		Try(Make(part), start);
		Engine waits = Make(part, 500);
		waits.Run("let got = 0; p.after({ get then() { while (true) { } } }); p.after(7).then(n => { got = n; })");
		string told = "";

		for (int k = 0; k < 1000 && (told == "" || waits.Run("got").AsNumber() == 0); k++) // the two tasks end in any order
		{
			System.Threading.Thread.Sleep(2);
			try { waits.Tick(); } catch (JsException e) { told += e.IsLimit; }
		}

		equal("the result of a task has a getter without an end", told + waits.Run("got"), "True7");
		equal("the limits in time", clock.ElapsedMilliseconds < 5000, true);

		// Attach gives the object to super() of its class only
		var first = new Part { N = 1 };
		equal("new before super()", engine.Attach(first, engine.Run("(class extends Part { constructor() { const other = new Part(); other.n = 9; super(); this.n++; } })")).Get("n").AsNumber(), 2.0);
		var second = new Part();
		string failed = "";
		try { engine.Attach(second, engine.Run("(class extends Part { constructor() { super(); throw new Error('no'); } })")); } catch (JsException e) { failed = e.Message.Split(" (")[0]; }
		equal("again after an error", failed + engine.Attach(second, engine.Run("(class extends Part { m = 3; })")).Get("m"), "Error: no3");

		// what C# keeps of an engine that is gone
		var one = new Part();
		var kept = new WeakReference[5][];

		for (int how = 0; how < kept.Length; how++)
		{
			kept[how] = new WeakReference[5];

			for (int k = 0; k < kept[how].Length; k++)
				kept[how][k] = Used(how, one, new Part());
		}

		InteropTests.Collect();
		string[] names = { "an object of C# that lives", "a static event", "a delegate that C# keeps", "a script's class for an object that lives", "a struct in the signature of a delegate" };

		for (int how = 0; how < kept.Length; how++)
			equal("an engine that is gone, and " + names[how], InteropTests.Alive(kept[how]) <= InteropTests.MayStay, true);

		one.Kept();
		Part.Tell(1);
		GC.KeepAlive(one);
		GC.KeepAlive(s_Lives);
	}

	static readonly List<object> s_Lives = new List<object>();

	[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
	static WeakReference Used(int how, Part one, Part other)
	{
		Engine engine = Make(how == 0 || how == 2 ? one : other);
		var witness = new Bag(); // the scripts hold it, so it is there as long as they are
		engine.Global.Set("witness", engine.Export(witness));

		if (how == 1) engine.Run("Part.onEverywhere(n => { p.n = n; })");
		if (how == 2) engine.Run("p.keep(() => { p.n++; })");
		if (how == 3) { s_Lives.Add(other = new Part()); engine.Attach(other, engine.Run("(class extends Part { all = [p]; })")); }
		if (how == 4) s_Lives.Add(engine.Run("v => v").To<Mover>());
		engine.Dispose();
		return new WeakReference(witness);
	}
}
