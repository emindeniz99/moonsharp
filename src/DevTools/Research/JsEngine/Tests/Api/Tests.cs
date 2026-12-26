using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using JsEngine;

static partial class Tests
{
	public static void RunAll()
	{
		foreach (MethodInfo m in typeof(Tests).GetMethods(BindingFlags.Static | BindingFlags.NonPublic).Where(m => m.GetParameters().Length == 0 && m.ReturnType == typeof(void)))
			Check.Run(m.Name, (Action)m.CreateDelegate(typeof(Action)));
	}

	static void ValuesGoInAndOut()
	{
		using var engine = new Engine();
		JsValue same = engine.Run("(x) => x"), kind = engine.Run("(x) => x === null ? 'null' : typeof x + ':' + String(x)");

		foreach (JsValue v in new JsValue[] { 1.5, -0.0, double.NaN, double.PositiveInfinity, "text", "", true, false, JsValue.Null, default })
			Check.That(same.Call(v).Equals(v) && same.Call(v).Type == v.Type, v.ToString());

		Check.Same("number:7", kind.Call(7).AsString());
		Check.Same("number:9007199254740992", kind.Call(9007199254740992L).AsString());
		Check.Same("undefined:undefined", kind.Call(default(JsValue)).AsString());
		Check.Same("null", kind.Call((string)null).AsString());
		Check.Same("number:NaN", kind.Call(BitConverter.Int64BitsToDouble(unchecked((long)0xFFFFFFFFFFFFFFFF))).AsString()); // the bits of an inner tag
		Check.Same("number:NaN", kind.Call(BitConverter.Int64BitsToDouble(unchecked((long)0xFFFC002100000000))).AsString());
		Check.Same(JsType.Undefined, default(JsValue).Type);
		Check.Same(new string('a', 1000), engine.Run("let long = ''; for (let i = 0; i < 1000; i++) long += 'a'; long").AsString()); // still in parts inside
		Check.Throws<InvalidCastException>(() => same.Call("5").AsNumber());
		Check.Throws<InvalidCastException>(() => default(JsValue).AsString());
		Check.Throws<InvalidCastException>(() => same.Call(1).AsBoolean());
	}

	// Registers and frames of calls that are over, and those that an async function saves while it waits.
	static void CallsThatAreOverHoldNothing()
	{
		using var engine = new Engine();
		engine.Run(@"
			var refs = [], alive = () => refs.filter(r => r.deref() !== undefined).length, never = new Promise(() => { });
			const make = () => { const o = { data: new Array(100).fill(1) }; refs.push(new WeakRef(o)); return o; }, use = o => o.data.length;
			const deep = (n, f) => n > 0 ? deep(n - 1, () => f()) : f();
			var waits = async () => { const sum = use(make()) + use(make()); [1].map(() => use(make())); await never; return sum; };
			var calls = () => { const o = make(); return deep(30, () => use(o)); };");

		foreach (string name in new[] { "waits", "calls" })
		{
			engine.Run("refs.length = 0; for (let k = 0; k < 10; k++) " + name + "(); 0");
			engine.Run("0");
			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();
			Check.Same(0.0, engine.Run("alive()").AsNumber());
		}
	}

	// In a job, below a function of the library: the stack grows while large objects are in it, and the array that it had before must not hold them.
	static void TheStackBeforeHoldsNothing()
	{
		using var engine = new Engine();
		GC.Collect();
		GC.WaitForPendingFinalizers();
		long before = GC.GetTotalMemory(true), held = long.MaxValue;
		engine.Global.Set("look", engine.NewFunction("look", a => { held = GC.GetTotalMemory(true) - before; return default; }));
		engine.Run(@"
			const grow = n => { const o = new Array(100000).fill(n); return n > 0 ? grow(n - 1) + o[0] : ((...x) => x.length)(...new Array(50000).fill(0)); };
			(async () => { await 0; [1].forEach(() => { grow(30); for (let i = 0; i < 100000; i++) ; look(); }); })();");
		engine.Tick();
		Check.That(held < 20 << 20, (held >> 20) + " MB");
	}

	static void Types()
	{
		using var engine = new Engine();
		Check.Same("Undefined Null Boolean Number String Symbol Object Object Function Function",
			string.Join(" ", new[] { "undefined", "null", "true", "1", "'a'", "Symbol('s')", "({})", "[]", "() => 1", "class A { }; A" }.Select(s => engine.Run("(0, " + s.Replace("class A { }; A", "class { }") + ")").Type)));
		Check.That(engine.Run("[]").IsArray && !engine.Run("({})").IsArray && !default(JsValue).IsArray, "IsArray");
		Check.That(JsValue.Null.IsNullish && default(JsValue).IsNullish && !((JsValue)0).IsNullish, "IsNullish");
	}

	static void EqualityAndText()
	{
		using var engine = new Engine();
		JsValue a = engine.Run("var o = { x: [1, 'a'] }; o"), b = engine.Run("o");
		Check.That(a.Equals(b) && a.GetHashCode() == b.GetHashCode() && !a.Equals(engine.NewObject()), "objects");
		Check.That(((JsValue)0).Equals(-0.0) && ((JsValue)0).GetHashCode() == ((JsValue)(-0.0)).GetHashCode(), "zeros");
		Check.That(!((JsValue)0).Equals(default) && !JsValue.Null.Equals(default) && !((JsValue)0).Equals(false) && !((JsValue)"1").Equals(1), "kinds");
		Check.Same("{ x: [ 1, 'a' ] }", a.ToString());
		Check.Same("undefined null true 1e+21 a", string.Join(" ", default(JsValue), JsValue.Null, (JsValue)true, (JsValue)1e21, (JsValue)"a"));
	}

	static void Properties()
	{
		using var engine = new Engine();
		JsValue o = engine.Run("({ a: 1, 5: 'five', get twice() { return this.a * 2; }, set twice(v) { this.a = v / 2; }, __proto__: { up: 3 } })");
		Check.Same(2.0, o.Get("twice").AsNumber());
		o.Set("twice", 10);
		Check.Same(5.0, o.Get("a").AsNumber());
		Check.Same("five", o.Get("5").AsString());
		Check.Same("five", o.Get(5).AsString());
		Check.Same(3.0, o.Get("up").AsNumber());
		Check.Same(JsType.Undefined, o.Get("nothing").Type);
		Check.Same("5,a,twice", string.Join(",", o.Keys()));
		JsValue list = engine.NewArray();
		list.Set(3, true);
		Check.Same(4.0, list.Get("length").AsNumber());
		Check.That(Check.Throws<JsException>(() => engine.Run("Object.freeze({ a: 1 })").Set("a", 2)).Message.Contains("read only"), "a frozen object");
		Check.Throws<InvalidOperationException>(() => ((JsValue)5).Get("a"));
		Check.Throws<InvalidOperationException>(() => o.Get("nothing").Get("more"));
		Check.Throws<ArgumentNullException>(() => o.Get(null));
		Check.Same(7.0, engine.Run("new Proxy({}, { get: (t, k) => k === 'x' ? 7 : 0 })").Get("x").AsNumber());
	}

	static void Calls()
	{
		using var engine = new Engine();
		JsValue list = engine.Run("(function () { return [arguments.length, this === undefined || this === globalThis, ...arguments].join(); })");
		Check.Same("0,true", list.Call().AsString());
		Check.Same("1,true,1", list.Call(1).AsString());
		Check.Same("2,true,1,a", list.Call(1, "a").AsString());
		Check.Same("3,true,1,a,true", list.Call(1, "a", true).AsString());
		Check.Same("5,true,1,2,3,4,5", list.Call(1, 2, 3, 4, 5).AsString());
		Check.Same("1,true,", list.Call(default(JsValue)).AsString());
		JsValue o = engine.Run("({ n: 5, add(...all) { return all.reduce((a, b) => a + b, this.n); }, get late() { return function (x) { return this.n * x; }; } })");
		Check.Same(5.0, o.Invoke("add").AsNumber());
		Check.Same(6.0, o.Invoke("add", 1).AsNumber());
		Check.Same(8.0, o.Invoke("add", 1, 2).AsNumber());
		Check.Same(11.0, o.Invoke("add", 1, 2, 3).AsNumber());
		Check.Same(15.0, o.Invoke("add", 1, 2, 3, 4).AsNumber());
		Check.Same(35.0, o.Invoke("late", 7).AsNumber()); // the getter runs while the arguments wait
		Check.That(Check.Throws<JsException>(() => o.Invoke("nothing")).Message.StartsWith("TypeError: nothing is not a function"), "no method");
		Check.That(Check.Throws<JsException>(() => o.Call()).Message.StartsWith("TypeError"), "no function");
		Check.That(Check.Throws<JsException>(() => engine.Run("class A { }; A").Call()).Message.Contains("without 'new'"), "a class");
		var many = new JsValue[3000];
		Check.Same(3000.0, engine.Run("(function () { return arguments.length; })").Call(many).AsNumber()); // more than the first stack has room for
	}

	static void FunctionsOfCSharp()
	{
		using var engine = new Engine();
		engine.Global.Set("f", engine.NewFunction("f", a => a.Count + ":" + a[0] + ":" + a[1].Type + ":" + a.This.Type));
		Check.Same("1:5:Undefined:Undefined f", engine.Run("'use strict'; f(5) + ' ' + f.name").AsString());
		Check.Same("0:undefined:Undefined:Object", engine.Run("({ f }).f()").AsString());

		// Into the script and out again, deep enough that the stack becomes another one
		JsValue down = default;
		engine.Global.Set("down", engine.NewFunction("down", a => down.Call(a[0])));
		down = engine.Run("(function (n) { const wide = [n, n, n]; return n === 0 ? 0 : wide.length - 2 + down(n - 1); })");
		Check.Same(90.0, down.Call(90).AsNumber());
		Check.That(Check.Throws<JsException>(() => down.Call(100000)).Message.StartsWith("RangeError"), "endless");
		Check.Same(3.0, down.Call(3).AsNumber());
		engine.Global.Set("grow", engine.NewFunction("grow", a => a.Engine.Run("(function r(n) { return n ? r(n - 1) : 7; })(3000)")));
		Check.Same(8.0, engine.Run("grow() + 1").AsNumber());
	}

	static void ErrorsOfCSharp()
	{
		using var engine = new Engine();
		engine.Global.Set("fail", engine.NewFunction("fail", a => throw new InvalidOperationException("no sound")));
		engine.Global.Set("through", engine.NewFunction("through", a => a[0].Call()));
		Check.Same("true no sound", engine.Run("try { fail(); } catch (e) { (e instanceof Error) + ' ' + e.message; }").AsString());
		JsException e1 = Check.Throws<JsException>(() => engine.Run("fail()", "a.js"));
		Check.That(e1.InnerException is InvalidOperationException && e1.Message == "Error: no sound (a.js:1:1)", e1.Message);
		// The same error object, not a new one, through C# and back
		Check.Same("true", engine.Run("const mine = new TypeError('m'); try { through(() => { throw mine; }); } catch (e) { String(e === mine); }").AsString());
		Check.Same("5", engine.Run("try { through(() => { throw 5; }); } catch (e) { String(e); }").AsString());
		Check.Same("Error x", engine.Run("try { through(() => { throw undefined; }); } catch (e) { 'Error x'; }").AsString());
		Check.Same(null, Check.Throws<JsException>(() => engine.Run("throw new Error('b')")).InnerException);
	}

	static void ErrorsHavePlaces()
	{
		using var engine = new Engine();
		JsException e = Check.Throws<JsException>(() => engine.Run("function f() {\n\tthrow new RangeError('far');\n}\nf();", "a.js"));
		Check.Same("RangeError: far|a.js|2|8|RangeError", e.ErrorText + "|" + e.FileName + "|" + e.Line + "|" + e.Column + "|" + e.Value.Get("name"));
		e = Check.Throws<JsException>(() => engine.Compile("let a = ;", "b.ts"));
		Check.Same("b.ts|1|9|Undefined|False", e.FileName + "|" + e.Line + "|" + e.Column + "|" + e.Value.Type + "|" + e.IsLimit);
		Check.That(e.ErrorText.StartsWith("SyntaxError: "), e.ErrorText);
		Check.Same(5.0, Check.Throws<JsException>(() => engine.Run("throw 5")).Value.AsNumber());
		e = Check.Throws<JsException>(() => engine.Run("import 'x';", "w.js"));
		Check.Same("w.js", e.FileName);
	}

	// Engines share nothing that changes, so each thread can have its own.
	static void EnginePerThread()
	{
		const string Script = @"
			import { twice } from 'lib';
			class A { #n = 1; bump() { return this.#n++; } *each() { yield* [1, 2, 3]; } }
			let s = import.meta.url, a = new A();
			for (let i = 0; i < 300; i++) {
				a.bump(); s += String.fromCharCode(97 + i % 26);
				if (i % 50 == 0) s = s.replace(/([a-c]+)(?=d)/gu, '<$1>') + JSON.stringify([...a.each(), i / 3]) + new Date(i * 1e9).toISOString() + eval('twice(i)') + (i * 1.1).toFixed(2) + '\u0131'.toUpperCase();
			}
			export default s + a.bump() + Object.keys({ x: 1, [s.length]: 2 }) + new Function('q', 'return q * 2')(4);";
		string Once()
		{
			using var engine = new Engine(new EngineOptions { ModuleLoader = (name, from) => new JsSource(name, name == "lib" ? "export const twice = n => n * 2;" : Script) });
			return engine.Import("main").Get("default").AsString();
		}

		string expected = Once();
		var wrong = new System.Collections.Concurrent.ConcurrentQueue<string>();
		var threads = Enumerable.Range(0, 8).Select(k => new System.Threading.Thread(() =>
		{
			for (int n = 0; n < 40; n++)
				try { if (Once() != expected) wrong.Enqueue("another text"); } catch (Exception e) { wrong.Enqueue(e.ToString()); }
		})).ToList();
		threads.ForEach(t => t.Start());
		threads.ForEach(t => t.Join());
		Check.That(wrong.IsEmpty, wrong.Count + " wrong, such as " + wrong.FirstOrDefault());

		// One engine on two threads: refused while a script runs, allowed after it.
		using var one = new Engine();
		Exception refused = null;
		one.Global.Set("other", one.NewFunction("other", a => { var t = new System.Threading.Thread(() => { try { one.Run("1"); } catch (Exception e) { refused = e; } }); t.Start(); t.Join(); return default; }));
		one.Run("other()");
		Check.That(refused is InvalidOperationException, "a second thread while the first one runs");
		string late = null;
		var next = new System.Threading.Thread(() => late = one.Run("'later'").AsString()); next.Start(); next.Join();
		Check.Same("later", late);
	}

	// What a host does at the wrong time ends in an exception with words, and the engine goes on. ../Robust does much more of it at random.
	static void WrongTime()
	{
		// UnhandledError disposes of the engine, and another error waits behind the first.
		Engine gone = null;
		int errors = 0;
		gone = new Engine(new EngineOptions { UnhandledError = e => { errors++; gone.Dispose(); } });
		gone.Run("Promise.reject(1); Promise.reject(2); setTimeout(() => { throw 3; }, 0);");
		gone.Tick(1);
		Check.Same(1, errors);
		Check.That(Check.Throws<ObjectDisposedException>(() => gone.Tick()).Message.Contains("Engine"), "after Dispose");

		using var engine = new Engine();
		using var ids = new Engine(new EngineOptions { Libraries = { JsLibrary.BigIntegers } });
		Check.Same("", string.Join(",", ids.Run("5n").Keys()));
		Check.That(Check.Throws<InvalidOperationException>(() => engine.Run("'ab'").Keys()).Message.Contains("ab and no object"), "the keys of a text");

		// The loader gives texts; it cannot import, not even what is being loaded just now.
		Engine loads = null;
		string words = "";
		loads = new Engine(new EngineOptions { ModuleLoader = (name, from) =>
		{
			if (name == "b")
			{
				words = Check.Throws<JsException>(() => loads.Import("a")).Message;
				Check.Same(3.0, loads.Run("1 + 2").AsNumber());
			}

			return new JsSource(name, name == "a" ? "import { b } from 'b'; export const a = b + 1;" : "export const b = 1;");
		} });
		Check.Same(2.0, loads.Import("a").Get("a").AsNumber());
		Check.That(words.StartsWith("Error: Cannot import 'a' while the module loader runs"), words);

		// A second thread while the first one reads a long script
		string big = string.Concat(Enumerable.Repeat("f(function (a) { return [a, a + 1, { b: a }].map(x => x + a).filter(y => y !== a); });\n", 20000));
		var reads = new System.Threading.Thread(() => engine.Compile(big));
		reads.Start();
		string refused = null;

		while (refused == null && reads.IsAlive)
			try { engine.Global.ToString(); engine.NewObject(); }
			catch (InvalidOperationException e) { refused = e.Message; }

		reads.Join();
		Check.That(refused == "another thread is using this engine" || refused != null && refused.StartsWith("Thread "), refused); // in Unity's editor and development builds it says which
	}

	// Math.floor is an instruction: not when another script has a Math of its own.
	static void AnotherMath()
	{
		using var engine = new Engine();
		engine.Run("var f = x => Math.floor(x); f(1.5)");
		Check.Same("1", engine.Run("f(1.5)").ToString());
		engine.Run("const Math = { floor: () => 'mine' };");
		Check.Same("mine", engine.Run("f(1.5)").ToString());
		using var host = new Engine();
		host.Run("var f = x => Math.floor(x); f(1.5)");
		host.Global.Get("Math").Set("floor", host.NewFunction("floor", a => "of C#"));
		Check.Same("of C#", host.Run("f(1.5)").ToString());
	}

	// The jump back that meets the limit is the place.
	static void PlaceOfALimit()
	{
		using var engine = new Engine(new EngineOptions { TimeLimitMs = 30 });
		JsException e = Check.Throws<JsException>(() => engine.Run("let a = 1;\n\nwhile (true)\n  a = a + 1;", "loop.js"));
		Check.That(e.Message.Contains("loop.js:3") || e.Message.Contains("loop.js:4"), e.Message);
	}

	static void ElementsOf64Bits()
	{
		const string Names = "[typeof ArrayBuffer, typeof BigInt64Array, typeof BigUint64Array, 'getBigInt64' in (globalThis.DataView || Object).prototype].join()";
		JsLibrary views = JsLibrary.TypedArrays, big = JsLibrary.BigIntegers;

		string Of(params JsLibrary[] libraries)
		{
			var options = new EngineOptions();

			foreach (JsLibrary l in libraries)
				options.Libraries.Add(l);

			using var engine = new Engine(options);
			return engine.Run(Names).AsString() + (engine.Run("typeof BigInt64Array").AsString() == "function" ? engine.Run("new BigInt64Array([-5n]).join()").AsString() : "");
		}

		Check.Same("undefined,undefined,undefined,false", Of());
		Check.Same("undefined,undefined,undefined,false", Of(big));
		Check.Same("function,undefined,undefined,false", Of(views));
		Check.Same("function,function,function,true-5", Of(views, big));
		Check.Same("function,function,function,true-5", Of(big, views));
		Check.Same("function,function,function,true-5", Of(big, views, big, views));
	}

	static void Limits()
	{
		using var engine = new Engine(new EngineOptions { TimeLimitMs = 50, MemoryLimit = 4000000 });
		Check.That(Check.Throws<JsException>(() => engine.Run("while (true) { }")).IsLimit, "time");
		Check.That(Check.Throws<JsException>(() => engine.Run("{ const a = []; while (true) a.push({ }); }")).IsLimit, "memory");
		Check.That(!Check.Throws<JsException>(() => engine.Run("throw 1")).IsLimit, "neither");
		Check.Same(3.0, engine.Run("1 + 2").AsNumber()); // it goes on working
		engine.Global.Set("inner", engine.NewFunction("inner", a => { try { a[0].Call(); } catch (JsException) { } return 1; }));
		Check.That(Check.Throws<JsException>(() => engine.Run("while (true) inner(() => { while (true) { } });")).IsLimit, "C# that swallows the limit");
		engine.Run("Object.defineProperty(globalThis, 'slow', { get() { while (true) { } } })");
		Check.That(Check.Throws<JsException>(() => engine.Global.Get("slow")).IsLimit, "a getter");
		engine.Run("setTimeout(() => { while (true) { } }, 0); Promise.resolve().then(() => { while (true) { } });");
		Check.That(Check.Throws<JsException>(() => engine.Tick()).IsLimit, "a job");
		Check.That(Check.Throws<JsException>(() => engine.Run("while (true) setTimeout(() => 1, 1e9);")).IsLimit, "timers are memory");
	}

	// The limit is for a call of C#, however many timers are due in it, and no timer pays for the one before it.
	// A function of C# that catches everything does not free the script from its limit.
	static void CaughtLimits()
	{
		using var engine = new Engine(new EngineOptions { TimeLimitMs = 50, MemoryLimit = 10000000 });
		int caught = 0;
		engine.Global.Set("quietly", engine.NewFunction("quietly", a =>
		{
			try { a[0].Call(); } catch (JsException) { caught++; }
			return default(JsValue);
		}));
		var watch = System.Diagnostics.Stopwatch.StartNew();

		foreach (string inner in new[] { "while (true) { }", "const a = []; while (true) a.push({});" })
		{
			JsException e = null;

			try { engine.Run("while (true) quietly(() => { " + inner + " })"); }
			catch (JsException thrown) { e = thrown; }

			Check.That(e != null && e.IsLimit, inner);
		}

		Check.That(watch.ElapsedMilliseconds < 3000, "it took " + watch.ElapsedMilliseconds + " ms");
		Check.Same("2|3", caught + "|" + engine.Run("let n = 0; quietly(() => { n = 3; null.x; }); n").AsNumber()); // and the next call is a new one
	}

	// Only C# holds the object, and no script can reach it: its names are still those that a script asks for later.
	// A phone that was busy for a moment: the same import works the next time, also of what others import.
	static void ALimitInAnImport()
	{
		int busy = 0;
		using var engine = new Engine(new EngineOptions { TimeLimitMs = 50, ModuleLoader = (name, from) => new JsSource(name, name == "main"
			? "import { a } from 'part'; export const b = a + 1;" : "globalThis.runs = (globalThis.runs ?? 0) + 1; while (busy()) {} export let a = 1; a++;") });
		engine.Global.Set("busy", engine.NewFunction("busy", x => busy-- > 0));

		foreach (string name in new[] { "part", "main", "main" })
		{
			busy = int.MaxValue;
			Check.That(Check.Throws<JsException>(() => engine.Import(name)).IsLimit, name);
		}

		busy = 0;
		Check.Same(3.0, engine.Import("main").Get("b").AsNumber());
		Check.Same(2.0, engine.Import("part").Get("a").AsNumber());
		Check.Same(4.0, engine.Run("runs").AsNumber());
	}

	static void NamesThatOnlyHostsHold()
	{
		using var engine = new Engine();
		JsValue one = engine.Run("({ ['only' + 'C#']: 1, ['made' + 2]: { ['in' + 'side']: 3 } })"), many = engine.Run("(function (n) { for (let k = 0; k < n; k++) ({})['name' + k + Math.random()] = k; })");
		JsValue read = engine.Run("(o, a, b, c, d) => [o[a + b], o['ma' + 'de2'][c + d], Object.keys(o).join()].join('|')");

		for (int k = 0; k < 4; k++)
		{
			many.Call(30000);
			GC.Collect();
			GC.WaitForPendingFinalizers();
		}

		Check.Same("1|3|onlyC#,made2", read.Call(one, "on", "lyC#", "in", "side").AsString());
	}

	// To read a text is work for the limits too, before a line of it runs.
	static void LimitsForLongTexts()
	{
		string calls = "a.b(c + 1);", one = string.Concat(Enumerable.Repeat(calls, 300000)), functions = string.Concat(Enumerable.Range(0, 200000).Select(k => "function f" + k + "(a) { return a + 1; }\n"));

		foreach (string text in new[] { one, functions, "/* */".PadRight(5) + string.Concat(Enumerable.Repeat("[1,x],", 1000000)) })
			foreach (bool isTime in new[] { true, false })
			{
				using var engine = new Engine(new EngineOptions { TimeLimitMs = isTime ? 30 : 0, MemoryLimit = isTime ? 0 : 20000000, ModuleLoader = (name, from) => new JsSource(name, text) });

				foreach (Action what in new Action[] { () => engine.Compile(text), () => engine.Run(text, "long.ts"), () => engine.Import("long.js") })
				{
					var watch = System.Diagnostics.Stopwatch.StartNew();
					JsException e = null;
					try { what(); } catch (JsException thrown) { e = thrown; }
					Check.Same(isTime ? "Error: the time limit is over" : "RangeError: out of memory", e == null ? "no error" : e.Message.Split(" (")[0]);
					Check.That(e.IsLimit, "a limit");
					Check.That(watch.ElapsedMilliseconds < 500, "it took " + watch.ElapsedMilliseconds + " ms");
				}

				Check.Same("3", engine.Run("1 + 2") + "");
			}
	}

#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || JSENGINE_DEBUGGER
	// The profiler has a thread, which is not what holds the engine.
	static void ForgottenProfiles()
	{
		WeakReference[] Forget()
		{
			return Enumerable.Range(0, 3).Select(k =>
			{
				var engine = new Engine();
				var held = new object[1];
				engine.Global.Set("f", engine.NewFunction("f", c => { held[0] = held; return default; }));
				engine.StartProfiling();
				engine.Run("let s = 0; for (let k = 0; k < 100000; k++) s += k;");
				return new WeakReference(held);
			}).ToArray();
		}

		WeakReference[] all = Forget();
		var watch = System.Diagnostics.Stopwatch.StartNew();

		while (all.Any(w => w.IsAlive) && watch.ElapsedMilliseconds < 5000)
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
			System.Threading.Thread.Sleep(2);
		}

#if ENABLE_IL2CPP // its collector takes what ended calls left on the stack for objects: one can seem held
		Check.That(all.Count(w => w.IsAlive) < 2, "forgotten profiles that stay");
#else
		Check.Same(0, all.Count(w => w.IsAlive));
#endif
	}
#endif

	// C# can keep the error of a limit and throw it in a later call: a script does not catch it there either.
	static void LimitThrownLater()
	{
		using var engine = new Engine(new EngineOptions { TimeLimitMs = 50 });
		JsException kept = null;

		try { engine.Run("while (true) { }"); }
		catch (JsException e) { kept = e; }

		engine.Global.Set("again", engine.NewFunction("again", a => throw kept));
		JsException later = null;

		try { engine.Run("try { again(); } catch { 'caught'; }"); }
		catch (JsException e) { later = e; }

		Check.That(kept.IsLimit && later != null && later.IsLimit, "the limit is told again");
		Check.Same("3", engine.Run("1 + 2").ToString());
	}

	// As TypeScript 5.9.3 has it: a static field without a value comes after the decorators of the class, and with declare there is none.
	static void DecoratorsOfAClass()
	{
		foreach (string declare in new[] { "", "declare " })
		{
			using var engine = new Engine();
			Check.Same("class Unit,method hit,field life / 6 11 " + (declare == "" ? "undefined" : "seen"), engine.Run(@"
				const told = [], tell = (v, c) => { told.push(c.kind + ' ' + c.name); };
				const plus = (v, c) => { tell(v, c); return c.kind === 'method' ? function () { return v.call(this) + 1; } : x => x + 1; };
				const seen = (v, c) => { told.unshift(c.kind + ' ' + c.name); v.mark = 'seen'; };
				@seen class Unit { @plus hit() { return 5; } @plus life = 10; " + declare + @"static mark: string; }
				const u = new Unit(); `${told} / ${u.hit()} ${u.life} ${Unit.mark}`", "unit.ts").ToString());
		}
	}

#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || JSENGINE_DEBUGGER
	// The loop stands behind more than 32,767 instructions, which take no time.
	static void ProfileOfALongFunction()
	{
		using var engine = new Engine();
		JsProfile profile = engine.StartProfiling();
		engine.Run("(function () { let s = 0;\n" + string.Concat(Enumerable.Repeat("s = s + 1 | 0; ", 20000)) + "\nfor (let k = 0; k < 5000000; k++)\ns += k % 7;\nreturn s; })()");
		profile.Stop();
		var lines = System.Text.RegularExpressions.Regex.Matches(profile.ToCpuProfile(), "\"line\":([0-9]+),\"ticks\":([0-9]+)").Select(m => (Line: int.Parse(m.Groups[1].Value), Ticks: int.Parse(m.Groups[2].Value))).ToArray();
		int all = lines.Sum(l => l.Ticks), before = lines.Where(l => l.Line < 3).Sum(l => l.Ticks);
		Check.Same("at most a tenth before the loop", all > 20 && before * 10 <= all ? "at most a tenth before the loop" : before + " of " + all);
	}
#endif

	static void TimersInTime()
	{
		var errors = new List<string>();
		using var engine = new Engine(new EngineOptions { TimeLimitMs = 50, UnhandledError = e => errors.Add(e.IsLimit + "") });
		engine.Run("var log = ''; for (let k = 0; k < 40; k++) setTimeout(() => { while (true) { } }, 0); setTimeout(() => log += 'late', 0);");
		var watch = System.Diagnostics.Stopwatch.StartNew();
		engine.Tick();
		Check.That(watch.ElapsedMilliseconds < 1000, "one Tick took " + watch.ElapsedMilliseconds + " ms");
		Check.Same("True", string.Join(",", errors));

		for (int k = 0; k < 100 && engine.Global.Get("log").AsString() == ""; k++)
			engine.Tick();

		Check.Same("late|40", engine.Global.Get("log").AsString() + "|" + errors.Count);

		// None of them is long, and all together are.
		engine.Run("var n = 0; for (let k = 0; k < 100; k++) setTimeout(() => { n++; for (let i = 0; i < 300000; i++) { } }, 0);");
		engine.Tick();
		Check.That(engine.Global.Get("n").AsNumber() < 100, "some of them wait");

		for (int k = 0; k < 1000 && engine.Global.Get("n").AsNumber() < 100; k++)
			engine.Tick();

		Check.Same("100|40", engine.Global.Get("n").AsNumber() + "|" + errors.Count);

		// What a host does about an error has its own time.
		var after = new List<string>();
		Engine second = null;
		second = new Engine(new EngineOptions { TimeLimitMs = 50, UnhandledError = e => after.Add(second.Run("let s = 0; for (let k = 0; k < 100000; k++) s += k; s").AsNumber() + "") });
		second.Run("setTimeout(() => { while (true) { } }, 0);");
		second.Tick();
		Check.Same("4999950000", string.Join(",", after));

		// An exception of the host in the middle of it
		using var third = new Engine(new EngineOptions { TimeLimitMs = 50, UnhandledError = e => throw new InvalidOperationException("the host") });
		third.Run("setTimeout(() => { throw 1; }, 0);");
		Check.Throws<InvalidOperationException>(() => third.Tick());
		System.Threading.Thread.Sleep(60);
		Check.Same(4999950000.0, third.Run("let s = 0; for (let k = 0; k < 100000; k++) s += k; s").AsNumber());

		// Many timers that are due together
		using var many = new Engine();
		many.Run("var n = 0; for (let k = 0; k < 200000; k++) setTimeout(() => n++, k % 7);");
		watch.Restart();
		many.Tick(1);
		Check.Same(200000.0, many.Global.Get("n").AsNumber());
		Check.That(watch.ElapsedMilliseconds < 1500, "200,000 timers took " + watch.ElapsedMilliseconds + " ms");
	}

	static void Timers()
	{
		var errors = new List<string>();
		using var engine = new Engine(new EngineOptions { UnhandledError = e => errors.Add(e.ErrorText) });
		engine.Run(@"var log = '';
			setTimeout((a, b) => log += a + b, 100, 'x', 'y'); setTimeout(() => log += '1', 0); setTimeout(() => log += '2');
			const gone = setTimeout(() => log += 'gone', 10); clearTimeout(gone); clearTimeout(undefined); clearTimeout(12345);
			let n = 0; const every = setInterval(() => { log += 'i'; if (++n === 3) clearInterval(every); }, 50);
			setTimeout(() => { log += 'a'; Promise.resolve().then(() => log += 'b'); setTimeout(() => log += 'd', 0); }, 20); setTimeout(() => log += 'c', 20);");
		Func<string> log = () => engine.Global.Get("log").AsString();
		Check.Same("", log());
		engine.Tick();
		Check.Same("12", log());
		engine.Tick(0.02);
		Check.Same("12abc", log()); // the promise before the next timer, and the new timer a frame later
		engine.Tick();
		Check.Same("12abcd", log());
		engine.Tick(1); // a long frame: each interval once
		Check.Same("12abcdixy", log());
		engine.Tick(double.NaN);
		engine.Tick(-5);
		Check.Same("12abcdixyi", log()); // once more for all that it missed, and not once for each
		engine.Tick(1);
		engine.Tick(1);
		Check.Same("12abcdixyii", log());
		engine.Run("setTimeout(() => { throw new Error('one'); }, 0); setTimeout(() => log += 'after', 0); setTimeout(5, 0)".Replace("setTimeout(5, 0)", "1"));
		engine.Tick();
		Check.Same("Error: one", string.Join(",", errors));
		Check.That(log().EndsWith("after"), "the timers after a wrong one");
		Check.That(Check.Throws<JsException>(() => engine.Run("setTimeout('text', 0)")).ErrorText.StartsWith("TypeError"), "a text is no function");
	}

	static void Bytes()
	{
		using var engine = new Engine(new EngineOptions { Libraries = { JsLibrary.TypedArrays }, MemoryLimit = 1 << 20 });
		var packet = new byte[] { 9, 1, 0, 0, 0, 200, 9 };
		JsValue view = engine.NewBytes(new ArraySegment<byte>(packet, 1, 5));
		JsValue read = engine.Run("b => { const d = new DataView(b.buffer, b.byteOffset, b.byteLength); b[4]++; return [b instanceof Uint8Array, b.length, d.getInt32(0, true), d.getUint8(4)].join(); }");
		Check.Same("true,5,1,201", read.Call(view).AsString());
		Check.Same((byte)201, packet[5]); // the same memory
		packet[1] = 2;
		Check.Same(2.0, view.Get(0).AsNumber());
		Check.Same(packet, view.AsBytes().Array);
		Check.Same("9,2,0,0,0,201,9", string.Join(",", engine.Run("b => b.buffer").Call(view).AsBytes()));
		Check.Same(3, engine.NewBytes(new byte[3]).AsBytes().Count);

		// What a script packs: 5 bits, 3 bits and a short
		Check.Same("171,2,1", string.Join(",", engine.Run("const out = new DataView(new ArrayBuffer(8), 2, 3); out.setUint8(0, 11 | 5 << 5); out.setUint16(1, 258, true); out").AsBytes().ToArray()));
		Check.Same("0,0,128,63", string.Join(",", engine.Run("new Float32Array([5, 1, 7]).subarray(1, 2)").AsBytes()));
		Check.Throws<InvalidCastException>(() => engine.Run("[1, 2]").AsBytes());
		Check.Throws<InvalidCastException>(() => engine.Run("const gone = new ArrayBuffer(4); gone.transfer(); gone").AsBytes());
		Check.Throws<ArgumentNullException>(() => engine.NewBytes(null));
		Check.That(Check.Throws<InvalidOperationException>(() => new Engine().NewBytes(packet)).Message.Contains("TypedArrays"), "the message");

		// They count as memory: what makes only garbage goes well without them.
		const string garbage = "for (let k = 0, a; k < 50000; k++) a = [k]; 1";
		Check.Same(1.0, engine.Run(garbage).AsNumber());
		engine.Global.Set("much", engine.NewBytes(new byte[2 << 20]));
		Check.That(Check.Throws<JsException>(() => engine.Run(garbage)).IsLimit, "the limit");
	}

	static void BigIntegers()
	{
		using var engine = new Engine(new EngineOptions { Libraries = { JsLibrary.BigIntegers } });
		JsValue id = engine.Run("9007199254740993n");
		Check.Same(JsType.BigInt, id.Type);
		Check.Same("9007199254740993n", id.ToString());
		Check.Same("9007199254740993", engine.Run("String").Call(id).AsString());
		Check.That(id.Equals(engine.Run("BigInt").Call("9007199254740993")) && !id.Equals(9007199254740992.0), "equal");
		Check.Throws<InvalidCastException>(() => id.AsNumber());
		Check.Throws<JsException>(() => new Engine().Run("1n"));
	}

	static void DeterministicMath()
	{
		using var engine = new Engine(new EngineOptions { Libraries = { JsDeterministicMath.Library } });
		const string Code = "[Math.sin(2.5), Math.cos(0.1), Math.exp(1.7), Math.log(3), Math.atan2(0.8, 3), 1.1 ** 10, 7 * Math.pow(10, -5)].join()";
		Check.Same("0.5984721441039564,0.9950041652780257,5.473947391727199,1.0986122886681096,0.26060239174734096,2.5937424601000023,0.00007000000000000001", engine.Run(Code).AsString()); // as in Node; glibc, for one, has other last digits
		Check.Same(2.0, engine.Run("Math.pow.length").AsNumber());
	}

#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || JSENGINE_DEBUGGER
	static void Debugger()
	{
		var engine = new Engine();
		int port = engine.StartDebugger();
		Check.Throws<InvalidOperationException>(() => engine.StartDebugger());
		Check.Same(false, engine.WaitForDebugger(1));
		var client = new System.Net.Sockets.TcpClient("127.0.0.1", port);
		Check.Same(3.0, engine.Run("1 + 2").AsNumber()); // nobody has said what is to stop
		client.Close();
		engine.Dispose();
		Check.Throws<System.Net.Sockets.SocketException>(() => new System.Net.Sockets.TcpClient("127.0.0.1", port));
	}
#else
	static void Debugger()
	{
		using var engine = new Engine();
		Check.That(Check.Throws<NotSupportedException>(() => engine.StartDebugger()).Message.Contains("Project Settings > JavaScript Engine"), "where the tick is");
		Check.Throws<NotSupportedException>(() => engine.StartProfiling());
		Check.Throws<NotSupportedException>(() => new Engine(new EngineOptions { HotReload = true }).Reload("m"));
	}
#endif

	static void Finalizers()
	{
		using var engine = new Engine();
		engine.Run("var gone = ''; const registry = new FinalizationRegistry(name => { gone += name; }); (function () { for (let i = 0; i < 50; i++) registry.register({ i }, '.'); })();");

		for (int k = 0; k < 20 && engine.Global.Get("gone").AsString().Length < 40; k++)
		{
			GC.Collect();
			engine.Tick(); // no job waits
		}

		Check.That(engine.Global.Get("gone").AsString().Length >= 40, "cleanups in Tick");
	}

	static void Unhandled()
	{
		var errors = new List<string>();
		using var engine = new Engine(new EngineOptions { UnhandledError = e => errors.Add(e.ErrorText) });
		engine.Run("Promise.reject(new Error('nobody')); Promise.reject(1).catch(() => { });");
		Check.Same(0, errors.Count);
		engine.Tick();
		Check.Same("Error: nobody", string.Join(",", errors));
		JsValue asked = engine.Run("Promise.reject(new Error('asked'))");
		Check.Same("Error: asked", Check.Throws<JsException>(() => asked.TryGetResult(out _)).ErrorText);
		engine.Tick();
		Check.Same(1, errors.Count);

		using var second = new Engine();
		second.Run("var after = 0; Promise.reject(new Error('one')); Promise.reject(new Error('two')); setTimeout(() => after = 1, 0);");
		Check.Same("Error: one", Check.Throws<JsException>(() => second.Tick()).ErrorText);
		Check.Same(1.0, second.Global.Get("after").AsNumber()); // the rest of the frame was done
	}

	static void Promises()
	{
		using var engine = new Engine();
		JsPromise p = engine.NewPromise();
		engine.Global.Set("p", p.Value);
		JsValue sum = engine.Run("(async () => (await p) + 1)()");
		JsValue result;
		Check.That(!sum.TryGetResult(out result), "waits");
		engine.Tick();
		Check.That(!sum.TryGetResult(out result), "still waits");
		p.Resolve(4);
		p.Resolve(5);
		p.Reject("late");
		Check.That(!sum.TryGetResult(out result), "only in Tick");
		engine.Tick();
		Check.That(sum.TryGetResult(out result) && result.AsNumber() == 5, result.ToString());
		p = engine.NewPromise();
		engine.Global.Set("q", p.Value);
		JsValue failed = engine.Run("(async () => { try { await q; } catch (e) { return (e instanceof Error) + e.message; } })()");
		p.Reject("no net");
		engine.Tick();
		Check.That(failed.TryGetResult(out result) && result.AsString() == "trueno net", result.ToString());
		Check.That(((JsValue)5).TryGetResult(out result) && result.AsNumber() == 5, "a value that is no promise");
		Check.That(default(JsValue).TryGetResult(out result) && result.Type == JsType.Undefined, "undefined");
	}

	// Modules that import one another, when one of them cannot be loaded or there are very many.
	static void WrongModules()
	{
		var files = new Dictionary<string, string> { ["m"] = "import 'a'; import 'missing'; export const m = 1;", ["a"] = "import 'm'; export const a = 2;", ["n"] = "import 'b'; import 'throws';", ["b"] = "import 'n'; export const b = 3;" };
		using var engine = new Engine(new EngineOptions
		{
			ModuleLoader = (name, from) => name == "throws" ? throw new TimeoutException("disk") : files.ContainsKey(name) ? new JsSource(name, files[name])
				: name.StartsWith("deep") ? new JsSource(name, name == "deep0" ? "export const x = 1;" : "export * from 'deep" + (int.Parse(name.Substring(4)) - 1) + "';") : null
		});

		// The first one that fails leaves no half of a module for the second.
		foreach (string name in new[] { "m", "a", "m", "a" })
			Check.That(Check.Throws<JsException>(() => engine.Import(name)).ErrorText.Contains("Cannot find module 'missing'"), name);

		foreach (string name in new[] { "n", "b", "n", "b" })
			Check.Throws<TimeoutException>(() => engine.Import(name));

		// One that was in the middle of its text runs again.
		files["half"] = "import('throws'); export const h = 1;";

		for (int k = 0; k < 2; k++)
			Check.Throws<TimeoutException>(() => engine.Import("half"));

		files["missing"] = "export const x = 1;";
		Check.Same(2.0, engine.Import("a").Get("a").AsNumber());
		Check.Same(1.0, engine.Import("m").Get("m").AsNumber());
		Check.Same(1.0, engine.Import("deep300").Get("x").AsNumber());
		Check.That(Check.Throws<JsException>(() => engine.Import("deep100000")).ErrorText.StartsWith("RangeError: More than"), "a chain without an end");
	}

	static void Modules()
	{
		var files = new Dictionary<string, string>
		{
			["a.js"] = "import { n } from 'b.ts'; globalThis.runs = (globalThis.runs || 0) + 1; export const twice = n * 2;", ["b.ts"] = "export const n: number = 21;",
			["wait.js"] = "export const got = await globalThis.gate;", ["wrong.js"] = "export const x = 1;\nmissing();", ["syntax.js"] = "let = ;", ["no.js"] = "import 'nowhere.js'",
		};
		var asked = new List<string>();
		using var engine = new Engine(new EngineOptions
		{
			ModuleLoader = (s, from) => { asked.Add(from + ">" + s); return s == "bad" ? throw new TimeoutException("disk") : files.TryGetValue(s, out string code) ? new JsSource(s, code) : null; }
		});
		Check.Same(42.0, engine.Import("a.js").Get("twice").AsNumber());
		Check.Same(">a.js,a.js>b.ts", string.Join(",", asked));
		engine.Import("a.js");
		Check.Same(1.0, engine.Global.Get("runs").AsNumber());
		JsPromise gate = engine.NewPromise();
		engine.Global.Set("gate", gate.Value);
		JsValue waits = engine.Import("wait.js"), result;
		Check.That(!waits.TryGetResult(out result), "waits at its top");
		gate.Resolve("open");
		engine.Tick();
		Check.That(waits.TryGetResult(out result) && result.Get("got").AsString() == "open", result.ToString());
		JsException e = Check.Throws<JsException>(() => engine.Import("wrong.js"));
		Check.Same("wrong.js:2", e.FileName + ":" + e.Line);
		Check.That(Check.Throws<JsException>(() => engine.Import("syntax.js")).Message.Contains("syntax.js:1"), "syntax");
		Check.That(Check.Throws<JsException>(() => engine.Import("no.js")).Message.Contains("nowhere.js"), "not found");
		engine.Tick(); // none of them is unhandled as well
		// An exception of the loader itself comes out as it is, and the engine is whole after it
		Check.Throws<TimeoutException>(() => engine.Import("bad"));
		Check.Same(42.0, engine.Import("a.js").Get("twice").AsNumber());
		Check.That(Check.Throws<JsException>(() => new Engine().Import("a.js")).Message.Contains("Cannot find module"), "no loader");
	}

	static void ConsoleThatThrows()
	{
		bool throws = true;
		using var engine = new Engine(new EngineOptions { Console = (level, text) => { if (throws) throw new TimeoutException("full"); } });
		Check.Throws<TimeoutException>(() => engine.Run("function f(n) { if (n) return f(n - 1); console.log(1); } [1, 2].map(() => f(5));"));
		Check.Throws<TimeoutException>(() => engine.Run("var a = [{ toString() { console.log(1); return 'x'; } }]; a.join();"));
		throws = false;
		Check.Same("x", engine.Run("a.join()").AsString());
		Check.Same(3.0, engine.Run("[1, 2].reduce((a, b) => a + b)").AsNumber());
	}

	static void OptionsReachTheEngine()
	{
		using var engine = new Engine(new EngineOptions { TimeZoneMinutes = 180, TimeZoneName = "Here", RandomSeed = 5 });
		using var again = new Engine(new EngineOptions { RandomSeed = 5 });
		Check.Same("Thu Jan 01 1970 03:00:00 GMT+0300 (Here)", engine.Run("String(new Date(0))").AsString());
		Check.Same(engine.Run("Math.random()").AsNumber(), again.Run("Math.random()").AsNumber());
		Check.Same("undefined", engine.Run("typeof Uint8Array").AsString());
		Check.Throws<ArgumentNullException>(() => new Engine(null));
		var level = ConsoleLevel.Debug;
		using var speaks = new Engine(new EngineOptions { Console = (l, text) => level = l });
		speaks.Run("console.warn(1)");
		Check.Same(ConsoleLevel.Warn, level);
	}

	static void Scripts()
	{
		using var engine = new Engine();
		engine.Run("const secret = 5; class A { static x = 6; } var open = 7;");
		Check.Same("Undefined Undefined Number", engine.Global.Get("secret").Type + " " + engine.Global.Get("A").Type + " " + engine.Global.Get("open").Type);
		Check.Same(11.0, engine.Run("secret + A.x").AsNumber());
		CompiledScript script = engine.Compile("let once = 1; const f = () => once++; f(); once");
		Check.Same(2.0, script.Run().AsNumber());
		Check.Same(2.0, script.Run().AsNumber());
		Check.That(Check.Throws<JsException>(() => engine.Run("let secret = 1")).ErrorText.Contains("already been declared"), "twice");
	}

	static void EnginesAreApart()
	{
		using var one = new Engine();
		using var two = new Engine();
		JsValue o = one.NewObject();
		Check.Throws<ArgumentException>(() => two.Global.Set("o", o));
		Check.Throws<ArgumentException>(() => two.Run("(x) => x").Call(o));
		two.Global.Set("fromOne", two.NewFunction("fromOne", a => o));
		Check.That(Check.Throws<JsException>(() => two.Run("fromOne()")).InnerException is ArgumentException, "a result of another engine");
		two.Global.Set("runOne", two.NewFunction("runOne", a => one.Run("throw new TypeError('of one')")));
		Check.Same("Error: TypeError: of one", two.Run("try { runOne(); } catch (e) { String(e).slice(0, 24); }").AsString());
		Check.Same(3.0, two.Run("1 + 2").AsNumber());
	}

	static void Disposed()
	{
		var engine = new Engine();
		JsValue f = engine.Run("var f = () => 1; f"), text = engine.Run("'text'");
		CompiledScript script = engine.Compile("1");
		engine.Global.Set("end", engine.NewFunction("end", a => { a.Engine.Dispose(); return default; }));
		Check.That(Check.Throws<JsException>(() => engine.Run("end()")).InnerException is InvalidOperationException, "while it runs");
		engine.Dispose();
		engine.Dispose();
		Check.Same("text", text.AsString());
		Check.That(f.ToString().Length > 0 && f.Equals(f), "ToString for a debugger");

		foreach (Action a in new Action[] { () => f.Call(), () => f.Get("x"), () => f.Keys(), () => engine.Run("1"), () => engine.Tick(), () => script.Run(), () => { var g = engine.Global; }, () => engine.NewObject(), () => engine.NewPromise(), () => engine.NewFunction("a", x => 1) })
			Check.Throws<ObjectDisposedException>(a);

		// By the handler of an error, in the middle of a Tick
		Engine last = null;
		last = new Engine(new EngineOptions { UnhandledError = e => last.Dispose() });
		last.Run("setTimeout(() => { throw 1; }, 0); setTimeout(() => { throw 2; }, 0);");
		last.Tick();
		Check.Throws<ObjectDisposedException>(() => last.Tick());
	}

	// The ways that API.md gives for what is left out.
	static void OtherWays()
	{
		using var engine = new Engine();
		engine.Run("class Player { constructor(name) { this.name = name; } }");
		Check.Same("Ada", engine.Run("(...a) => new Player(...a)").Call("Ada").Get("name").AsString());
		JsValue o = engine.Run("({ name: 1, b: 2 })");
		engine.Global.Get("Reflect").Invoke("deleteProperty", o, "name");
		Check.Same("b", string.Join(",", o.Keys()));
		engine.Run("delete globalThis.eval; delete (() => 1).__proto__.constructor; delete globalThis.Function");
		Check.Same("undefined undefined true", engine.Run("typeof eval + ' ' + typeof Function + ' ' + ((() => 1).constructor === Object)").AsString());
	}

	static void Threads()
	{
		using var engine = new Engine();
		using ManualResetEventSlim inside = new ManualResetEventSlim(), leave = new ManualResetEventSlim();
		engine.Global.Set("stay", engine.NewFunction("stay", a => { inside.Set(); leave.Wait(); return 5; }));
		double got = 0;
		var other = new Thread(() => got = engine.Run("stay()").AsNumber());
		other.Start();
		inside.Wait();
		Check.Throws<InvalidOperationException>(() => engine.Run("1"));
		Check.Throws<InvalidOperationException>(() => engine.Dispose());
		leave.Set();
		other.Join();
		Check.Same(5.0, got);
		Check.Same(1.0, engine.Run("1").AsNumber()); // and here again, one after the other
	}

	// An error that a script catches is a value and a jump. A .NET exception takes 10 us as IL2CPP code, and 30 with Unity 2022.3, which looks for its own address again for each
	// method on the stack. .NET tells about each one that is thrown, also when the engine catches it.
	static void ErrorsThatScriptsCatchAreNoExceptions()
	{
#if !ENABLE_IL2CPP
		using var engine = new Engine(new EngineOptions { ModuleLoader = (name, from) => new JsSource(name, name == "wrong" ? "let a; let a;" : "/(/") });
		engine.Global.Set("tell", engine.NewFunction("tell", a => { Check.Same("SyntaxError", a[0].AsString()); return default; }));
		int me = Thread.CurrentThread.ManagedThreadId, thrown = 0;
		string first = null;
		EventHandler<System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs> see = (sender, e) =>
		{
			if (Thread.CurrentThread.ManagedThreadId == me && thrown++ == 0)
				first = e.Exception.ToString();
		};
		string[] wrong = { "throw 1", "throw new Error('a')", "null.x", "undefined()", "nothing", "const c = 1; c = 2", "'a'.repeat(-1)", "new Array(-1)", "JSON.parse('{')", "Symbol() + ''", "[].reduce(x => x)",
			"(function f() { f(); })()", "decodeURI('%')", "new Proxy({}, { get() { throw 2; } }).a", "[1, 2].sort(() => { throw 3; })", "Reflect.construct(1)", "class A { constructor() { this.#p; } #p = null.x; } new A()",
			"new RegExp('(')", "new RegExp('a', 'gg')", "new RegExp('[b-a]', 'v')", "new RegExp('\\\\p{X}', 'u')", "'a'.match('[')", "eval('(')", "eval('/(/')", "(0, eval)('let a; let a')", "(0, eval)('var x = () => { /[b-a]/ }')",
			"new Function('(')", "new Function('a', 'return /(?<a>.)(?<a>.)/')", "{ let taken; eval('var taken'); }", "(0, eval)('var NaN2; let NaN2')", "(function* () { try { yield; } finally { null.x; } })().return() + null.x" };

		engine.Run("1"); // what the first run makes
		AppDomain.CurrentDomain.FirstChanceException += see;

		try
		{
			foreach (string one in wrong)
			{
				engine.Global.Set("text", one);
				Check.That(engine.Run("(() => { try { (0, eval)(text); } catch (e) { return true; } return false; })()").AsBoolean(), one);
				Check.That(thrown == 0, one + ": " + first);
			}

			engine.Run("for (const name of ['wrong', 'pattern']) import(name).catch(e => tell(e.name)); Promise.reject(1).catch(() => { });");
			engine.Tick(0);
			Check.That(thrown == 0, "import: " + first);
		}
		finally
		{
			AppDomain.CurrentDomain.FirstChanceException -= see;
		}
#endif
	}

	static void NoGarbage()
	{
		using var engine = new Engine(new EngineOptions { TimeLimitMs = 1000, MemoryLimit = 100000000 });
		engine.Run("var player = { hp: 5, hit(n) { this.hp -= n; return this.hp; } }; function update(a, b, c) { player.hp = a + b; return c; } function call(x) { return host(x); }");
		JsValue player = engine.Global.Get("player"), update = engine.Global.Get("update"), call = engine.Global.Get("call");
		engine.Global.Set("host", engine.NewFunction("host", a => a[0].AsNumber() + 1));
		var many = new JsValue[] { 1, 2, 3, 4, 5 };
		double sum = 0;
		long before = 0;

		for (int k = 0; k < 30000; k++)
		{
			if (k == 10000)
				before = Check.Bytes();

			sum += update.Call(k, 2, 3).AsNumber() + update.Call(many).AsNumber() + player.Get("hp").AsNumber() + player.Invoke("hit", 1).AsNumber() + call.Call(1).AsNumber();
			player.Set("hp", k);
			engine.Tick(0.016);
		}

		before = Check.Bytes() - before;
		Check.Same(0L, before);
	}
}
