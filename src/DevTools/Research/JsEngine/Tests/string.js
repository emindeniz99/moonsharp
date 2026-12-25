// The methods of texts, and those of a pattern that they call: against Node.
(function () {
  const out = [];
  function show(x) { return x === null ? "null" : x === undefined ? "undefined" : Array.isArray(x) ? "[" + x.map(show).join("|") + "]" : typeof x === "string" ? "'" + x + "'" : "" + x; }
  function t(f) { try { out.push(show(f())); } catch (e) { out.push(e.name + ": " + e.message); } }
  function k(f) { try { out.push(show(f())); } catch (e) { out.push(e.name); } }
  const s = "abcabc", u = "a😀b\ud800c";

  t(() => [s.charAt(1), s.charAt(-1), s.charAt(9), s.charAt("2"), s.charAt(1.9), s.charAt(NaN), s.charAt()]);
  t(() => [s.charCodeAt(1), s.charCodeAt(-1), s.charCodeAt(), u.charCodeAt(1)]); t(() => [u.codePointAt(1), u.codePointAt(2), u.codePointAt(4), u.codePointAt(9), u.codePointAt(-1)]);
  t(() => [s.at(0), s.at(-1), s.at(-7), s.at(6), s.at("x")]);
  t(() => [s.substring(1, 3), s.substring(3, 1), s.substring(-1, 2), s.substring(2), s.substring(NaN, 1), s.substring(2, undefined), s.substring(0, Infinity)]);
  t(() => [s.slice(1, 3), s.slice(3, 1), s.slice(-2), s.slice(-3, -1), s.slice(2, undefined), s.slice(), s.slice(-99, 2)]);
  t(() => [s.substr(1, 3), s.substr(-2), s.substr(-2, 1), s.substr(2, -1), s.substr(9, 1), s.substr(1, undefined), s.substr(-9, 2), s.substr(1, Infinity)]);
  t(() => ["a".concat("b", 1, null, undefined, [1, 2]), "".concat(), "x".concat({})]);
  t(() => ["ab".repeat(3), "a".repeat(5), "ab".repeat(0), "".repeat(9), "ab".repeat(1.9), "a".repeat()]); t(() => "a".repeat(-1)); t(() => "a".repeat(Infinity)); t(() => "ab".repeat(2 ** 30));
  t(() => ["a".padStart(4), "a".padStart(4, "xyz"), "a".padEnd(6, "xyz"), "abc".padEnd(2, "x"), "a".padEnd(4, ""), "a".padStart(3, undefined), "a".padStart(NaN), "a".padStart(3, 7)]);
  t(() => [" \t\n\v\f\r\u00a0\ufeff\u2028\u3000a b \u1680\u200a".trim(), "  a ".trimStart(), "  a ".trimEnd(), "\u180e\u200b".trim().length, "".trim(), " ".trim(), "\x85".trim().length]);
  t(() => [String.prototype.trimLeft === String.prototype.trimStart, String.prototype.trimRight.name, "".trim.length, "".padEnd.length, "".replace.length, "".at.name]);

  t(() => [s.indexOf("c"), s.indexOf("bc", 2), s.indexOf("x"), s.indexOf(""), s.indexOf("", 3), s.indexOf("", 99), s.indexOf("a", -5), "undefined".indexOf(), s.indexOf("abcabcd"), s.indexOf("c", 5), s.indexOf("c", 6)]);
  t(() => [s.lastIndexOf("c"), s.lastIndexOf("bc", 3), s.lastIndexOf("x"), s.lastIndexOf(""), s.lastIndexOf("", 3), s.lastIndexOf("a", -5), s.lastIndexOf("b", -5), s.lastIndexOf("a", NaN), s.lastIndexOf("abcabcd"), s.lastIndexOf("abcabcd", -1), s.lastIndexOf("c", 2), "".lastIndexOf("")]);
  t(() => [s.includes("ca"), s.includes("ca", 3), s.includes(""), s.startsWith("ab"), s.startsWith("bc", 1), s.startsWith("", 9), s.endsWith("bc"), s.endsWith("ab", 5), s.endsWith("", 0), s.endsWith("abcabcabc"), "a1".includes(1)]);
  t(() => s.includes(/a/)); t(() => s.startsWith(/a/)); t(() => s.endsWith(/a/)); t(() => { const r = /a/; r[Symbol.match] = false; return "x/a/".includes(r); });

  t(() => ["aBcß".toUpperCase(), "ŉǰΐﬁﬃ".toUpperCase(), "ᾳᾼᾲ".toUpperCase(), "𐐨".toUpperCase(), "İI".toLowerCase().length, "𐐀Ǆǅ".toLowerCase(), "abc".toUpperCase(), "ABC".toLowerCase(), "ı".toUpperCase()]);
  t(() => ["Σ".toLowerCase(), "ΑΣ".toLowerCase(), "ΑΣΑ".toLowerCase(), "Α\u0301Σ\u0301".toLowerCase(), "ΑΣ.Α".toLowerCase(), "ΑΣ Α".toLowerCase(), "𐐀Σ".toLowerCase(), "1Σ".toLowerCase(), "Σ Σ".toLowerCase(), "Α:Σ:Α".toLowerCase()]);
  t(() => { let h = 0, n = 0; for (let c = 0; c < 0x110000; c++) { const x = String.fromCodePoint(c), up = x.toUpperCase(), low = x.toLowerCase(); if (up !== x || low !== x) { n++; for (let i = 0; i < up.length; i++) h = (h * 31 + up.charCodeAt(i)) | 0; for (let i = 0; i < low.length; i++) h = (h * 31 + low.charCodeAt(i)) | 0; } } return [n, h]; });
  // normalize asks .NET, which knows ASCII only in a program with invariant globalization, as this one is.
  t(() => ["abc".normalize("NFKD"), "a".normalize(), "".normalize("NFD")]); t(() => "a".normalize("x"));
  t(() => [["b", "a", "C", "A", "c", "B", "_", "1", "-", " ", "10", "2", "ab", "aB", "Ab", "a b"].map(x => ["b", "a", "C", "A", "c", "B", "_", "1", "-", " ", "10", "2", "ab", "aB", "Ab", "a b"].map(y => x.localeCompare(y)).join("")).join("/")]);
  t(() => [u.isWellFormed(), "a😀".isWellFormed(), "\ude00".isWellFormed(), u.toWellFormed(), "\ude00\ud83d".toWellFormed(), "ab".toWellFormed()]);
  t(() => [String.fromCharCode(), String.fromCharCode(65), String.fromCharCode(65, 66.9, "67", 65536 + 68), String.fromCodePoint(65, 0x1f600), String.fromCodePoint()]); t(() => String.fromCodePoint(-1)); t(() => String.fromCodePoint(1.5)); k(() => String.fromCodePoint(0x110000));
  t(() => [String.raw({ raw: ["a", "b", "c"] }, 1, 2, 3), String.raw({ raw: "xyz" }, 0, 1), String.raw({ raw: [] }), String.raw({ raw: { length: 2, 0: "p", 1: "q" } })]); k(() => String.raw());
  t(() => ["a".anchor('x"y'), "a".big(), "a".link("u"), "a".fontcolor("red"), "a".sub(), "a".fixed(), "a".strike(), "a".italics(), "a".fontsize(7), "a".bold(), "a".blink(), "a".small(), "a".sup()]);

  t(() => ["a,b,c".split(","), "a,b,c".split(",", 2), "abc".split(""), "abc".split("", 2), "a".split(), "".split(""), "".split(","), ",a,".split(","), "a,b".split(",", 0), "abcabc".split("bc"), "a,b".split(",", -1), "a,b".split(",", undefined), "a1b".split(1)]);
  t(() => ["a1b22c".split(/\d+/), "a1b2c".split(/(\d)/), "abc".split(/(?:)/), "".split(/a/), "".split(/(?:)/), "abc".split(/b/, 1), "A<B>bold</B>".split(/<(\/)?([^<>]+)>/), "aXbxc".split(/x/i), "ab".split(/$/), "test".split(/(?=s)/), "a b  c".split(/ /g), "aab".split(/a*?/), "aab".split(/a*/), "😀a".split(/(?:)/u), "abc".split(/b/y), "a1b2".split(/(\d)/, 3)]);
  t(() => ["abab".replace("b", "x"), "abab".replaceAll("b", "x"), "abab".replaceAll("", "-"), "abc".replace("", "-"), "abc".replace("x", "y"), "aaa".replaceAll("aa", "b"), "abc".replace("b", "[$&$`$'$$$1$<a>$]"), "abc".replace("b"), "a.b".replace(".", "$$"), "a1b".replace(1, 2)]);
  t(() => ["abab".replace("b", (m, i, all) => m + i + all), "abab".replaceAll("b", (m, i) => i), "abab".replaceAll("", (m, i) => i), "abc".replace("b", () => "$&"), "abc".replace("b", () => undefined)]);
  t(() => ["aBcb".replace(/b/i, "x"), "aBcb".replace(/b/gi, "[$&]"), "2026-12-25".replace(/(\d+)-(\d+)-(\d+)/, "$3.$2.$1 $4 $10 $01 $00 $0"), "abc".replace(/(?<x>b)(?<y>z)?/, "<$<x>$<y>$<q>$<x"), "abc".replace(/b/, "$<x>"), "abc".replace(/(?:)/g, "-"), "😀b".replace(/(?:)/gu, "-"), "abc".replace(/b/, "$`|$'"), "aaa".replace(/a/y, "b"), "aab".replace(/a/gy, "x"), "abc".replace(/(b)(c)(d)?/, "[$3$2$1]"), "abcdefghijkl".replace(/(a)(b)(c)(d)(e)(f)(g)(h)(i)(j)(k)/, "$11$10$1$12")]);
  t(() => ["a1b22".replace(/(\d)(\d)?/g, (m, a, b, i, all) => "<" + [m, a, b, i, all].join() + ">"), "ab".replace(/(?<n>b)/, function () { return arguments.length + arguments[4].n; }), "abc".replace(/./g, c => c.replace(/b/, "[$&]")), "x".replace(/x/, () => null)]);
  t(() => { const r = /a/g; r.lastIndex = 2; const x = "aaaa".replace(r, "b"), y = r.lastIndex, z = /a/y; z.lastIndex = 1; return [x, y, "aaaa".replace(z, "b"), z.lastIndex, "ba".replace(z, "c"), z.lastIndex]; });
  t(() => ["abcabc".match(/b(c)/), "abcabc".match(/b/g), "abc".match(/x/g), "abc".match(/x/), "abc".match("b"), "aab".match(/a*?/g), "abc".match(), "a.c".match("."), "😀".match(/(?:)/gu).length, "😀".match(/(?:)/g).length, "abc".match(null)]);
  t(() => ["abc".search(/c/), "abc".search("b"), "abc".search(/x/), "abc".search(), "a.b".search("."), (() => { const r = /b/g; r.lastIndex = 2; return ["abab".search(r), r.lastIndex]; })()]);
  t(() => [...("a1b22".matchAll(/(\w)(\d+)/g))].map(m => [m.index, m[0], m[1], m[2]].join())); t(() => [..."aab".matchAll("a")].map(m => m.index)); t(() => [..."aba".matchAll(/a|(b)/g)].length);
  t(() => "a".matchAll(/a/)); t(() => "a".replaceAll(/a/, "b")); t(() => ["aa".replaceAll(/a/g, "b")]);
  for (const name of ["replace", "split", "match", "search", "trim", "at", "padEnd", "indexOf", "toUpperCase", "concat"]) { k(() => String.prototype[name].call(null)); t(() => String.prototype[name].call(12.5, 2)[0]); }
  t(() => String.prototype.toString.call({}));

  t(() => { const r = /a|(?:)/g; r.lastIndex = 1; const i = "aba".matchAll(r), n = i.next(); return [n.done, n.value.index, r.lastIndex, [...i].map(m => m.index), i.next().done, i.next().value, i[Symbol.toStringTag], i[Symbol.iterator]() === i]; });
  t(() => { class R extends RegExp { exec(s) { const m = super.exec(s); if (m) m.x = "x" + m[0]; return m; } } return [..."aab".matchAll(new R("a", "g"))].map(m => m.x + m.index); });
  t(() => { let n = ""; for (const m of "a1b2".matchAll(/([a-z])(\d)/g)) { n += m[2] + m[1]; if (m[1] === "b") break; } return n; });
  // An error in what a method calls comes out of it.
  const bad = { toString() { throw new RangeError("text"); }, valueOf() { throw new RangeError("number"); } }, stop = function () { throw new RangeError("call"); };
  for (const f of ["replace", "split", "match", "search", "matchAll"]) t(() => "a"[f]({ [Symbol[f]]: stop }));
  for (const f of ["replace", "split", "match", "search", "matchAll", "replaceAll", "indexOf", "lastIndexOf", "includes", "startsWith", "endsWith", "concat", "padEnd", "localeCompare", "normalize", "at", "repeat", "anchor"]) { t(() => "a"[f](bad)); t(() => String.prototype[f].call(bad, "a")); }
  for (const f of ["slice", "split", "padStart", "replace", "replaceAll", "indexOf", "substr"]) t(() => "a"[f]("a", bad));
  t(() => "a".replace("a", stop)); t(() => "a".replaceAll("a", stop)); t(() => "a".replace(/a/, stop)); t(() => "a".replace(/a/g, () => bad)); t(() => { const r = /a/g; r.exec = stop; return "a".replace(r, "b"); });
  for (const f of ["match", "search", "replace", "test"]) t(() => { const r = /a/g; r.exec = stop; return f === "test" ? r.test("a") : "a"[f](r, "x"); });
  t(() => { const r = /a/g; r.lastIndex = bad; return r.exec("a"); }); t(() => String.fromCharCode(1, bad)); t(() => String.raw({ raw: { length: 1, 0: bad } }));

  // What a script changed: the way of the standard.
  t(() => { const r = /a/g; let n = 0; r.exec = function (s) { n++; return RegExp.prototype.exec.call(this, s); }; return ["banana".replace(r, "o"), n, "banana".match(r), n, r.test("a"), n, "banana".search(r), n]; });
  t(() => { const p = { [Symbol.replace](s, x) { return "R" + s + x; }, [Symbol.split](s, n) { return "S" + s + n; }, [Symbol.match](s) { return "M" + s; }, [Symbol.search](s) { return "F" + s; }, [Symbol.matchAll](s) { return "A" + s; }, flags: "g" }; return ["x".replace(p, 1), "x".split(p, 2), "x".match(p), "x".search(p), "x".matchAll(p), "x".replaceAll(p, 3)]; });
  t(() => { class R extends RegExp { exec(s) { const m = super.exec(s); if (m) m[0] = m[0] + "!"; return m; } } const r = new R("a", "g"); return ["aba".match(r), r.test("b"), r instanceof R, r.flags]; });
  t(() => RegExp.prototype[Symbol.replace].call({ flags: "", exec() { return { length: 3, 0: "bc", 1: "X", index: 1, groups: { n: "N" } }; } }, "abcd", "[$1$2$&$<n>$']"));
  t(() => RegExp.prototype[Symbol.match].call({ flags: "", exec() { return 1; } }, "a")); t(() => RegExp.prototype.test.call({ exec() { return {}; } }, "a")); k(() => RegExp.prototype[Symbol.match].call(1, "a"));
  t(() => [RegExp.prototype[Symbol.replace].name, RegExp.prototype[Symbol.split].length, RegExp[Symbol.species] === RegExp]);
  return out.join("\n");
})()
