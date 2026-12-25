// What run.py puts around each library: the same clock, timers and random numbers for both engines, and log(name, f).
(function () {
  const out = [], timers = []; let now = 1700000000000, id = 0, seed = 12345;
  globalThis.URL = undefined; // of the host, not of the language
  const RealDate = Date; Date = class extends RealDate { constructor(...a) { if (a.length) super(...a); else super(now); } static now() { return now; } };
  Math.random = () => { seed = Math.imul(seed ^ seed >>> 15, 1 | seed) + 0x6D2B79F5 | 0; return (seed >>> 0) / 4294967296; };
  const setTimeout = globalThis.setTimeout = (f, ms = 0, ...a) => { timers.push({ id: ++id, at: now + Math.max(1, +ms || 0), f, a }); return id; };
  const clearTimeout = globalThis.clearTimeout = globalThis.clearInterval = (n) => { const k = timers.findIndex(t => t.id === n); if (k >= 0) timers.splice(k, 1); }, clearInterval = clearTimeout;
  const setInterval = globalThis.setInterval = (f, ms, ...a) => { const n = setTimeout(function again() { timers.push({ id: n, at: now + Math.max(1, ms), f: again, a: [] }); f(...a); }, ms); return n; };
  async function pump() { for (let turns = 0; turns < 20000; turns++) { for (let k = 0; k < 30; k++) await null; if (!timers.length) return; timers.sort((a, b) => a.at - b.at || a.id - b.id); const t = timers.shift(); now = Math.max(now, t.at); try { t.f(...t.a); } catch (e) { out.push("a timer threw " + e); } } }
  // A text for any value. Functions are "f": engines write their sources in their own way.
  function show(v, depth = 0, open = []) {
    if (typeof v === "string") return JSON.stringify(v); if (typeof v === "function") return "f " + v.length; if (typeof v === "bigint") return v + "n"; if (Object.is(v, -0)) return "-0"; if (v === null || typeof v !== "object") return String(v);
    if (open.includes(v)) return "<circle>"; if (depth > 6) return "..."; const inner = [...open, v], one = (x) => show(x, depth + 1, inner);
    if (v instanceof Error) return v.name + (v.name === "TypeError" || v.name === "SyntaxError" ? "" : ": " + v.message); if (v instanceof RealDate) return "Date " + +v; if (v instanceof RegExp) return String(v);
    if (v instanceof Map) return "Map{" + [...v].slice(0, 40).map(([k, x]) => one(k) + "=>" + one(x)) + "}"; if (v instanceof Set) return "Set{" + [...v].slice(0, 40).map(one) + "}";
    const name = Object.getPrototypeOf(v) && v.constructor && v.constructor.name || ""; if (Array.isArray(v)) return "[" + v.slice(0, 60).map(one) + (v.length > 60 ? ", " + v.length : "") + "]";
    return (name === "Object" ? "" : name) + "{" + Reflect.ownKeys(v).slice(0, 60).map(k => { const d = Object.getOwnPropertyDescriptor(v, k); return String(k) + ":" + (d.get ? "get" : one(d.value)); }) + "}";
  }
  function log(name, f) { let s; try { const v = typeof f === "function" ? f() : f; if (v instanceof Promise) { const k = out.push("") - 1; v.then(x => out[k] = name + ": " + show(x), e => out[k] = name + ": rejected " + show(e)); return; } s = show(v); } catch (e) { s = "threw " + show(e); } out.push(name + ": " + (s.length > 3000 ? s.slice(0, 3000) + s.length : s)); }
  // Calls each function of o with `times` lists of arguments made of the values that make() gives.
  function callAll(name, o, make, times, but = []) {
    let state = 1; const pick = (l) => { state = Math.imul(state ^ state >>> 15, 1 | state) + 0x6D2B79F5 | 0; return l[(state >>> 0) % l.length]; };
    for (const k of Object.keys(o).sort()) { if (typeof o[k] !== "function" || but.includes(k)) continue; const all = []; for (let n = 0; n < times; n++) { const values = make(), args = Array.from({ length: pick([0, 1, 1, 2, 2, 2, 3, 3, 4]) }, () => pick(values)); let s; try { s = show(o[k](...args)); } catch (e) { s = "threw " + (e && e.name); } all.push(s.length > 300 ? s.slice(0, 300) + s.length : s); } out.push(name + "." + k + ": " + all.join(" | ")); }
  }
  // Of the host too, and some libraries make one while they load.
  globalThis.TextEncoder ??= class { encode(s = "") { const b = []; for (const c of String(s)) { let p = c.codePointAt(0); if (p >= 0xD800 && p < 0xE000) p = 0xFFFD; if (p < 128) b.push(p); else if (p < 2048) b.push(192 | p >> 6, 128 | p & 63); else if (p < 65536) b.push(224 | p >> 12, 128 | p >> 6 & 63, 128 | p & 63); else b.push(240 | p >> 18, 128 | p >> 12 & 63, 128 | p >> 6 & 63, 128 | p & 63); } return new Uint8Array(b); } };
  globalThis.TextDecoder ??= class { decode(b = []) { return decodeURIComponent(Array.from(b, x => "%" + (x + 256).toString(16).slice(1)).join("")); } };
  const module = { exports: {} };
  (function (module, exports, require, process, global, window, self, define) {
/*LIBRARY*/
  }).call(globalThis, module, module.exports, (n) => { throw new Error("no module " + n); }, { env: { NODE_ENV: "development" } });
  const lib = module.exports;
/*SCRIPT*/
  pump();
  return () => out.join("\n");
})()
