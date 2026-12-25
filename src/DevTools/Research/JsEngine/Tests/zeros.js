// Where a zero has its sign: IL2CPP's Math.Max, Math.Round and Math.Pow have other ideas of -0 than .NET.
(function () {
const out = [], say = (...parts) => out.push(parts.join(" "));
const z = x => Object.is(x, -0) ? "-0" : String(x);
const f = l => { const g = function () { }; Object.defineProperty(g, "length", { value: l }); return z(g.bind(null).length); };
say([-0, 0, -0.5, 0.5, -0.9, -1, 1.5].map(f).join());
for (const n of ["fround", "trunc", "round", "ceil", "floor", "sign", "abs", "sqrt", "sin", "tan", "asin", "atan", "sinh", "tanh", "asinh", "atanh", "expm1"]) say(n, [-0, 0, -1e-320, -0.3, -0.5, 0.4].map(x => z(Math[n](x))).join());
say(z(Math.max(-0, 0)), z(Math.max(0, -0)), z(Math.min(0, -0)), z(Math.min(-0, 0)), z(Math.max(-0, -0)), z(Math.atan2(-0, 1)), z(Math.pow(-0, 3)), z(Math.pow(-0, 2)), z(Math.hypot(-0)));
let a = -0, b = 0, m = 1; say(z(a + a), z(a + b), z(a - b), z(b - a), z(a * m), z(b * -m), z(a / 3), z(-b), z(b % -5), z(-5 % 5), z(a % 5), z(+"-0"), z(Number("-0")), z(parseFloat("-0")), z(JSON.parse("-0")), z(-0 | 0), z(a++), z(a--), z(~~a));
say([new Float32Array([-0]), new Float64Array([-0]), new Int8Array([-0])].map(x => z(x[0])).join(), z([-0].indexOf(0)), [-0].includes(0), z([3, -0][1]), z(new Map([[-0, 1]]).keys().next().value), z([-0, 0].sort()[0]), z(Math.round(-0.2)), z(Number.parseInt("-0")), z((-0).toFixed(1)), z(Reflect.get([-0], 0)));
if (Math.f16round) { const s = [-0, 0, -1e-9].map(x => z(Math.f16round(x))).join(); if (s !== "-0,0,-0") say("f16round", s); } // Node 22 has none
return out.join("\n");
})()
