// JSON. Node and the engine have to give the same text.
(function () {
"use strict";
const out = [];
function p(name, ...values) { let s = name + ":"; for (let i = 0; i < values.length; i++) s = s + " " + values[i]; out.push(s); }
function t(f) { try { return f(); } catch (e) { return e.name; } }
const S = JSON.stringify, P = JSON.parse;
// values
for (const v of [0, -0, 1.5, 1e21, 1e-7, NaN, 1 / 0, true, false, null, undefined, "", "a", "é漢😀", () => 1, Symbol("s"), [], {}, [[]], [{}], { a: undefined }, [undefined, () => 1, Symbol()], { a: [], b: {} }]) p("value", S(v), S([v]), S({ v }), S({ v }, null, 1));
p("text", S("\"\\/\b\f\n\r\t\0\x01\x1f\x7f\x80\u2028\u2029"), S("\ud83d\ude00"), S("\ud83d"), S("\ude00"), S("\ude00\ud83d"), S("a\ud83db"), S("\ud83d\ud83d\ude00"), S({ "\ud800\n": 1 }));
p("objects", S({ b: 1, a: 2, 3: 4, 1: 2, "-1": 5, "01": 6, "": 7, __proto__: { hidden: 1 } }), S({ ["__proto__"]: 1 }), S({ [Symbol("k")]: 1, z: 2 }), S({ get g() { return this.h; }, h: "x" }));
class C { constructor() { this.own = 1; } get inherited() { return 2; } #private = 3; }
p("kinds", S(new C()), S(/x/g), S(new Error("e")), S([1, , 3]), S(Object.create({ a: 1 })), S(Math), S(JSON));
const hidden = { a: 1 }; Object.defineProperty(hidden, "b", { value: 2, enumerable: false }); Object.defineProperty(hidden, "c", { get() { return 3; }, enumerable: true }); p("flags", S(hidden));
const named = [1, 2]; named.extra = 3; p("array with a name", S(named));
const wide = {}; for (let i = 0; i < 100; i++) wide["k" + i] = i; wide[5] = "five"; delete wide.k7; p("wide", S(wide), S(P(S(wide))) === S(wide));
p("odd places", S({ z: 1, get 3() { return "three"; }, 1: "one" }), S({ get 2() { return this.b; }, b: 5 }, ["2"]));
p("flags of places", S(Object.defineProperty([1, 2, 3], 1, { get() { return "got"; } })), S(Object.freeze([1, { a: 2 }])), S(Object.freeze({ b: 1, 1: 2 })), S(Object.defineProperty({ 1: 1, 2: 2 }, "1", { enumerable: false })));
const five = new Number(5); five.valueOf = () => 6; const word = new String("w"); word.toString = () => "x"; p("boxes", S([new Number(3), new String("s"), new Boolean(false), five, word, Object(Symbol("q"))]), S({ a: 1, 3: 2 }, [new Number(3), new String("a")]), S([1], null, new Number(2)), S([1], null, new String("--")), S(1, () => new Number(7)));
// indent
const tree = { a: [1, [2, { b: null }], []], c: {}, d: { e: "x" } };
for (const space of [0, 1, 2, 4, 10, 11, -1, 2.9, NaN, "", "--", "0123456789abc", null, true, {}, "\t"]) p("indent " + space, S(tree, null, space));
// toJSON and the replacer
p("toJSON", S({ toJSON() { return { x: 1 }; } }), S({ a: { toJSON(k) { return "key " + k + typeof k; } } }), S([{ toJSON(k) { return "key " + k + typeof k; } }]), S({ toJSON() { return undefined; } }), S([{ toJSON() { } }]), S({ toJSON: 1 }), S({ toJSON() { return this; }, z: 1 }));
let seen = ""; p("replacer", S({ a: 1, b: [2, 3], c: { d: 4 } }, function (k, v) { seen += "(" + k + "," + typeof k + "," + (this === undefined) + "," + (this[k] === v) + ")"; return typeof v === "number" ? v * 2 : v; }), seen);
p("replacer leaves out", S({ a: 1, b: 2, c: [1, 2] }, (k, v) => v === 1 ? undefined : v), S({ a: 1 }, () => undefined), S({ a: 1 }, (k, v) => k === "" ? [1, 2] : v + 1), S(1, (k, v) => "x" + k + v), S({ a: { toJSON() { return 5; } } }, (k, v) => typeof v === "number" ? "was " + v : v));
p("names", S({ a: 1, b: { a: 2, c: 3 }, 1: "one" }, ["b", "a"]), S({ a: 1, b: { a: 2, c: 3 }, 1: "one" }, [1, "a", "a", {}, null, "zz"]), S({ a: 1 }, []), S([{ a: 1, b: 2 }], ["b"]), S({ a: 1 }, "a"), S({ a: 1 }, null), S({ a: 1 }, {}));
const o1 = { x: { toJSON() { delete o1.y; o1.z = 9; o1.w = 1; return 0; } }, y: 1, z: 2 }; p("changes", S(o1));
const l1 = [{ toJSON() { l1.length = 2; return 0; } }, 1, 2, 3]; p("shorter", S(l1)); const l2 = [{ toJSON() { l2.push(9); return 0; } }, 1]; p("longer", S(l2));
// cycles and errors
const ring = { a: [1] }; ring.a.push(ring); const self = []; self.push(self); const twice = { v: 1 };
p("cycles", t(() => S(ring)), t(() => S(self)), S([twice, twice, { twice }]), t(() => S({ toJSON() { return ring; } })));
let deep = { }; const first = deep; for (let i = 0; i < 100; i++) { deep.next = {}; deep = deep.next; } p("deep", S(first).length); deep.next = first; p("deep cycle", t(() => S(first))); deep.next = { ok: 1 }; p("no cycle any more", S(first).length);
p("errors", t(() => S({ get a() { throw new RangeError("x"); } })), t(() => S({ toJSON() { throw new TypeError("x"); } })), t(() => S(1, () => { throw new Error("x"); })), t(() => S(P)), P.length, S.length, P.name);
// reading
for (const s of ["1", " 1 ", "-0", "-1.5e+3", "1E2", "0.1", "01", "1.", ".1", "+1", "-", "1e", "1e+", "--1", "0x1", "NaN", "Infinity", "1 2", "true", "tru", "truex", "True", "null", "nul", "undefined", "", " ", "\u00a01", "\v1", "\ufeff1", "\t\n\r 1",
  "[]", "[ ]", "[1]", "[1,]", "[,1]", "[1 2]", "[1", "[", "]", "[[1],[2,[3]]]", "{}", "{ }", '{"a":1}', '{"a":1,}', "{a:1}", "{'a':1}", '{"a"}', '{"a":}', '{"a" : 1 , "b":[ ]}', '{"a":1 "b":2}', '{"a":1', '{"a"', "{", "}", '{"a":1]', "[1}", '{,"a":1}', '{1:1}',
  '"a"', '"a', '"', '"\\n\\t\\"\\\\\\/\\b\\f\\r"', '"\\u0041\\u00e9\\ud83d\\ude00"', '"\\u12"', '"\\u12G4"', '"\\x41"', '"\\', '"\\"', '"\\u"', '"a\nb"', '"a\tb"', '"\u2028"', '"\\v"', "'a'", '"\\ud800"', '"abc\\n', '"\\n\n"', "/* */1", "1//", "[1],", "123456789", "1234567890", "12345678901234567890", "1e400", "-1e-400", "0.1e-1", "00", "-01", "0e5", "0.0"])
  p("read " + s, t(() => { const v = P(s); return typeof v + " " + S(v) + (v === 0 ? 1 / v : ""); }));
p("read others", P(1), P(null), P(true), P(["1"]), t(() => P()), t(() => P({})), t(() => P(undefined)), P({ toString() { return "[7]"; } })[0], t(() => P(Symbol())));
p("names", S(P('{"b":1,"a":2,"b":3,"2":4,"1":5,"":6}')), S(P('[{"x":1,"y":2},{"x":3,"y":4},{"y":5,"x":6},{"x":7,"z":8},{"x":1,"x":2}]')), S(P('{"a\\u0062":1,"ab":2,"a\\\\b":3,"a\\"b":4}')), S(P('[{"a\\\\b":1,"c":2},{"a\\\\b":3,"c":4},{"a\\u005cb":5}]')));
const pr = P('{"__proto__":{"x":1},"length":5,"constructor":2,"toString":3}'); p("__proto__", Object.getPrototypeOf(pr) === Object.prototype, pr.x, Object.keys(pr), pr.length, pr.constructor);
const a = P("[1,2,3]"); a.push(4); p("arrays", Array.isArray(a), a.length, a, P("[0,null]").length); const big = P('{"1000000":1,"3":2,"4000000000":3}'); p("places", S(big), big[1000000], big["4000000000"]);
// the reviver
seen = ""; p("reviver", S(P('{"a":1,"b":[2,{"c":3}],"1":4}', function (k, v) { seen += "(" + k + "," + typeof k + "," + S(v) + "," + S(this) + ")"; return typeof v === "number" ? v + 1 : v; })), seen);
p("reviver takes out", S(P('{"a":1,"b":2}', (k, v) => k === "a" ? undefined : v)), S(P("[1,2,3]", (k, v) => k === "1" ? undefined : v)), P("1", () => undefined), P("5", (k, v) => v + 1), S(P('{"a":[1]}', (k, v) => k === "0" ? { n: 1 } : v)), t(() => P("[1]", () => { throw new RangeError("x"); })), S(P("[1]", 5)));
p("reviver changes", S(P('{"a":1,"b":2,"c":3}', function (k, v) { if (k === "a") { this.b = { d: 4 }; delete this.c; } return v; })), S(P("[1,[2],3]", function (k, v) { if (k === "0" && this.length === 3) this[1] = [7, 8]; return v; })));
p("reviver and what stays", S(P('{"a":1,"b":2}', function (k, v) { if (k === "a") Object.defineProperty(this, "b", { configurable: false }); return k === "b" ? undefined : v; })));
// deep and long. Where Node runs out of stack an answer is as good as a RangeError.
const N = 100000; let open = "[", close = "]", names = '{"a":', ends = "}"; while (open.length < N) { open += open; close += close; names += names; ends += ends; } const width = open.length;
function levels(v) { let n = 0; while (v !== null && typeof v === "object") { n++; v = Array.isArray(v) ? v[0] : v.a; } return n; }
const nest = P(open + close); p("nested arrays", levels(nest) === width, levels(P(names + "1" + ends)) === width);
const say = (f) => { const r = t(f); return r === true || r === "RangeError"; };
p("written again", say(() => S(nest) === open + close), say(() => S(P(names + "1" + ends)) === names + "1" + ends), say(() => levels(P(open + close, (k, v) => v)) === width), t(() => P(open)), t(() => P(names)), t(() => P(open + "1" + ends)));
const rows = []; for (let i = 0; i < 3000; i++) rows.push({ id: i, name: "n" + i, at: { x: i / 7, y: -i }, tags: ["a", "b" + (i % 3)], ok: i % 2 === 0 }); const text = S(rows); p("many", text.length, S(P(text)) === text, P(text)[2999].at.x === 2999 / 7, S(P(text), null, 2).length);
return out.join("\n");
})()
