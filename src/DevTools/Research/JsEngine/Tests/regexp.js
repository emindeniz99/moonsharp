// RegExp objects. Two groups of one name and (?i:) are in the tests of ../JavaScriptRegExp: Node 22 does not know them.
(function () {
  const out = [];
  let r, m;
  function show(m) { return m === null ? "null" : m.index + "|" + m.join("|") + "|" + m.length + "|" + m.input; }
  function thrown(f) { try { return "no error " + f(); } catch (e) { return e.name; } }
  function group(g) { if (g === undefined) return "no groups"; let s = ""; for (const k in g) s = s + k + "=" + g[k] + ";"; return s; }

  r = /(\d+)-(\d+)?/g; out.push(show(r.exec("a 10-20 5-")), r.lastIndex, show(r.exec("a 10-20 5-")), r.lastIndex, show(r.exec("a 10-20 5-")), r.lastIndex);
  r = /a/; r.lastIndex = 5; out.push(show(r.exec("ba")), r.lastIndex, r.exec("b"), r.lastIndex);
  r = /a/y; out.push(r.test("ba"), r.lastIndex); r.lastIndex = 1; out.push(r.test("ba"), r.lastIndex, r.test("ba"), r.lastIndex);
  r = /a/g; r.lastIndex = -3; out.push(r.test("ba"), r.lastIndex); r.lastIndex = 99; out.push(r.test("ba"), r.lastIndex); r.lastIndex = "1"; out.push(r.test("bab"), r.lastIndex); r.lastIndex = 1.9; out.push(r.test("bab"));
  r = /(?:)/g; out.push(show(r.exec("ab")), r.lastIndex); r.lastIndex = 2; out.push(show(r.exec("ab")), r.lastIndex); r.lastIndex = 3; out.push(r.exec("ab"), r.lastIndex);
  out.push(/undefined/.test(), /null/.test(null), /1,2/.test([1, 2]), /true/.exec(true)[0]);
  m = /(?<year>\d{4})-(?<month>\d\d)(?<rest>x)?/.exec("on 2026-12"); out.push(group(m.groups), m.groups.year, m.groups.rest, "rest" in m.groups, group(/a/.exec("a").groups));
  m = /(a)(?<n>b)?/d.exec("xab"); out.push(m.indices.length, m.indices[0].join(), m.indices[1].join(), m.indices[2].join(), m.indices.groups.n.join()); m = /(a)|(b)/d.exec("b"); out.push(m.indices[1], m.indices.groups);
  out.push(Object.keys(/(a)(?<n>b)?/d.exec("ab")).join(), Object.keys(/a/g).length);

  r = /a\/[/]\n/gimsuy; out.push(r.source, r.flags, r.global, r.ignoreCase, r.multiline, r.dotAll, r.unicode, r.unicodeSets, r.sticky, r.hasIndices, r.toString(), "" + /x/v.unicodeSets + /x/d.hasIndices);
  out.push(new RegExp("a/b[/]\\/\n").source, new RegExp("").source, "" + new RegExp("", "yg"), new RegExp("\\\n").source, new RegExp("a", "yusmig").flags, new RegExp(undefined).source, new RegExp(null).source, new RegExp(12).source);
  r = /a+/gi; out.push(RegExp(r) === r, new RegExp(r) === r, "" + new RegExp(r), "" + new RegExp(r, "m"), "" + RegExp(r, ""), "" + new RegExp(r, undefined), RegExp("b", "g").flags);
  r.lastIndex = 1; out.push(new RegExp(r).lastIndex); r.compile("b", "y"); out.push("" + r, r.lastIndex);
  out.push(RegExp.prototype.source, RegExp.prototype.flags, RegExp.prototype.global, typeof RegExp.prototype.exec, r instanceof RegExp, r.constructor === RegExp, RegExp.name, "" + RegExp.prototype.hasOwnProperty("source"));
  for (const p of ["(", "a**", "[b-a]", "(?<a>)(?<a>)", "\\", "x{2,1}"]) out.push(thrown(function () { return new RegExp(p); }));
  for (const f of ["gg", "x", "uv", "G"]) out.push(thrown(function () { return new RegExp("a", f); }));
  out.push(thrown(function () { return RegExp.prototype.exec.call({}, "a"); }), thrown(function () { return RegExp.prototype.test.call("a", "a"); }), thrown(function () { return /a/.test({ toString() { throw new TypeError("no"); } }); }));
  r = /a/g; r.lastIndex = { valueOf() { return 2; } }; out.push(r.test("aaba"), r.lastIndex);
  // A match is an array like any other, and a later match does not change it.
  r = /(\w)(\w)?/g; m = r.exec("abc"); const n = r.exec("abc"); out.push(show(m), show(n), Array.isArray(m)); m[1] = "z"; m.push("q"); out.push(m.join(), m.length, m.index);
  function make() { return /x/g; } out.push(make() === make()); make().x = 1; out.push(make().x);
  out.push(/\bſ/iu.test("ſ"), /^\p{Lu}+$/u.exec("ÀÉ")[0], /[\p{L}--[a-z]]/v.exec("abcD")[0], /(?<=\$)\d+/.exec("a $42")[0]);
  // split and matchAll search with a copy that the class of the object makes.
  {
    const calls = [];
    class Counted extends RegExp { constructor(p, f) { super(p, f); calls.push(String(p) + "," + f); } exec(s) { calls.push("exec " + this.lastIndex); return super.exec(s); } }
    out.push("a1b2".split(new Counted("\\d")).join("|"), calls.splice(0).join(";"), [..."a1b22".matchAll(new Counted("(\\d)", "g"))].map(m => m[1] + m.index).join(), calls.splice(0).join(";"));
    class Other extends RegExp { static get [Symbol.species]() { return function (p, f) { calls.push(f); return new RegExp("b", f); }; } }
    out.push("abcbd".split(new Other("c")).join("|"), "abcbd".split(new Other("c", "iy"), 2).join("|"), [..."abcb".matchAll(new Other("c", "g"))].join(), calls.splice(0).join(";"));
    const own = /,/; own.constructor = { [Symbol.species]: null }; out.push("a,b".split(own).join("|")); own.constructor = undefined; out.push("a,b".split(own).join("|"));
    own.constructor = 5; out.push(thrown(() => "a,b".split(own))); own.constructor = { [Symbol.species]: 5 }; out.push(thrown(() => "a,b".split(own)));
    const some = { flags: "u", constructor: function (p, f) { this.f = f; this.exec = s => { calls.push(this.lastIndex); this.lastIndex++; return this.lastIndex > 2 ? { length: 3, 1: "x", 2: "y" } : null; }; } };
    some.constructor[Symbol.species] = some.constructor; out.push(RegExp.prototype[Symbol.split].call(some, "a😀cd").join("|"), RegExp.prototype[Symbol.split].call(some, "abcde", 4).join("|"), calls.splice(0).join());
    out.push(thrown(() => RegExp.prototype[Symbol.split].call({ constructor: undefined, flags: "q" }, "a")), "".split(new Counted("a")).length, "".split(new Counted("")).length, "ab".split(new Counted("")).join("|"), "a1b".split(new Counted("(\\d)")).join("|"), "abc".split(new Counted("b"), 0).length);
    const before = RegExp.prototype.constructor; RegExp.prototype.constructor = Other; out.push("abcbd".split(/c/).join("|")); RegExp.prototype.constructor = before; out.push("abcbd".split(/c/).join("|"));
  }
  {
    const like = { constructor: Object, source: "a+", flags: "g", [Symbol.match]: true }, same = { constructor: RegExp, source: "x", [Symbol.match]: true };
    out.push(RegExp(like), RegExp(like, "i"), RegExp(same) === same, new RegExp({ source: "b", flags: "", [Symbol.match]: true }), new RegExp({ source: "b" }).source);
    const fixed = Object.freeze(/a/g); out.push(thrown(() => fixed.exec("a")), thrown(() => "a".replace(fixed, "b")), thrown(() => "a".match(fixed)), thrown(() => fixed.compile("b")));
    const own = /a/; Object.defineProperty(own, "global", { value: true }); out.push(own.flags);
    let asked = 0; const odd = /a/; odd.lastIndex = { valueOf() { asked++; return 5; } }; out.push(odd.test("ba"), asked);
    const get = Object.getOwnPropertyDescriptor(RegExp.prototype, "flags").get; out.push(get.call({ global: 1, sticky: "x" }), thrown(() => get.call(1)));
    const match = RegExp.prototype[Symbol.match]; RegExp.prototype[Symbol.match] = function (s) { return this.source + s; }; out.push("x".match("y")); RegExp.prototype[Symbol.match] = match;
    out.push(String.raw({ raw: { length: 0.5, 0: "a" } }), Object(Symbol("s")).toString(), Object(Symbol("s")).description, Object.prototype.toString.call(String.prototype), String.prototype.length, Number.prototype.valueOf());
  }
  return out.map(function (x) { return "" + x; }).join("\n");
})()
