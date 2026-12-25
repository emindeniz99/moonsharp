// a.push(x) and s.charCodeAt(k) are done without a call where that is all they are.
(function () {
  "use strict";
  const out = [], log = (name, f) => { let v; try { v = f(); } catch (e) { v = e.name + ": " + e.message; } out.push(name + ": " + JSON.stringify(v, (k, x) => x === undefined ? "undefined" : typeof x === "number" && !isFinite(x) ? String(x) : x)); };
  const push = (a, x) => a.push(x), code = (s, k) => s.charCodeAt(k);
  log("push", () => { const a = [], r = []; for (let i = 0; i < 40; i++) r.push(push(a, i)); return [a, r]; });
  log("itself", () => { const a = [1]; push(a, a.length); push(a, a); return [a.length, a[2] === a]; });
  log("after a hole", () => { const a = [1, , 3]; a.length = 5; push(a, 6); return [a, 1 in a, 4 in a]; });
  log("after it was shorter", () => { const a = [1, 2, 3, 4, 5]; a.length = 1; push(a, 9); a.pop(); push(a, undefined); return a; });
  log("frozen", () => { const a = Object.freeze([1]); try { push(a, 2); } catch (e) { return [e.name, a]; } });
  log("closed", () => { const a = Object.preventExtensions([1, 2, 3]); a.length = 2; try { push(a, 2); } catch (e) { return [e.name, a]; } });
  log("a fixed length", () => { const a = Object.defineProperty([1, 2], "length", { writable: false }); try { push(a, 2); } catch (e) { return [e.name, a]; } });
  log("like an array", () => { const o = { length: 2, push: Array.prototype.push }; return [push(o, "x"), o.length, o[2]]; });
  log("another push", () => { class S { push(x) { return "mine " + x; } } const a = [1]; a.push = x => "own " + x; return [push(new S(), 1), push(a, 2), push({ push: () => 7 }, 1)]; });
  log("an heir", () => { class L extends Array { } const l = new L(); push(l, 4); push(l, 5); return [l.length, l[1], l instanceof L]; });
  log("no push", () => push({}, 1)); log("null", () => push(null, 1));
  log("other counts", () => { const a = []; return [a.push(), a.push(1, 2), a.push(...[3, 4]), a.push(...[5]), a]; });
  log("into a target", () => { let a = [1]; a = a.push(5); return a; });
  log("the value is a call", () => { const a = []; a.push(a.push(a.push(7))); return a; });
  log("code", () => [0, 1, 4, 5, -1, 1.5, NaN, Infinity, "1", undefined, null, 1e10, -0].map(k => code("h\u00e9llo\ud83d", k)));
  log("of others", () => [code(new String("ab"), 1), code({ charCodeAt: k => k * 2 }, 4), String.prototype.charCodeAt.call(123, 1), "abc".charCodeAt()]);
  log("a long text", () => { let s = ""; for (let i = 0; i < 400; i++) s += String.fromCharCode(97 + i % 26); return [code(s, 399), code(s + "z", 400), code(s, 400)]; });
  log("replaced", () => { const p = Array.prototype.push, c = String.prototype.charCodeAt; Array.prototype.push = function (x) { return "new " + x; }; String.prototype.charCodeAt = () => "new"; const a = [1], r = push(a, 2), q = code("a", 0); Array.prototype.push = p; String.prototype.charCodeAt = c; return [r, q, push(a, 3), code("a", 0)]; });
  log("a setter in the prototype", () => { let seen = 0; Object.defineProperty(Array.prototype, "3", { set(v) { seen = v; }, configurable: true }); const a = [1, 2, 3]; push(a, 9); delete Array.prototype[3]; push(a, 8); return [seen, a.length, 3 in a, a[4]]; });
  return out.join("\n");
})()
