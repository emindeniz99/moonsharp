// fetch and WebSocket with a real network, HttpNetwork.cs, and the server of Server.cs, whose address is in `server`: web-tests network.
(async () => {
	let good = 0, bad = 0;

	function is(name, got, expected) {
		if (JSON.stringify(got) === JSON.stringify(expected))
			good++;
		else {
			bad++;
			console.log(`${name}: ${JSON.stringify(got)}, not ${JSON.stringify(expected)}`);
		}
	}

	const failure = p => p.then(() => "none", e => `${e.name}: ${e.message}`);
	const hello = await fetch(server + "hello");
	is("a text", [hello.status, hello.ok, hello.statusText, hello.url, hello.redirected, hello.type, await hello.text(), hello.bodyUsed], [200, true, "OK", server + "hello", false, "basic", "hello çok güzel", true]);
	is("twice", await failure(hello.text()), "TypeError: The body has been read already");
	const json = await fetch(new URL("json", server));
	is("JSON", [json.headers.get("Content-Type"), await json.json()], ["application/json", { a: [1, 2, { b: null }] }]);
	const redirect = await fetch(server + "redirect");
	is("a redirect", [redirect.redirected, redirect.url, await redirect.text()], [true, server + "hello", "hello çok güzel"]);
	const none = await fetch(server + "nothing");
	is("404", [none.status, none.ok], [404, false]);
	is("a form", await (await fetch(server + "request", { method: "post", headers: { "X-Mine": "yes" }, body: new URLSearchParams({ a: "1 2", b: "ç" }) })).text(),
		"POST yes application/x-www-form-urlencoded;charset=UTF-8 a=1+2&b=%C3%A7");
	is("PUT of JSON", await (await fetch(new Request(server + "request", { method: "PUT", headers: [["content-type", "application/json"]], body: JSON.stringify({ a: "ş" }) }))).text(), 'PUT  application/json {"a":"ş"}');
	const bytes = crypto.getRandomValues(new Uint8Array(50000));
	is("bytes", (await (await fetch(server + "bytes", { method: "POST", body: bytes })).bytes()).toHex() === bytes.toHex(), true);
	const form = new FormData();
	form.append("a", "ç\n1");
	form.append("a", new Blob([bytes], { type: "x/y" }), "f\"1.bin");
	const back = await (await fetch(server + "echo", { method: "POST", body: form })).formData(), file = back.getAll("a")[1];
	is("a form with a file", [[...back.keys()], back.get("a"), file.name, file.type, (await file.bytes()).toHex() === bytes.toHex()], [["a", "a"], "ç\r\n1", 'f"1.bin', "x/y", true]);
	const blob = await (await fetch(server + "echo", { method: "POST", body: new Blob(["ş"], { type: "text/x" }) })).blob();
	is("a Blob", [blob.size, blob.type, await blob.text()], [2, "text/x", "ş"]);
	const blobs = new WebSocket(server.replace("http", "ws")), got = [], ended = new Promise(resolve => blobs.onclose = resolve);
	await new Promise(resolve => blobs.onopen = resolve);
	blobs.binaryType = "blob";
	blobs.onmessage = e => got.push(e.data) === 5 && blobs.close();
	blobs.send("1"); blobs.send(new Blob(["two"])); blobs.send("3"); blobs.send(new Blob(["four"])); blobs.send(new Uint8Array([53]));
	await ended;
	blobs.send(new Blob(["ab"]));
	is("a Blob after the end", blobs.bufferedAmount, 2);
	is("Blobs in their order", await Promise.all(got.map(async v => typeof v === "string" ? v : [await v.text(), v instanceof Blob])), ["1", ["two", true], "3", ["four", true], ["5", true]]);
	const controller = new AbortController(), slow = failure(fetch(server + "slow", { signal: controller.signal }));
	setTimeout(() => controller.abort(), 50);
	is("abort", await slow, "AbortError: This operation was aborted");
	is("a timeout", await failure(fetch(server + "slow", { signal: AbortSignal.timeout(50) })), "TimeoutError: The operation was aborted due to timeout");
	is("aborted before", await failure(fetch(server + "hello", { signal: AbortSignal.abort("no") }).catch(e => { throw { name: "own", message: e }; })), "own: no");
	is("nobody there", (await failure(fetch("http://127.0.0.1:1/"))).startsWith("TypeError: "), true);
	is("no address", await failure(fetch("hello")), "TypeError: hello is no address");
	is("three at once", (await Promise.all([1, 2, 3].map(k => fetch(server + "request", { method: "POST", body: `${k}` }).then(r => r.text())))).map(s => s.slice(-1)), ["1", "2", "3"]);

	const log = [], socket = new WebSocket(server.replace("http", "ws"), ["news", "chat"]);
	const next = (target, type) => new Promise(resolve => target.addEventListener(type, resolve, { once: true }));
	is("connecting", [socket.readyState, await failure((async () => socket.send("early"))())], [0, "InvalidStateError: The WebSocket is not open yet"]);
	await next(socket, "open");
	is("open", [socket.readyState, socket.protocol, socket.url], [1, "chat", server.replace("http", "ws")]);
	socket.onmessage = e => log.push(typeof e.data === "string" ? e.data : new Uint8Array(e.data).join());

	for (const data of ["merhaba 🙂", new Uint8Array([1, 2, 255]), new Uint16Array([258]).buffer, "x".repeat(100000), "last"])
		socket.send(data);

	while (log.length < 5)
		await next(socket, "message");

	is("what comes back", log.map(s => s.slice(0, 20) + s.length), ["merhaba 🙂10", "1,2,2557", "2,13", "x".repeat(20) + "100000", "last4"]);
	socket.send("bye");
	const close = await next(socket, "close");
	is("closed by the server", [close.code, close.reason, close.wasClean, socket.readyState], [4001, "you said bye", true, 3]);
	const second = new WebSocket(server.replace("http", "ws"));
	await next(second, "open");
	second.close(3001, "enough");
	is("closing", second.readyState, 2);
	const own = await next(second, "close");
	is("closed by the script", [own.code, own.reason, own.wasClean], [3001, "enough", true]);
	const nobody = new WebSocket("ws://127.0.0.1:1/"), events = [];
	nobody.onerror = e => events.push(e.type);
	const lost = await next(nobody, "close");
	is("no server", [events, lost.code, lost.wasClean], [["error"], 1006, false]);
	return bad === 0 ? `WEB_NETWORK_PASS: ${good} good` : `WEB_NETWORK_FAIL: ${bad} bad`;
})()
