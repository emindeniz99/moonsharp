// What the Web Platform Tests do not ask of the parts, or only in a page: check.sh compares what this prints with Node.
(async () => {
	const lines = [], say = (name, ...v) => lines.push(name + ": " + v.map(x => typeof x === "string" ? x : JSON.stringify(x)).join(" "));
	const failure = f => { try { f(); return "none"; } catch (e) { return e.name; } };
	const later = f => f().then(() => "none", e => e.name);
	const wait = ms => new Promise(resolve => setTimeout(resolve, ms));

	// events
	const e = new DOMException("m", "AbortError");
	say("DOMException", String(e), e.code, e.stack.split("\n")[0], e instanceof Error, Object.keys(e), Object.prototype.toString.call(e));
	class Mine extends EventTarget { value = 7; }
	const mine = new Mine(), log = [];
	mine.addEventListener("x", function (event) { log.push(this === mine, this.value, event.detail, event.eventPhase, event.target === mine); });
	mine.addEventListener("x", { handleEvent(event) { log.push("object", this !== mine); } });
	mine.addEventListener("x", event => event.preventDefault(), { once: true });
	say("dispatch", mine.dispatchEvent(new CustomEvent("x", { detail: { a: 1 }, cancelable: true })), log.splice(0));
	say("again", mine.dispatchEvent(new CustomEvent("x", { cancelable: false })), log.splice(0));
	const c = new AbortController(), any = AbortSignal.any([c.signal, AbortSignal.abort === undefined ? c.signal : new AbortController().signal]);
	any.onabort = event => log.push("any", event.type, any.reason === c.signal.reason);
	c.signal.onabort = () => log.push("first");
	c.abort();
	c.abort(5);
	say("abort", log.splice(0), c.signal.reason.name, c.signal.reason.message, failure(() => any.throwIfAborted()));
	const timeout = AbortSignal.timeout(5);
	await wait(60);
	say("timeout", timeout.aborted, timeout.reason.name, timeout.reason.message);

	// encoding
	const bom = [0xEF, 0xBB, 0xBF], codes = s => [...s].map(x => x.codePointAt(0).toString(16)).join();

	for (const bytes of [bom, [...bom, 65], [...bom, ...bom, 66], [0xED, 0xA0, 0x80, 0xED, 0xB0, 0x80], [0xF4, 0x90, 0x80, 0x80], [0xF0, 0x8F, 0xBF, 0xBF], [0xE0, 0x9F, 0xBF], [0xF0, 0x9F, 0x98, 0x80, 0xF0, 0x9F, 0x98], [0xFF, 0xFE, 0x41, 0]])
		for (const label of ["utf8", "UTF-16", "latin1"])
			for (const ignoreBOM of [true, false]) {
				const d = new TextDecoder(label, { ignoreBOM });
				say("decode " + bytes + " " + label + " " + ignoreBOM, codes(d.decode(new Uint8Array(bytes))), codes(bytes.map(b => d.decode(new Uint8Array([b]), { stream: true })).join("") + d.decode()), codes(d.decode(new Uint8Array(bytes))));
			}

	say("form", [..."\u0000"].length, [...new URLSearchParams("a=%F0%8F%BF%BF&b=%ED%A0%80&c=%E0%9F&%=%4&d=%F0%9F%98%80%F0%9F&%c3%a9=%C3")].map(p => p.map(codes)));

	// crypto and performance
	const values = crypto.getRandomValues(new Uint8Array(65536));
	say("random", new Set(values).size, values.reduce((a, b) => a + b) > 65536 * 100, failure(() => crypto.getRandomValues(new Float32Array(1))), crypto.getRandomValues(new BigUint64Array(2)).length);
	const ids = Array.from({ length: 100 }, () => crypto.randomUUID());
	say("randomUUID", ids.every(id => /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/.test(id)), new Set(ids).size);
	const now = performance.now();
	say("performance", now > 0, now < 60000, Math.abs(performance.timeOrigin + now - Date.now()) < 100, performance.now() >= now);

	// structuredClone
	const growing = structuredClone(new Uint8Array(new ArrayBuffer(4, { maxByteLength: 8 }))), fixed = structuredClone(new Uint8Array(new ArrayBuffer(4, { maxByteLength: 8 }), 0, 4));
	growing.buffer.resize(8);
	fixed.buffer.resize(8);
	say("a view that grows", growing.length, fixed.length);
	const deletes = { get a() { delete this.b; return 1; }, b: 2, c: 3 };
	say("a getter that deletes", Object.keys(structuredClone(deletes)));
	const buffer = new Uint8Array([1, 2, 3]).buffer, moved = structuredClone({ x: buffer, y: new Uint8Array(buffer, 1) }, { transfer: [buffer] });
	say("transfer", buffer.byteLength, buffer.detached, moved.x === moved.y.buffer, moved.y, failure(() => structuredClone(buffer, { transfer: [buffer] })));
	const stays = new ArrayBuffer(5);
	say("a transfer that fails", failure(() => structuredClone({ f() { } }, { transfer: [stays] })), stays.byteLength, failure(() => structuredClone(1, { transfer: [stays, stays] })), stays.byteLength);

	for (const [name, v] of Object.entries({ function: () => { }, symbol: Symbol("s"), promise: Promise.resolve(), weak: new WeakMap(), proxy: new Proxy({}, {}), list: new Proxy([], {}), generator: (function* () { })(), iterator: [][Symbol.iterator](), url: new URL("a:b"), form: new URLSearchParams(), object: Object(Symbol("s")), ref: new WeakRef({}), arguments: (function () { return arguments; })(1, 2) }))
		say("clone " + name, failure(() => structuredClone(v)), failure(() => structuredClone([{ v }])));

	// fetch without a network
	const post = new Request("http://a.b/c?d#e", { method: "post", body: "text", headers: { b: "2", A: "1" } });
	say("Request", post.method, post.url, [...post.headers], await post.clone().text(), post.bodyUsed);
	const second = new Request(post);
	say("from another", post.bodyUsed, await second.text(), failure(() => new Request(post)), await later(() => post.text()), failure(() => post.clone()), failure(() => new Request("http://a/", { body: "x" })));
	const headers = new Headers([["set-cookie", "a=1"], ["Set-Cookie", "b=2"], ["x", " 1 "], ["X", "2"]]);
	say("Headers", [...headers], headers.getSetCookie(), headers.get("x"), headers.has("X"), failure(() => headers.append("a b", "1")), failure(() => headers.set("a", "\u0100")));
	const response = new Response(new Uint8Array([0xEF, 0xBB, 0xBF, 123, 125]), { status: 201, headers: { "content-type": "a/b" } });
	say("Response", response.status, response.ok, await response.clone().json(), codes(await response.clone().text()), (await response.arrayBuffer()).byteLength, await later(() => response.json()), failure(() => new Response("", { status: 99 })), failure(() => new Response("", { status: 204 })));
	const form = new FormData(), blob = new Blob(["a\r\nb", new Uint8Array([200, 1]), new Blob(["ç"])], { type: "Text/X" });
	form.append("one", "1\n2");
	form.append('q"\r', blob, 'f"\n.txt');
	form.append("one", new File(["x"], "g", { lastModified: 5 }));
	form.set("one", "3");
	form.append("two", new File(["y"], "h", { type: "a/b", lastModified: 5 }));
	const sent = new Response(form), kind = sent.headers.get("content-type"), sentText = await sent.clone().text(), got = await sent.formData();
	say("FormData", [...form.keys()], form.get("one"), form.getAll("one").length, form.has("two"), form.get("two").lastModified, codes(sentText.replaceAll(kind.split("boundary=")[1], "BOUNDARY")));
	const plain = new FormData();
	plain.append("none", new Blob(["z"]));
	plain.append("mark", "\uFEFFa\n");
	plain.append("empty", "");
	const plainSent = new Response(plain), plainText = await plainSent.clone().text(), plainBack = await plainSent.formData();
	say("a Blob without a type, a mark, nothing", codes(plainText.replaceAll(plainSent.headers.get("content-type").split("boundary=")[1], "BOUNDARY")), plainBack.get("none").type, codes(plainBack.get("mark")), plainBack.get("empty"));
	say("endings", codes(await new Blob(["a\r\nb\rc\nd"], { endings: "native" }).text()), codes(await new Blob(["a\r\nb\rc"]).text()));
	say("and back", [...got].map(([name, v]) => [name, typeof v === "string" ? v : [v.name, v.type, v.size, v instanceof File]]), failure(() => new FormData(1)), await later(() => new Response("x").formData()));
	say("Blob", blob.size, blob.type, codes(await blob.text()), await blob.slice(1, 4).text(), blob.slice(-3).size, blob.slice(0, 3, "Q/R").type, Object.prototype.toString.call(blob), failure(() => new Blob("text")), failure(() => new File([])));
	const typed = await new Response("x", { headers: { "content-type": "Q/R; a=b" } }).blob();
	say("blob()", typed.type, typed.size, (await new Request("http://a/", { method: "POST", body: blob }).blob()).type, await new Response(new URLSearchParams("a=1&a=2")).formData().then(f => f.getAll("a")));
	const members = [];

	for (const name of "DOMException Event CustomEvent EventTarget AbortController AbortSignal URL URLSearchParams atob btoa TextEncoder TextDecoder structuredClone fetch Headers Request Response Blob File FormData WebSocket MessageEvent CloseEvent".split(" ")) {
		const it = globalThis[name];
		members.push(name + it.length);

		for (const o of it.prototype ? [it, it.prototype] : [])
			for (const key of Object.getOwnPropertyNames(o))
				// Not here, or in a browser and here other than in Node
				if (!/^(constructor|prototype|length|name|stream|textStream|createObjectURL|revokeObjectURL|initMessageEvent|body|isTrusted|message|code|webkitRelativePath|captureStackTrace|stackTraceLimit|filename|lineno|colno|error|attribute|initCustomEvent)$/.test(key) && !/^[A-Z_]+$/.test(key) && !name.startsWith("Abort"))
					members.push(`${name}.${key}${Object.getOwnPropertyDescriptor(o, key).value?.length ?? ""}${Object.prototype.propertyIsEnumerable.call(o, key) ? "" : " hidden"}`);
	}

	say("members", members.sort());
	say("static", await Response.json({ a: [1] }).text(), Response.redirect("http://a/b", 301).headers.get("location"), failure(() => Response.error().headers.set("a", "b")), await later(() => fetch("http://a:b@c/")), await later(() => fetch("nothing")));
	return lines.join("\n");
})()
