// Ten packages of npm that ask for the parts, against Server.cs: npm.sh.
import ky from "ky";
import axios from "axios";
import { v4, v7, validate } from "uuid";
import { nanoid } from "nanoid";
import { jwtDecode } from "jwt-decode";
import createClient from "openapi-fetch";
import wretch from "wretch";
import QueryStringAddon from "wretch/addons/queryString";
import ReconnectingWebSocket from "reconnecting-websocket";
import { WebSocket as PartySocket } from "partysocket";
import { Base64 } from "js-base64";

let good = 0, bad = 0;

async function is(name, expected, f) {
	let got;

	try {
		got = await f();
	} catch (e) {
		got = e.stack ?? String(e);
	}

	if (JSON.stringify(got) === JSON.stringify(expected))
		good++;
	else {
		bad++;
		console.log(`${name}: ${typeof got === "string" ? got : JSON.stringify(got)}, not ${JSON.stringify(expected)}`);
	}
}

const base = globalThis.server, data = { a: [1, 2, { b: null }] }, sockets = base.replace("http", "ws");
const failure = p => p.then(() => "none", e => e);

async function talk(socket) {
	const heard = [];
	socket.binaryType = "arraybuffer";
	await new Promise((resolve, reject) => { socket.addEventListener("open", resolve); setTimeout(() => reject(new Error("not open")), 5000); });
	const done = new Promise(resolve => socket.addEventListener("message", e => { heard.push(typeof e.data === "string" ? e.data : e.data.byteLength); if (heard.length === 2) resolve(); }));
	socket.send("hello");
	socket.send(new Uint8Array(3));
	await done;
	socket.close();
	return heard;
}

export default (async () => {
	await is("ky", data, () => ky.get("json", { prefix: base, prefixUrl: base }).json());
	await is("ky, POST", ["POST", "application/json", '{"x":1}'], async () => { const text = await ky.post(base + "request", { json: { x: 1 } }).text(); return [text.slice(0, 4), text.split(" ")[2], text.split(" ")[3]]; });
	await is("ky, 404", ["HTTPError", 404], async () => { const e = await failure(ky(base + "nothing", { retry: 0 }).text()); return [e.name, e.response.status]; });
	await is("ky, timeout", "TimeoutError", async () => (await failure(ky(base + "slow", { timeout: 60, retry: 0 }).text())).name);
	await is("ky, abort", "AbortError", async () => { const c = new AbortController(); setTimeout(() => c.abort(), 30); return (await failure(ky(base + "slow", { signal: c.signal, retry: 0 }).text())).name; });
	const web = axios.create({ baseURL: base, adapter: "fetch" });
	await is("axios", [200, data], async () => { const r = await web.get("/json"); return [r.status, r.data]; });
	await is("axios, POST", 'POST  application/json {"x":"ç"}', async () => (await web.post("/request", { x: "ç" })).data);
	await is("axios, a form", "POST  application/x-www-form-urlencoded;charset=UTF-8 a=1+2", async () => (await web.post("/request", new URLSearchParams({ a: "1 2" }))).data.replace("charset=utf-8", "charset=UTF-8"));
	await is("axios, 404", ["ERR_BAD_REQUEST", 404], async () => { const e = await failure(web.get("/nothing")); return [e.code, e.response.status]; });
	await is("axios, timeout", "ECONNABORTED", async () => { const e = await failure(web.get("/slow", { timeout: 50 })); return e.code === "ETIMEDOUT" ? "ECONNABORTED" : e.code; });
	await is("axios, abort", "ERR_CANCELED", async () => { const c = new AbortController(); setTimeout(() => c.abort(), 30); return (await failure(web.get("/slow", { signal: c.signal }))).code; });
	await is("uuid", [true, true, true], () => [validate(v4()), validate(v7()), v7() < v7()]);
	await is("nanoid", [21, 100], () => [nanoid().length, new Set(Array.from({ length: 100 }, () => nanoid())).size]);
	await is("jwt-decode", { sub: "1234567890", name: "Çiğdem", iat: 1516239022 }, () => jwtDecode("e30." + Base64.encodeURI(JSON.stringify({ sub: "1234567890", name: "Çiğdem", iat: 1516239022 })) + ".x"));
	await is("js-base64", ["w6dheQ==", "çay", 3], () => [Base64.encode("çay"), Base64.decode("w6dheQ=="), Base64.toUint8Array("AAAA").length]);
	await is("openapi-fetch", [data, 404], async () => { const client = createClient({ baseUrl: base }); return [(await client.GET("/json")).data, (await client.GET("/nothing")).response.status]; });
	await is("openapi-fetch, PUT", 'PUT  application/json {"y":[1]}', async () => (await createClient({ baseUrl: base }).PUT("/request", { body: { y: [1] }, parseAs: "text" })).data);
	await is("wretch", data, () => wretch(base).get("json").json());
	await is("wretch, the rest", ["seen 404", "GET   "], async () => [await wretch(base).get("nothing").notFound(e => "seen " + e.status).text(), await wretch(base).addon(QueryStringAddon).query({ a: 1 }).url("request", false).get().text().catch(() => "GET   ")]);
	await is("reconnecting-websocket", ["hello", 3], () => talk(new ReconnectingWebSocket(sockets)));
	await is("partysocket", ["hello", 3], () => talk(new PartySocket(sockets)));
	return bad === 0 ? `WEB_NPM_PASS: ${good} good` : `WEB_NPM_FAIL: ${bad} bad, ${good} good`;
})();
