using System;
using System.Collections.Generic;
using System.Threading;
using JsEngine;

// One host that does everything at the wrong time: what it may get is an exception of the kinds in Allowed, with words that say what was wrong.
sealed class Host
{
	const string Scripts = @"
		var kept = [], n = 0;
		const thrower = name => ({ get [name]() { n++; throw new RangeError('get ' + name); } });
		var bad = new Proxy({ a: 1 }, { get(t, k) { throw new TypeError('trap ' + String(k)); }, set() { throw 1; }, has() { throw 2; }, ownKeys() { throw null; }, getPrototypeOf() { throw undefined; }, getOwnPropertyDescriptor() { throw 5; } });
		var hostile = [thrower('x'), bad, { toString() { throw 'toString'; }, valueOf() { throw 'valueOf'; } }, { get then() { throw new Error('then'); } }, { then(r) { r(this); } }, Object.create(null), { get length() { throw 1; } },
			new Error('own', { cause: bad }), Object.assign(new Error('x'), { stack: { toString() { throw 1; } } }), Object.defineProperty(new Error('y'), 'message', { get() { throw 1; } }), Object.defineProperty(new Error('z'), 'name', { get() { throw 1; } }),
			Object.defineProperty(function f() { }, 'name', { get() { throw 1; } }), class A { constructor() { throw 7; } }, function* () { yield 1; throw 2; }, async () => { throw 3; }, Symbol('s'), 5n, new Proxy(function () { }, { apply() { throw 8; } }),
			{ [Symbol.toPrimitive]() { return {}; } }, [1, , 3], new Uint8Array(4), new Map([[1, 2]]), new WeakMap, new Date(NaN), /x/y, Promise.reject(1), new Promise(() => 0), globalThis];
		function deep(k) { return k ? deep(k - 1) : host(0); }
		function each() { for (const v of hostile) try { host(v, 'x', v); } catch (e) { n++; } return n; }
		async function later(v) { try { await host(v); } catch (e) { n++; } finally { host(1); } return v; }
		function* items() { try { yield host(1); yield* items2(); } finally { host(2); } } function* items2() { yield 1; yield host(3); }
		function run() { [3, 1, 2].sort((a, b) => (host(a), a - b)); 'aba'.replace(/a/g, x => host(x)); JSON.stringify({ toJSON() { return host(4); } }); for (const x of items()) if (x === 1) break; return [...items()].length; }
		function endless() { while (true) host(1); }
		function many() { return Array.from({ length: 1e9 }, () => host(1)); }
		setTimeout(() => host('timer'), 1); setInterval(() => host('again'), 5);";

	readonly Random m_Random;
	readonly List<Engine> m_Engines = new List<Engine>();
	readonly List<JsValue> m_Values = new List<JsValue>();
	readonly List<JsPromise> m_Promises = new List<JsPromise>();
	readonly List<CompiledScript> m_Compiled = new List<CompiledScript>();
	int m_Depth, m_Left = 400, m_Version;

	public Host(int seed) { m_Random = new Random(seed); }

	public string Run()
	{
		Make();
		Make();

		for (int k = 0; k < 40 && m_Left > 0; k++)
			Any();

		// Those that are left still count right, however they were treated.
		foreach (Engine one in m_Engines)
			try
			{
				if (one.Run("(() => { let n = 0; for (let k = 1; k < 4; k++) n += k; return n; })()").AsNumber() != 6)
					throw new Exception("6 is something else now");

				one.Dispose();
				one.Dispose();
			}
			catch (ObjectDisposedException) { }

		return "ended";
	}

	T Pick<T>(params T[] all) { return all[m_Random.Next(all.Length)]; }

	void Make()
	{
		var options = new EngineOptions
		{
			TimeLimitMs = 40, MemoryLimit = 8 << 20, HotReload = m_Random.Next(2) == 0, RandomSeed = 1,
			Console = (level, line) => { if (m_Random.Next(3) == 0) Any(); }, ModuleLoader = Load
		};
		Engine engine = null;

		if (m_Random.Next(3) != 0)
			options.UnhandledError = e => { Look(e); Any(); if (m_Random.Next(4) == 0) throw new NotImplementedException("the host's own"); if (m_Random.Next(6) == 0) engine.Dispose(); };

		options.Libraries.Add(JsLibrary.TypedArrays);
		options.Libraries.Add(JsLibrary.BigIntegers);
		engine = new Engine(options);
		engine.Global.Set("host", engine.NewFunction("host", CallBack));
		m_Engines.Add(engine);
		Do(() => engine.Run(Scripts, "scripts.js"));
	}

	JsSource Load(string name, string from)
	{
		switch (m_Random.Next(8))
		{
			case 0: return null;
			case 1: throw new InvalidOperationException("no file " + name);
			case 2: return new JsSource(name, "import { a } from 'other'; export let b = a; host(5);");
			case 3: return new JsSource(name, "export const a = ;");
			case 4: Any(); break;
			case 5: return new JsSource(name, "export let a = await host(6); throw new Error('at the top');");
		}

		return new JsSource(name, "export let a = " + m_Version++ + "; export class C { #p = 1; get() { return this.#p + " + m_Version + "; } } export const c = new C; host(c); export default () => host(c.get());");
	}

	JsValue CallBack(JsArguments a)
	{
		for (int k = 0; k <= a.Count && k < 3; k++)
			m_Values.Add(a[k]);

		if (m_Random.Next(3) == 0)
			m_Values.Add(a.This);

		Any();

		switch (m_Random.Next(12))
		{
			case 0: throw new InvalidOperationException("no sound");
			case 1: throw new Exception(null);
			case 2: return m_Promises.Count > 0 ? Pick(m_Promises.ToArray()).Value : default;
			case 3: a.Engine.Run(Pick("throw 1", "throw { get message() { throw 2; } }", "null.x", "while (true) { }", "deep(5)", "(")); return default; // the exception of the script goes on through it
			case 4: return AnyValue();
			case 5: return AnyValue().Call(1, AnyValue());
			default: return m_Random.Next(5);
		}
	}

	JsValue AnyValue() { return m_Values.Count == 0 || m_Random.Next(6) == 0 ? Pick<JsValue>(1, "text", true, default, JsValue.Null, double.NaN, "", "\ud800") : m_Values[m_Random.Next(m_Values.Count)]; }

	void Any()
	{
		if (--m_Left < 0 || m_Depth > 30)
			return;

		m_Depth++;

		for (int k = m_Random.Next(3); k >= 0; k--)
			Do(One);

		m_Depth--;
	}

	void Do(Action action)
	{
		try { action(); }
		catch (JsException e) { Look(e); }
		catch (Exception e) when (e is InvalidOperationException || e is ObjectDisposedException || e is ArgumentException || e is InvalidCastException || e is NotImplementedException && e.Message == "the host's own")
		{
			// These come from the engine on purpose, so from one of its public types; what the runtime of .NET throws by itself comes from somewhere else.
			string where = e.StackTrace ?? "";
			int first = where.IndexOf(" at "), second = where.IndexOf('\n');
			string top = second < 0 ? where : where.Substring(0, second);

			if (e.Message.Length < 8 || !(e is NotImplementedException) && !top.Contains("JsEngine.Engine.") && !top.Contains("JsEngine.JsValue.") && !top.Contains("JsEngine.JsPromise.") && !top.Contains("JsEngine.CompiledScript.") && !top.Contains("Host."))
				throw new Exception("not on purpose: " + e, e);
		}
	}

	static void Look(JsException e)
	{
		if (string.IsNullOrEmpty(e.ErrorText) || string.IsNullOrEmpty(e.Message))
			throw new Exception("an error without words: '" + e.ErrorText + "'");

		for (Exception inner = e.InnerException; inner != null; inner = inner.InnerException)
			if (inner is NullReferenceException || inner is IndexOutOfRangeException || inner is OutOfMemoryException || inner is NotSupportedException || inner is KeyNotFoundException)
				throw new Exception("not on purpose", inner);

		string all = e.ToString() + e.StackTrace + e.ScriptStack + e.FileName + e.Line + e.Column + e.Value.Type;
	}

	void One()
	{
		Engine engine = m_Engines[m_Random.Next(m_Engines.Count)];
		JsValue v = AnyValue(), w = AnyValue();
		string name = Pick("x", "a", "then", "length", "0", "constructor", "__proto__", "prototype", "stack", "message", "name", "toString", "", "host", "kept");

		switch (m_Random.Next(34))
		{
			case 0: case 1: case 2: m_Values.Add(engine.Run(Pick("hostile[Math.random() * hostile.length | 0]", "each()", "deep(3)", "deep(150)", "run()", "later(1)", "endless()", "many()", "[...items()]", "bad", "hostile", "globalThis", "x = y", "(", "host(host(1))",
				"new (class { constructor() { host(this); } })", "`${host(1)}`", "Promise.all([later(1), later(2)])", "queueMicrotask(() => host('job'))", "console.log(bad, hostile)", "class B extends host { } new B", "host.call(null)", "Reflect.construct(host, [])",
				"for (const k in bad) ;", "(function f() { host(1); f(); })()", "import('m')", "with (hostile[3]) host(then)", "eval('host(1)')", "new Function('return host(1)')()", "throw hostile[7]", "throw hostile[1]", "throw hostile[8]", "throw hostile[9]", "throw hostile[10]"), Pick("a.js", "b.ts", "", "\0"))); break;
			case 3: m_Values.Add(v.Get(name)); break;
			case 4: m_Values.Add(v.Get(Pick(0, -1, int.MaxValue, int.MinValue, 5))); break;
			case 5: v.Set(name, w); break;
			case 6: v.Set(Pick(0, -1, int.MaxValue, int.MinValue, 5, 100000), w); break;
			case 7: foreach (string key in v.Keys()) if (key == null) throw new Exception("no key"); break;
			case 8: m_Values.Add(v.Call()); break;
			case 9: m_Values.Add(v.Call(w, v)); break;
			case 10: m_Values.Add(v.Call(w, v, 1, 2, 3)); break;
			case 11: m_Values.Add(v.Invoke(name, w)); break;
			case 12: m_Values.Add(v.Invoke(Pick("toString", "valueOf", "next", "then", "call"), w)); break;
			case 13: engine.Tick(Pick(0, 0.01, 1, -1, double.NaN, double.PositiveInfinity, 1e300)); break;
			case 14: if (m_Random.Next(4) == 0) engine.Dispose(); break;
			case 15: m_Values.Add(engine.Import(Pick("m", "other", "third", "", "\0"))); break;
			case 16: m_Values.Add(engine.Reload(Pick("m", "other", "nothing"))); break;
			case 17: m_Compiled.Add(engine.Compile(Pick("host(1)", "n++", "throw 1", "(", "let once = 1", "bad.x", "const late = host(1); late"), "c.js")); break;
			case 18: if (m_Compiled.Count > 0) m_Values.Add(Pick(m_Compiled.ToArray()).Run()); break;
			case 19: m_Promises.Add(engine.NewPromise()); break;
			case 20: if (m_Promises.Count > 0) Pick(m_Promises.ToArray()).Resolve(v); break;
			case 21: if (m_Promises.Count > 0) Pick(m_Promises.ToArray()).Reject(Pick("no", null, "")); break;
			case 22: if (m_Promises.Count > 0) m_Values.Add(Pick(m_Promises.ToArray()).Value); break;
			case 23: { JsValue result; if (v.TryGetResult(out result)) m_Values.Add(result); break; }
			case 24: { string s = v.ToString() + v.Type + v.IsNullish + v.IsArray + v.Equals(w) + v.GetHashCode() + v.Equals((object)5); if (s.Length < 5) throw new Exception(s); break; }
			case 25: v.AsNumber(); break;
			case 26: v.AsString(); break;
			case 27: v.AsBoolean(); break;
			case 28: { ArraySegment<byte> bytes = v.AsBytes(); if (bytes.Count > 0) bytes.Array[bytes.Offset] = 1; break; }
			case 29: m_Values.Add(engine.NewBytes(Pick(new ArraySegment<byte>(new byte[3], 1, 2), new ArraySegment<byte>(new byte[0]), default))); break;
			case 30: m_Values.Add(Pick(engine.NewObject(), engine.NewArray(), engine.Global)); break;
			case 31: m_Values.Add(engine.NewFunction(Pick("f", "", null), m_Random.Next(5) == 0 ? null : (JsCallback)CallBack)); break;
			case 32:
				{
					// A second thread by mistake; this one waits, so that a case can be run again.
					Exception wrong = null;
					var other = new Thread(() => { try { Do(() => Pick<Action>(() => engine.Run("n++"), () => engine.Tick(0.01), () => v.Get(name), () => v.Call(), () => engine.Dispose(), () => v.ToString(), () => engine.Compile("1"), () => engine.NewObject(), () => v.Equals(w), () => engine.Import("m"))()); } catch (Exception e) { wrong = e; } });
					other.Start();
					other.Join();

					if (wrong != null)
						throw new Exception("on a second thread", wrong);

					break;
				}
			case 33: m_Values.Add(engine.Run("later(" + Pick("1", "bad", "hostile[3]", "hostile[4]") + ")")); break;
		}
	}
}
