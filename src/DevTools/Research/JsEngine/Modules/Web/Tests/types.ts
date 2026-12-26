// What web.d.ts has to take, and to refuse after @ts-expect-error: types.sh.
const url = new URL("../b?c=d", new URL("http://a/")), params = new URLSearchParams({ a: "1" });
for (const [name, value] of params) url.searchParams.append(name, value.toUpperCase());
params.forEach((value, name) => value + name);
const parsed: URL | null = URL.parse("x");
// @ts-expect-error: it can be null
parsed.href;

const controller = new AbortController(), either = AbortSignal.any([controller.signal, AbortSignal.timeout(5)]);
either.addEventListener("abort", () => either.reason, { once: true });
class Clock extends EventTarget { tick() { this.dispatchEvent(new CustomEvent("tick", { detail: 5 })); } }
new Clock().addEventListener("tick", e => (e as CustomEvent<number>).detail.toFixed());

const bytes = new TextEncoder().encode("ç"), text: string = new TextDecoder("latin1", { fatal: true }).decode(bytes.buffer, { stream: true });
const copy: { a: Map<string, number> } = structuredClone({ a: new Map([["b", 1]]) }, { transfer: [bytes.buffer] });
const random: Uint32Array = crypto.getRandomValues(new Uint32Array(4)), id: string = crypto.randomUUID(), now: number = performance.now();
atob(btoa(text)).length + copy.a.size + random.length + id.length + now;
// @ts-expect-error: there is no crypto.subtle
crypto.subtle;

export async function ask(input: RequestInfo | URL): Promise<number> {
	const form = new FormData();
	form.append("file", new File([bytes, new Blob(["x"])], "a.bin", { type: "x/y" }));
	const init: RequestInit = { method: "POST", body: form, headers: [["a", "b"]], signal: either }, answer = await fetch(new Request(input, init), { redirect: "manual" });
	// @ts-expect-error: a body comes whole
	answer.body;
	const all: { n: number } = await answer.clone().json();
	return all.n + (await answer.bytes()).length + (Response.json(all).headers.get("content-type") ?? "").length;
}

const socket = new WebSocket("wss://a/", ["chat"]);
socket.binaryType = "arraybuffer";
socket.onclose = e => e.code + e.reason.length;
socket.addEventListener("message", e => e.data);
socket.send(new Blob(["a"]));

try { controller.abort(new DOMException("no", "AbortError")); } catch (e) { if (e instanceof DOMException && e.code === DOMException.ABORT_ERR) throw e; }
