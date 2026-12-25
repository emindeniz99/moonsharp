// Long texts from many parts: chains that share their characters, and texts that go on in two ways.
(function () {
const o = []; const codes = {}; let known = 0; const h = s => { let x = 0; for (let i = 0; i < s.length; i++) { const c = "c" + s[i]; if (codes[c] === undefined) codes[c] = ++known; x = (x * 31 + codes[c]) % 1000000007; } return s.length + "/" + x; };
let s = ""; for (let i = 0; i < 3000; i++) s = s + "ab" + i; o.push(h(s));
let a = ""; for (let i = 0; i < 500; i++) a += "x" + i; const b1 = a + "left", b2 = a + "right"; let c1 = b1, c2 = b2; for (let i = 0; i < 300; i++) { c1 += i; c2 += "-" + i; } o.push(h(a), h(b1), h(b2), h(c1), h(c2));
let base = ""; for (let i = 0; i < 400; i++) base += i; const many = []; for (let i = 0; i < 50; i++) many.push(base + "#" + i); for (let i = 0; i < 50; i += 7) o.push(h(many[i])); o.push(h(base));
let p = ""; for (let i = 0; i < 1000; i++) p = i + p; o.push(h(p)); let q = ""; for (let i = 0; i < 1000; i++) q = i + q + i; o.push(h(q));
let r = ""; for (let i = 0; i < 1000; i++) { r += i; if (i % 100 === 99) o.push(h(r)); } let d = "abc"; for (let i = 0; i < 14; i++) d = d + d; o.push(h(d));
let steps = [""]; for (let i = 1; i < 600; i++) steps.push(steps[i - 1] + "k" + i); o.push(h(steps[599]), h(steps[300]), h(steps[150]), steps[599].substring(steps[599].length - 4)); let t = steps[400]; t += "t"; let u = steps[400]; u += "u"; o.push(h(t), h(u), h(steps[401]));
let n = ""; for (let i = 0; i < 400; i++) n += i; n += 5; n += true; n += null; n += undefined; n += 1.5; n += [1, 2]; n += { toString() { return "obj"; } }; o.push(h(n));
let e = ""; for (let i = 0; i < 400; i++) e += i; const same = e + "", twice = e + e, eq = (e + "z") === (e + "z"); o.push(h(same), h(twice), eq, e + "a" < e + "b", (e + "k") in { [e + "k"]: 1 });
const f = () => { let z = ""; for (let i = 0; i < 700; i++) { z += "z"; if (i === 350) o.push(h(z)); } return z; }; o.push(h(f()), h(f() + f()));
return o.join("\n");
})()
