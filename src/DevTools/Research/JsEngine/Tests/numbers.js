// Number, Math and the functions that read numbers. Node and the engine have to give the same text.
(function () {
"use strict";
const out = [];
function p(name, ...values) { let s = name + ":"; for (let i = 0; i < values.length; i++) s = s + " " + (values[i] === 0 && 1 / values[i] < 0 ? "-0" : values[i]); out.push(s); }
// The name of the error, or the value.
function t(f) { try { return f(); } catch (e) { return e.name; } }
const some = [0, -0, 1, -1, 0.1, 0.5, 1.5, 2.5, -2.5, 1 / 3, 0.000001234, 1e-7, 123.456, 255, 1e21, 1.7976931348623157e308, 5e-324, 2.2250738585072014e-308, 4503599627370497.5, 9007199254740993, 123456789012345680000, NaN, 1 / 0, -1 / 0];
for (const x of some) p("text", x, x.toString(), x.toLocaleString());
// one below and one above a power of ten, with so many digits that the last rounding decides; and what is a part of the last place
const beside = new Float64Array(1), low32 = new Uint32Array(beside.buffer);
for (let k = -320; k <= 308; k++) {
  let s = "";
  for (let by = -1; by <= 1; by++) { beside[0] = +("1e" + k); low32[0] += by; const x = beside[0]; s = s + " " + [x, x.toPrecision(17), x.toExponential(15), x.toPrecision(16), x.toPrecision(1), x.toExponential(20)].join(" "); }
  p("beside 1e" + k, s);
}
for (let places = 0; places <= 20; places++) for (const x of [0.24, 0.26, 0.49, 0.5, 0.51, 0.99, 1.5, 24.5]) p("last place", (x * +("1e-" + places)).toFixed(places), (-x * +("1e-" + places)).toFixed(places)); // 10 ** -5 is another number in Node 22
for (const x of [4e18, 5e18, 9.3e18, 1.8e19, 1.9e19, 1e20, 9.99e20, 4e14, 9.3e14]) p("64 bits", x.toFixed(0), x.toFixed(1), x.toFixed(4), x.toFixed(17), x.toFixed(18));
for (let k = 0; k < 22; k++) p("halves", (25 * 10 ** k).toPrecision(1), (35 * 10 ** k).toExponential(0), (125 * 10 ** k).toPrecision(2), (1.5 * 2 ** k).toPrecision(1), (2 ** -k * 5).toExponential(3), (2 ** -k).toFixed(k > 0 ? k - 1 : 0));
// in every base
for (let base = 2; base <= 36; base++) for (const x of some) p("base " + base, x.toString(base));
for (const x of [2147483647, 4294967295, 9007199254740991, 9007199254740992, 1e20, 1e300, 0.1 + 0.2, 1e-10, 65535.99999]) p("bases", x.toString(2), x.toString(3), x.toString(7), x.toString(8), x.toString(16), x.toString(32), x.toString(36));
for (const base of [0, 1, 37, -2, NaN, 1 / 0, null, "x", {}]) p("no base", t(() => (5).toString(base)));
p("odd base", (255).toString("16"), (255).toString(16.9), (255).toString(undefined), (255).toString([2]), NaN.toString(2), (-1 / 0).toString(36));
// as the source has them
p("literals", 4503599627370497.5, 9007199254740993, 9007199254740992.99999999, 1_0.5e1, 2.2250738585072011e-308, 5e-324, 2.4703282292062328e-324, 1e999, .5, 5., 0x20000000000003, 0x1fffffffffffff8, 0xffff_ffff_ffff_fc01, 0b100000000000000000000000000000000000000000000000000011, 0o7777777777777777777, 179769313486231580793728971405303415079934132710037826936173778980444968292764750946649e222);
// digits
for (const x of some) for (const k of [0, 1, 2, 3, 5, 10, 20, 100]) p("digits " + k, x.toFixed(k), x.toExponential(k), t(() => x.toPrecision(k)));
for (const x of some) p("all digits", x.toFixed(), x.toExponential(), x.toPrecision(), x.toPrecision(1), x.toPrecision(21));
p("halves", (1.005).toFixed(2), (1.045).toFixed(2), (8.345).toFixed(2), (0.5).toFixed(0), (1.5).toFixed(0), (2.5).toFixed(0), (-0.5).toFixed(0), (-1.5).toFixed(0), (-0.0000001).toFixed(2), (0.05).toFixed(1), (0.04).toFixed(1));
p("carry", (9.995).toFixed(2), (99.99).toFixed(1), (999.9).toPrecision(3), (99.99).toExponential(1), (0.000009999).toPrecision(2), (0.0000009999).toPrecision(2), (1e21).toFixed(2), (999999999999999900000).toFixed(2), (123456).toPrecision(2), (0).toPrecision(5), (0).toExponential(3));
for (const k of [-1, 101, 1e10, -1 / 0]) p("no digits " + k, t(() => (1).toFixed(k)), t(() => (1).toPrecision(k)), t(() => (1).toExponential(k)), t(() => NaN.toFixed(k)), NaN.toPrecision(k), NaN.toExponential(k));
p("odd digits", (1.25).toFixed("1"), (1.25).toFixed(1.9), (1.25).toFixed(-0.9), (1.25).toFixed(NaN), (1.25).toFixed(null), t(() => (1.25).toPrecision(0.9)), t(() => (1.25).toPrecision(NaN)), (1.25).toExponential(null));
p("order", t(() => (1).toString({ valueOf() { throw new RangeError("x"); } })), t(() => (1).toFixed({ valueOf() { return 2; } })));
p("the prototype", Number.prototype.toFixed(2), Number.prototype + 1, Object.prototype.toString.call(Number.prototype));
const self = [(1).toString, (1).toFixed, (1).toExponential, (1).toPrecision, (1).valueOf, (1).toLocaleString];
for (const f of self) p("wrong this", t(() => f.call("1")), t(() => f.call({})), t(() => f.call(undefined)), f.name, f.length);
// as American English writes them
for (const x of [1234, 1234567.891, -1234.5678, 0.0005, 0.0004, 999.9995, 1e21, 1e15, 100, -0.0001, 123456789, 1000, 999]) p("locale", x.toLocaleString(), x.toLocaleString("en-US", { maximumFractionDigits: 0 }), x.toLocaleString("en-US", { minimumFractionDigits: 2 }), x.toLocaleString("en-US", { minimumFractionDigits: 1, maximumFractionDigits: 2 }), x.toLocaleString("en-US", { minimumFractionDigits: 5 }));
p("locale without the zeros that rounding leaves", (1.0001).toLocaleString(), (1234.0004).toLocaleString(), (100.00001).toLocaleString(), (0.1004).toLocaleString(), (0.0001).toLocaleString(), (1.0001).toLocaleString("en-US", { minimumFractionDigits: 2 }), (20.004).toLocaleString("en-US", { maximumFractionDigits: 2 }));
p("no locale", t(() => (1).toLocaleString("en-US", { minimumFractionDigits: 3, maximumFractionDigits: 1 })), t(() => (1).toLocaleString("en-US", { maximumFractionDigits: 101 })), t(() => (1).toLocaleString("en-US", { minimumFractionDigits: -1 })));
// reading
const texts = ["", " ", "1", " 1 ", "+1", "-1", "--1", "1.", ".1", ".", "-.5e1", "1e3", "1e", "1e+", "1E-2x", "e1", "0x10", "-0x10", "0x", "0xg", "0b11", "0B12", "0o17", "0o8", "1_000", "1,5", "Infinity", "-Infinity", "+Infinityx", "infinity", "Inf", "NaN", "0.0000001", "00010", "1e1000", "-1e1000", "1e-1000", "-0", "-0.0", "12px", "\u00a07\ufeff", "\u20287\u2029", "\u00857", "\u180e7", "\t\n\v\f\r 7 \r", "1 2", "9007199254740993", "9007199254740992.99999999", "9007199254740993.00000001", "2.2250738585072011e-308", "2.2250738585072012e-308", "4.9e-324", "2.4703282292062327e-324", "2.4703282292062328e-324", "1.7976931348623158e308", "1.7976931348623159e308", "179769313486231580793728971405303415079934132710037826936173778980444968292764750946649017977587207096330286416692887910946555547851940402630657488671505820681908902000708383676273854845817711531764475730270069855571366959622842914819860834936475292719074168444365510704342711559699508093042880", "0.500000000000000166533453693773481063544750213623046875", "0.1e1", "1e00000000000000000001", "0e999999999999999999999", "123456789012345678901234567890", "0x1fffffffffffff8", "0x20000000000001", "0x20000000000003", "0x40000000000000000000000001", "1..2", "1.2.3", "５"];
for (const s of texts) p("read '" + s.length + "'", +s, Number(s), parseFloat(s), parseInt(s), parseInt(s, 16), parseInt(s, 2), parseInt(s, 36));
p("read others", parseFloat(null), parseFloat(true), parseFloat([1.5, 2]), parseFloat({}), parseFloat(1e21), parseFloat(-0), parseFloat("-0"), parseFloat(), parseInt(), parseInt(null), parseInt(null, 36), parseInt("null", 24), parseInt(0.0000005), parseInt(1e21), parseInt(15.99), parseInt(-0), parseInt("-0"), parseInt([1, 2]));
for (const base of [0, 1, 2, 3, 8, 10, 16, 36, 37, -1, 4294967298, 16.9, "8", null, undefined, NaN, 1 / 0]) p("read in " + base, parseInt("1010", base), parseInt("0x1F", base), parseInt("zz", base), parseInt("9", base), parseInt("-777", base));
p("long", parseInt("100000000000000000000000000000000000001", 2), parseInt("11111111111111111111111111111111111111111111111111111111", 2), parseInt("zzzzzzzzzzzzzzzzzzzz", 36), parseInt("1234567890123456789012", 10), parseInt("1234567012345670123456701", 8), parseInt("fffffffffffffc01", 16), parseInt("2222222222222222222222222222222222222222", 3));
p("Number", Number(), Number(null), Number(undefined), Number(true), Number([]), Number([5]), Number([1, 2]), Number({}), t(() => Number(Symbol())), Number({ valueOf() { return "0x10"; } }));
p("constants", Number.MAX_SAFE_INTEGER, Number.MIN_SAFE_INTEGER, Number.MAX_VALUE, Number.MIN_VALUE, Number.EPSILON, Number.NaN, Number.POSITIVE_INFINITY, Number.NEGATIVE_INFINITY, Number.parseFloat === parseFloat, Number.parseInt === parseInt);
for (const x of [0, -0, 1, 1.5, NaN, 1 / 0, 9007199254740991, 9007199254740992, -9007199254740991, "1", "x", null, undefined, [], {}, true]) p("is", Number.isNaN(x), Number.isFinite(x), Number.isInteger(x), Number.isSafeInteger(x), isNaN(x), isFinite(x));
// Math
const M = [0, -0, 0.3, -0.3, 0.5, -0.5, 1, -1, 1.5, -1.5, 2.5, -2.5, 0.49999999999999994, 4503599627370495.5, 4503599627370497, -4503599627370495.5, 1e300, 5e-324, 1 / 0, -1 / 0, NaN, 4294967296.7, 2147483648];
for (const x of M) p("exact", Math.floor(x), Math.ceil(x), Math.round(x), Math.trunc(x), Math.abs(x), Math.sign(x), Math.sqrt(x), Math.fround(x), Math.clz32(x), Math.imul(x, 3), Math.max(x, 0), Math.min(x, 0), Math.max(x, -0), Math.min(x, -0));
const g = (x) => x === 0 || x !== x || x === 1 / 0 || x === -1 / 0 ? x : +x.toPrecision(13);
for (const x of [0, -0, 1, -1, 0.5, -0.5, 1e-10, -1e-10, 1e-300, 0.1, 2, 10, 100, 700, 710, -745, -750, 1e10, 3.7, NaN, 1 / 0, -1 / 0]) {
  p("near", g(Math.sin(x)), g(Math.cos(x)), g(Math.tan(x)), g(Math.asin(x)), g(Math.acos(x)), g(Math.atan(x)), g(Math.exp(x)), g(Math.log(x)), g(Math.cbrt(x)));
  p("near too", g(Math.sinh(x)), g(Math.cosh(x)), g(Math.tanh(x)), g(Math.asinh(x)), g(Math.acosh(x)), g(Math.atanh(x)), g(Math.expm1(x)), g(Math.log1p(x)), g(Math.log2(x)), g(Math.log10(x)));
}
let r = ""; for (let k = -1074; k < 1024; k++) if (Math.log2(2 ** k) !== k) r = r + " " + k; p("powers of two", r, Math.log2(3), g(Math.log2(0.9999999)), g(Math.log2(1.9999999)), Math.log10(1000), Math.log10(1e15), Math.cbrt(27), Math.cbrt(-8));
for (const x of [Number.MAX_VALUE, -Number.MAX_VALUE, 1.3e308, 5e-324, -5e-324, 2 ** -1022]) for (const f of ["cbrt", "sqrt", "asinh", "acosh", "atan", "atanh", "expm1", "log1p", "log2", "log10", "sinh", "tanh", "fround", "hypot"]) p("ends", f, x, g(Math[f](x)));
for (const x of [0, -0, 1, -1, 2, 0.5, -2, NaN, 1 / 0, -1 / 0]) for (const y of [0, -0, 1, 3, -3, 0.5, NaN, 1 / 0, -1 / 0]) p("two", g(Math.pow(x, y)), g(x ** y), g(Math.atan2(x, y)), g(Math.hypot(x, y)), Math.max(x, y), Math.min(x, y));
p("many", Math.max(), Math.min(), Math.max(1, 2, 3), Math.min(3, "1", 2), Math.max(NaN, 1), Math.max(1, NaN), Math.max(1, "x"), Math.min(null, 1), Math.max(undefined, 1), Math.hypot(), Math.hypot(3, 4), Math.hypot(1, 2, 3), Math.hypot(1e200, 1e200), Math.hypot(NaN, 1 / 0), Math.hypot(-5), Math.hypot(1e-200, 1e-200));
let calls = ""; p("all arguments", Math.max(NaN, { valueOf() { calls += "a"; return 1; } }, { valueOf() { calls += "b"; return 2; } }), calls, t(() => Math.max(1, Symbol())), Math.hypot({ valueOf() { calls += "c"; return 3; } }, 4), calls);
p("none", Math.floor(), Math.abs(), Math.sqrt(), Math.pow(), Math.pow(2), Math.atan2(1), Math.imul(), Math.clz32(), Math.sign(), Math.round());
p("bits", Math.imul(0xffffffff, 5), Math.imul(65536, 65536), Math.imul(123456789, 987654321), Math.clz32(-1), Math.clz32(1), Math.clz32(0.5), Math.clz32(4294967296), Math.fround(5.05), Math.fround(1e40), Math.fround(1e-50), Math.fround(16777217));
p("Math", Math.PI, Math.E, Math.LN2, Math.LN10, Math.LOG2E, Math.LOG10E, Math.SQRT2, Math.SQRT1_2, Math.max.length, Math.hypot.length, Math.random.length, Math.sin.name);
let low = 1, high = 0, sum = 0; for (let k = 0; k < 20000; k++) { const x = Math.random(); low = Math.min(low, x); high = Math.max(high, x); sum += x; } p("random", low >= 0 && low < 0.01, high < 1 && high > 0.99, Math.abs(sum / 20000 - 0.5) < 0.02);
return out.join("\n");
})()
