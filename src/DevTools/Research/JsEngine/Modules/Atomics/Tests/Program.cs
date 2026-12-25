// atomics-tests run FILE.js: runs a script with Atomics and prints its last value, as the program in ../../../Host does without it.
// atomics-tests check: what a script sees that waits, and what the limits do.
using System;
using System.IO;
using JsEngine;

static class Program
{
	static int s_Bad;

	static int Main(string[] args)
	{
		if (args.Length == 1 && args[0] == "check")
			return Check();

		if (args.Length != 2 || args[0] != "run")
		{
			Console.WriteLine("usage: atomics-tests run FILE.js | check");
			return 64;
		}

		using Engine engine = Make(120000, 0);

		try
		{
			JsValue v = engine.Run(File.ReadAllText(args[1]), Path.GetFileName(args[1]));
			Console.WriteLine(v.Type == JsType.Function ? v.Call().ToString() : v.ToString());
			return 0;
		}
		catch (JsException e)
		{
			Console.WriteLine(e.Message);
			return 1;
		}
	}

	static Engine Make(int time, long memory)
	{
		return new Engine(new EngineOptions { Libraries = { JsLibrary.BigIntegers, JsAtomics.Library }, Console = (level, text) => Console.WriteLine(text), TimeLimitMs = time, MemoryLimit = memory });
	}

	static void Is(string name, string got, string expected)
	{
		if (got == expected)
			return;

		s_Bad++;
		Console.WriteLine(name + ": " + got + " instead of " + expected);
	}

	static int Check()
	{
		using Engine engine = Make(5000, 0);
		string Seen() { engine.Tick(); return engine.Run("seen.splice(0).join()").AsString(); }
		engine.Run(@"var seen = [], a = new Int32Array(new SharedArrayBuffer(16)), big = new BigInt64Array(a.buffer);
			function wait(name, array, ...rest) { const r = Atomics.waitAsync(array, ...rest); if (r.async) r.value.then(v => seen.push(name + ' ' + v)); else seen.push(name + ' ' + r.value + ' at once'); }");

		engine.Run("wait('other', a, 0, 5); wait('no time', a, 0, 0, 0); wait('none left', a, 0, 0, -1); wait('first', a, 0, 0); wait('second', a, 0, 0, 1000); wait('beside', a, 1, 0, NaN); wait('late', a, 0, 0, 500)");
		Is("at once", Seen(), "other not-equal at once,no time timed-out at once,none left timed-out at once");
		engine.Tick(0.25);
		Is("nobody woke them", Seen(), "");
		Is("one", engine.Run("seen.push(Atomics.notify(a, 0, 1)); seen.pop()").ToString(), "1");
		Is("the first one first", Seen(), "first ok");
		engine.Tick(0.5);
		Is("the time of one", Seen(), "late timed-out");
		Is("the others there", engine.Run("Atomics.notify(a, 0)").ToString(), "1");
		Is("before its time", Seen(), "second ok");
		engine.Tick(5);
		Is("its timer finds nothing", Seen(), "");
		Is("a number of others", engine.Run("Atomics.notify(a, 1, NaN) + Atomics.notify(a, 2) + Atomics.notify(new Int32Array(a.buffer, 4), 0)").ToString(), "1"); // the same byte through another view
		Is("beside", Seen(), "beside ok");
		engine.Run("wait('big', big, 1, 0n); Atomics.store(big, 1, 7n); wait('big too', big, 1, 0n); Atomics.notify(big, 1)");
		Is("big integers", Seen(), "big too not-equal at once,big ok");
		engine.Run("(async () => { while (Atomics.load(a, 3) < 3) { const r = Atomics.waitAsync(a, 3, Atomics.load(a, 3)); seen.push('saw ' + Atomics.load(a, 3)); await r.value; } seen.push('done'); })()");

		for (int k = 0; k < 3; k++)
		{
			engine.Tick();
			engine.Run("Atomics.add(a, 3, 1); Atomics.notify(a, 3)");
		}

		Is("a loop that waits", Seen(), "saw 0,saw 1,saw 2,done");
		Is("the result", engine.Run("JSON.stringify([Atomics.waitAsync(a, 0, 1), Object.getOwnPropertyDescriptor(Atomics.waitAsync(a, 0, 0, 0), 'async')])").AsString(),
			"[{\"async\":false,\"value\":\"not-equal\"},{\"value\":false,\"writable\":true,\"enumerable\":true,\"configurable\":true}]");

		// The one thread may not block. The arguments come first.
		Is("wait", engine.Run("[() => Atomics.wait(a, 0, 0, 0), () => Atomics.wait(a, 0, 9), () => Atomics.wait(a, 0, 0, { valueOf() { throw new RangeError('mine'); } }), () => Atomics.wait(a, 4, 0)].map(f => { try { return f(); } catch (e) { return e.name; } }).join()").AsString(),
			"TypeError,TypeError,RangeError,RangeError");
		// V8 has a TypeError and false: here it is as the standard says.
		Is("shorter by an argument", engine.Run("(() => { const b = new ArrayBuffer(16, { maxByteLength: 32 }); try { return Atomics.store(new Int32Array(b), 3, { valueOf() { b.resize(8); return 1; } }); } catch (e) { return e.name; } })() + Atomics.isLockFree(4.5)").AsString(), "RangeErrortrue");
		Is("bytes for C#", engine.Run("Atomics.store(a, 0, 0x01020304); a.buffer").AsBytes().Slice(0, 4)[0].ToString(), "4");
		Is("nothing between two engines", Fails(() => { using Engine other = Make(5000, 0); other.Run("b => b.byteLength").Call(engine.Run("a.buffer")); }), "ArgumentException");

		// What waits, and a buffer, count for the memory limit. The engine lives on, and what waits can still be woken.
		foreach (string code in new[] { "while (true) Atomics.waitAsync(a, 0, 0)", "while (true) Atomics.waitAsync(a, 0, 0, 1e9)", "{ const all = []; while (true) all.push(new SharedArrayBuffer(1e6)); }", "new SharedArrayBuffer(1e9)",
			"const b = new SharedArrayBuffer(1, { maxByteLength: 2e9 }); b.grow(1e9)" })
		{
			using Engine small = Make(5000, 16 << 20);
			small.Run("var a = new Int32Array(new SharedArrayBuffer(16))");
			long before = GC.GetTotalMemory(true);
			Is(code, Fails(() => small.Run(code), "out of memory"), "limit");
			long held = GC.GetTotalMemory(true) - before >> 20;
			Is(code + ", MB held", held < 24 ? "few" : held.ToString(), "few");
			Is(code + ", after", small.Run("Atomics.notify(a, 0) > 10000").ToString(), code.Contains("waitAsync") ? "true" : "false");
		}

		using (Engine slow = Make(300, 0))
			Is("much to wake", Fails(() => slow.Run("var a = new Int32Array(new SharedArrayBuffer(16)); for (let k = 0; k < 20000; k++) Atomics.waitAsync(a, 0, 0); while (true) Atomics.notify(a, 1)")), "limit");

		Console.WriteLine(s_Bad == 0 ? "atomics: good" : s_Bad + " bad");
		return s_Bad == 0 ? 0 : 1;
	}

	static string Fails(Action what, string limit = "")
	{
		try
		{
			what();
			return "no error";
		}
		catch (JsException e)
		{
			return e.IsLimit && e.Message.Contains(limit) ? "limit" : e.Message;
		}
		catch (Exception e)
		{
			return e.GetType().Name;
		}
	}
}
