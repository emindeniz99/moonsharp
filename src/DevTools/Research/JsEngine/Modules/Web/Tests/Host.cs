// The parts of the web from the side of the game, each part alone, their limits, and what a script can do to them.
using System;
using System.Collections.Generic;
using System.Linq;
using JsEngine;

static class Host
{
	static int s_Good, s_Bad;

	static void Check(string name, object expected, Func<object> test)
	{
		object got;

		try { got = test(); }
		catch (Exception e) { got = e; }

		if (Equals(expected, got)) { s_Good++; return; }

		s_Bad++;
		Console.WriteLine("FAILED " + name + ":\n  expected " + expected + "\n  got      " + got);
	}

	static string Run(Engine engine, string script, int ticks = 100)
	{
		try
		{
			JsValue v = engine.Run(script), result;

			for (int k = 0; k < ticks && !v.TryGetResult(out result); k++)
				engine.Tick(0.01);

			return v.TryGetResult(out result) ? result.ToString() : "it waits";
		}
		catch (JsException e)
		{
			return e.ErrorText;
		}
	}

	// With all parts.
	static string Run(string script, Action<JsRequest> send = null, Action<JsSocket> connect = null)
	{
		using Engine engine = WebTests.Make(s => { }, send ?? Network.Send, connect ?? Network.Connect);
		return Run(engine, script);
	}

	// With these alone.
	static string Alone(string script, params JsLibrary[] parts)
	{
		var options = new EngineOptions { Libraries = { JsLibrary.TypedArrays } };

		foreach (JsLibrary part in parts)
			options.Libraries.Add(part);

		using var engine = new Engine(options);
		return Run(engine, script);
	}

	public static int Run()
	{
		// ---- events ----

		Check("those that capture come first, and what is added waits for the next event", "capture bubble true | capture bubble true late", () => Run(@"
			const t = new EventTarget(); let log = [], added = false;
			t.addEventListener('x', e => { log.push('bubble', e.currentTarget === t); if (!added) t.addEventListener('x', () => log.push('late')); added = true; });
			t.addEventListener('x', () => log.push('capture'), true);
			t.dispatchEvent(new Event('x')); const first = log.join(' '); log = []; t.dispatchEvent(new Event('x')); first + ' | ' + log.join(' ')"));
		Check("an error in a listener", "after | first mistake", () =>
		{
			string unhandled = "";
			using Engine engine = WebTests.Make(s => { }, Network.Send, Network.Connect, o => o.UnhandledError = e => unhandled += e.ErrorText.Split('\n')[0].Replace("Error: ", ""));
			string result = Run(engine, "const t = new EventTarget(), log = []; t.addEventListener('x', () => { throw new Error('first mistake'); }); t.addEventListener('x', () => log.push('after')); t.dispatchEvent(new Event('x')); log.join()");
			engine.Tick();
			return result + " | " + unhandled;
		});
		Check("a signal of any() stays as long as somebody listens", "100", () =>
		{
			using Engine engine = WebTests.Make(s => { }, Network.Send, Network.Connect);
			Run(engine, "var c = new AbortController(), said = 0; for (let k = 0; k < 100; k++) AbortSignal.any([c.signal]).addEventListener('abort', () => { said++; });");
			Run(engine, "1"); // what a WeakRef was made of stays until the next script
			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();
			return Run(engine, "c.abort(); said");
		});

		// ---- fetch ----

		const string Get = "fetch('http://a/b').then(r => r.text().then(t => [r.status, r.statusText, r.url, r.redirected, [...r.headers].join(';'), t].join(' ')), e => e.name + ': ' + e.message)";
		Check("an answer at once", "200 OK http://a/b false a,1;b,2 text", () => Run(Get, r => r.Answer(200, "OK", new[] { "B", "2", "a", "1" }, new byte[] { 116, 101, 120, 116 })));
		Check("without anything", "500  http://a/b false  ", () => Run(Get, r => r.Answer(500)));
		Check("from somewhere else", "200  http://c/ true  ", () => Run(Get, r => r.Answer(200, null, null, null, "http://c/")));
		Check("no answer", "TypeError: no network", () => Run(Get, r => r.Fail("no network")));
		Check("an exception", "TypeError: not implemented", () => Run(Get, r => throw new NotImplementedException("not implemented")));
		const string Which = "(() => { const c = new AbortController(); let n = 0; c.signal.addEventListener('abort', { handleEvent() { n++; } }); c.abort(); return [c.signal.aborted, c.signal.reason.name, n, c.signal instanceof AbortSignal].join(' '); })()";
		Check("the engine's own AbortController, whose listeners are functions", "true AbortError 0 true", () => Alone(Which));
		Check("that of the web in its place", "true AbortError 1 true", () => Alone(Which, JsWeb.Events(WebTests.Text("events.js"))));
		Check("a library that uses the engine's own", "true", () => Alone("aborts", JsPackage.Global("aborts", () => "export const aborts = AbortSignal.abort() instanceof AbortSignal && new AbortController().signal.aborted === false;")));
		Check("the first end counts", "200 first http://a/b false  ", () => Run(Get, r => { r.Answer(200, "first"); r.Fail("second"); r.Answer(300, "third"); }));
		Check("what the game gets", "POST http://a/ follow content-type=text/plain;charset=UTF-8 x=1 | 104 105", () =>
		{
			string seen = "";
			Run("fetch('http://a/', { method: 'post', headers: { X: 1 }, body: 'hi' })", r =>
				seen = r.Method + " " + r.Url + " " + r.Redirect + " " + string.Join(" ", Enumerable.Range(0, r.Headers.Length / 2).Select(k => r.Headers[2 * k] + "=" + r.Headers[2 * k + 1]).OrderBy(s => s)) + " | " + string.Join(" ", r.Body));
			return seen;
		});
		Check("a request without a body", true, () => { byte[] body = { 1 }; Run(Get, r => body = r.Body); return body == null; });
		Check("later, and after an abort", "it waits, AbortError 1, nothing more", () =>
		{
			JsRequest request = null;
			int aborted = 0;
			using Engine engine = WebTests.Make(s => { }, r => { request = r; r.Aborted = () => aborted++; }, Network.Connect);
			string first = Run(engine, "var c = new AbortController(), said = 'nothing'; fetch('http://a/', { signal: c.signal }).then(() => { said = 'answer'; }, e => { said = e.name; }); new Promise(() => { })");
			string second = Run(engine, "c.abort(); 1") == "1" ? Settle(engine) : "";
			request.Answer(200);
			request.Fail("late");
			return first + ", " + second + " " + aborted + ", " + (Settle(engine) == second ? "nothing more" : "more");
		});
		Check("after the end of the engine", "nothing", () =>
		{
			JsRequest request = null;
			JsSocket socket = null;
			Run("fetch('http://a/'); new WebSocket('ws://a/'); 1", r => request = r, s => socket = s);
			request.Answer(200, "OK", new[] { "a", "b" }, new byte[5]);
			socket.Opened();
			socket.Received("text");
			socket.Received(new byte[1]);
			socket.Closed();
			return "nothing";
		});

		// ---- WebSocket ----

		const string Listen = "var log = []; var s = new WebSocket('ws://a/'); for (const type of ['open', 'message', 'error', 'close']) s.addEventListener(type, e => log.push(type + (e.data ?? '') + (e.code ?? '')));";
		Check("the events in their order", "open,messagea,messageb,close1000", () => Told(Listen, s => { s.Opened(); s.Received("a"); s.Received("b"); s.Closed(1000, "", true); }));
		Check("nothing after the end", "open,error,close1006", () => Told(Listen, s => { s.Opened(); s.Closed(); s.Received("late"); s.Closed(1000, "", true); s.Opened(); }));
		Check("nothing before the start", "open", () => Told(Listen, s => { s.Received("early"); s.Opened(); }));
		Check("an exception in connect", "error,close1006", () => Told(Listen, s => throw new Exception("no")));
		Check("one in SendText", "open,error,close1006", () => Told(Listen + "s.addEventListener('open', () => s.send('x'));", s => { s.SendText = t => throw new Exception("no"); s.Opened(); }));
		Check("functions that are not there", "open", () => Told(Listen + "s.addEventListener('open', () => { s.send('x'); s.send(new Uint8Array(2)); s.close(); });", s => s.Opened()));
		Check("what the game gets", "text ç, 1 2, 1005 , 0", () =>
		{
			var seen = new List<string>();
			Told("var s = new WebSocket('ws://a/', []); var log = [s.bufferedAmount]; s.onopen = () => { const b = new Uint8Array([0, 1, 2]); s.send('text ç'); s.send(b.subarray(1)); b.fill(9); s.close(); s.close(); };", s =>
			{
				seen.Add("");
				s.SendText = seen.Add;
				s.SendBytes = b => seen.Add(string.Join(" ", b));
				s.Close = (code, reason) => seen.Add(code + " " + reason);
				seen[0] = "" + s.Protocols.Length;
				s.Opened();
			});
			return string.Join(", ", seen.Skip(1)) + ", " + seen[0];
		});

		// ---- each part alone ----

		Check("events", "AbortError This operation was aborted true", () => Alone("const c = new AbortController(); c.abort(); [c.signal.reason.name, c.signal.reason.message, c.signal.reason instanceof Error].join(' ')", JsWeb.Events(WebTests.Text("events.js"))));
		Check("base64", "aMOp hé InvalidCharacterError", () => Alone("[btoa('h\\xC3\\xA9'), atob('aOk='), (() => { try { atob('*'); } catch (e) { return e.name; } })()].join(' ')", JsWeb.Base64(WebTests.Text("base64.js"))));
		Check("url", "http://a/c?d=1 1", () => Alone("const u = new URL('../c?d=1', 'http://a/b/'); u.href + ' ' + u.searchParams.get('d')", JsWeb.Url(WebTests.Text("url.js"))));
		Check("encoding", "195,167 ç", () => Alone("const b = new TextEncoder().encode('ç'); b.join() + ' ' + new TextDecoder().decode(b)", JsWeb.Encoding(WebTests.Text("encoding.js"))));
		Check("encoding without its C#", "195,167 ç", () => Alone("const b = new TextEncoder().encode('ç'); b.join() + ' ' + new TextDecoder().decode(b)", JsPackage.Global("TextEncoder TextDecoder", WebTests.Text("encoding.js"))));
		Check("structuredClone", "1 DataCloneError", () => Alone("[structuredClone({ a: 1 }).a, (() => { try { structuredClone(() => 1); } catch (e) { return e.name; } })()].join(' ')", JsWeb.StructuredClone(WebTests.Text("structured-clone.js"))));
		Check("performance", "true", () => Alone("performance.now() >= 0", JsWeb.Performance(WebTests.Text("performance.js"))));
		Check("crypto", "36", () => Alone("crypto.randomUUID().length", JsWeb.Crypto(WebTests.Text("crypto.js"))));
		Check("DOMException", "N: m", () => Alone("String(new DOMException('m', 'N'))", JsWeb.DOMException(WebTests.Text("dom-exception.js"))));
		Check("fetch", "any address, 7", () => Alone("fetch('any address').then(r => r.json()).then(v => v.url + ', ' + v.seven)",
			JsWeb.Fetch(WebTests.Text("fetch.js"), r => r.Answer(200, "", null, System.Text.Encoding.UTF8.GetBytes("{\"url\": \"" + r.Url + "\", \"seven\": 7}")))));
		Check("scripts do not see the C#", "undefined undefined undefined", () => Run("new URL('a:b'); atob(''); structuredClone(1); [typeof nativeKind, typeof nativeFetch, typeof nativeRandom].join(' ')"));

		// ---- limits ----

		const int Limit = 60000000;

		foreach (string script in new[]
		{
			"'x'.repeat(30000000).length; new TextEncoder().encode('\\u20AC'.repeat(20000000))", "const a = []; while (true) a.push(new URL('http://a/' + a.length));", "const b = new Uint8Array(1000); const a = []; while (true) a.push(structuredClone(b));",
			"const a = []; while (true) a.push(new TextDecoder().decode(new Uint8Array(100000)));", "const t = new EventTarget(); while (true) t.addEventListener('x' + Math.random(), () => 1);", "while (true) crypto.getRandomValues(new Uint8Array(65536));",
			"new URL('http://' + '\\u00FC'.repeat(3000000))", "atob('A'.repeat(4000000)); while (true) btoa('A'.repeat(1000000));", "while (true) fetch('http://a/');", "while (true) new WebSocket('ws://a/');"
		})
			Check("a limit: " + script, true, () =>
			{
				using Engine engine = WebTests.Make(s => { }, Network.Send, s => { }, o => { o.MemoryLimit = Limit; o.TimeLimitMs = 2000; });
				long before = GC.GetTotalMemory(true);

				try { engine.Run(script); return "no limit"; }
				catch (JsException e) { return e.IsLimit && GC.GetTotalMemory(true) - before < 2 * Limit ? true : (object)(e.ErrorText + " with " + (GC.GetTotalMemory(true) - before)); }
			});

		Check("a deep object", "RangeError 1", () => Run("let o = {}, top = o; for (let k = 0; k < 100000; k++) o = o.o = {}; let s; try { structuredClone(top); s = 'no error'; } catch (e) { s = e.name; } s + ' ' + structuredClone(1)"));
		Check("a long name of a host", "true true", () => Run("URL.canParse('http://' + '\\u00FC'.repeat(200000)) + ' ' + URL.canParse('http://' + 'a'.repeat(200000))"));

		// ---- a script that puts something else in place of the library ----

		const string Used = @"(async () => { const u = new URL('../a b?c=d&e=%C3%A9#f', 'http://ü.x:80/1/2'), c = new AbortController(), log = []; c.signal.onabort = e => log.push(e.type); c.abort();
			return [u.href, [...u.searchParams].join(), u.searchParams.toString(), log.join(), c.signal.reason.name, new TextDecoder('utf-16').decode(new Uint8Array([65, 0])), new TextEncoder().encode('aç').length, btoa('ab'), atob('YWI='),
				JSON.stringify(structuredClone({ a: [1, new Date(5), { b: 'c' }], m: 1 })), structuredClone(new Map([[1, 2]])).size, crypto.randomUUID().length, performance.now() >= 0,
				await (await fetch('http://a/', { method: 'POST', body: 'x', headers: { b: '1' } })).text()].join(' '); })()";
		const string Break = @"for (const C of [Object, Array, String, RegExp, Map, Set, Promise, Math, JSON, Reflect, Number, Date, Uint8Array, Object.getPrototypeOf(Uint8Array), Error, Function])
			for (const o of [C, C.prototype ?? {}]) for (const key of Object.getOwnPropertyNames(o)) { const p = Object.getOwnPropertyDescriptor(o, key);
				if (p.configurable && typeof p.value === 'function' && !['constructor', 'valueOf', 'set', 'add', 'join', 'push', 'stringify', 'toJSON', 'toISOString', 'next', 'then', 'values', 'entries', 'toString', 'exec', 'log', 'call', 'apply'].includes(key)) kept.push([o, key, p]); }
			for (const [o, key, p] of kept) o[key] = () => { throw new Error('mine: ' + key); };";
		// Not what the engine itself asks for, by the standard: new Map(list) calls set.
		string clean = Run(Used, Answered);
		Check("the parts work", true, () => clean.StartsWith("http://xn--tda.x/a%20b?c=d&e=%C3%A9#f c,d,e,é c=d&e=%C3%A9 abort AbortError A 3 YWI= ab {\"a\":[1,\"1970-01-01T00:00:00.005Z\",{\"b\":\"c\"}],\"m\":1} 1 36 true answer") ? true : (object)clean);
		Check("changed before they load", clean, () => Run("var kept = []; " + Break + Used, Answered));

		Console.WriteLine((s_Bad == 0 ? "WEB_HOST_PASS: " : "WEB_HOST_FAIL: ") + s_Good + " good, " + s_Bad + " bad");
		return s_Bad == 0 ? 0 : 1;
	}

	static void Answered(JsRequest r) { r.Answer(200, "OK", new[] { "a", "b" }, System.Text.Encoding.UTF8.GetBytes("answer")); }

	static string Settle(Engine engine)
	{
		for (int k = 0; k < 5; k++)
			engine.Tick(0.01);

		return Run(engine, "said");
	}

	static string Told(string script, Action<JsSocket> connect)
	{
		using Engine engine = WebTests.Make(s => { }, Network.Send, connect);
		Run(engine, script);

		for (int k = 0; k < 5; k++)
			engine.Tick(0.01);

		return Run(engine, "log.join()");
	}
}
