// A compiler of JavaScript to WebAssembly, 4 MB in one file: what it makes, byte for byte. Nobody runs it: WebAssembly is there in name only, in both engines.
globalThis.WebAssembly = new Proxy(class { }, { get(t, k) { return k === "validate" ? () => true : class { constructor() { throw new Error("no WebAssembly"); } }; } });
const { compile } = globalThis.named ?? lib; // no property of the default one
const hash = b => { let h = 0x811C9DC5; for (const x of b) h = Math.imul(h ^ x, 16777619); return b.length + " " + (h >>> 0).toString(16); };
const made = (name, text, options) => log(name, () => { const b = compile(text, { host: "wasi", ...options }); return hash(typeof b === "string" ? Array.from(b, c => c.charCodeAt(0)) : b); });
made("numbers", "export const f = (a, b) => { let s = 0; for (let i = 0; i < a; i++) s += i * b % 7; return s; };");
made("objects", "export function dist(n) { const p = { x: n, y: 2 }, { x, y } = p; return Math.sqrt(x * x + y * y); }");
made("lists", "export function sum(n) { const l = new Float64Array(n); for (let i = 0; i < n; i++) l[i] = i / 3; let s = 0; for (const v of l) s += v; return s; }");
made("texts", "export function text(n) { let s = ''; for (let i = 0; i < n; i++) s += 'ab'[i % 2]; return s.length + s.indexOf('b'); }");
made("no optimizing", "export const g = x => x > 1 ? x * 2 : -x;", { optimize: false });
made("as text", "export const g = x => x > 1 ? x * 2 : -x;", { wat: true });
made("an error", "export const g = x => { with (x) y; }");
