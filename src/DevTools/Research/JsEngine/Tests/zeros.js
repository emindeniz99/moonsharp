// Many texts that begin with the character 0, or have one early: on Mono and IL2CPP their .NET hash is that of the part before it. And many numbers in one function.
(function () {
  const out = [], n = 30000, start = Date.now();
  for (const p of ["\0", "ab\0", "\0\0"]) {
    const keys = Array.from({ length: n }, (_, i) => p + i), m = new Map(), s = new Set(), o = {};
    for (const k of keys) { m.set(k, k.length); s.add(k); o[k] = k.length; }
    let sum = 0; for (const k of keys) sum += m.get(k) + o[k] + (s.has(k) ? 1 : 0); out.push(sum, m.size, s.size, Object.keys(o).length, m.has(p), p + "5" in o);
  }
  out.push(new Function("let s = 0; " + Array.from({ length: 12000 }, (_, i) => "s += " + i * 3 + ";").join(" ") + "return s;")());
  out.push("fast: " + (Date.now() - start < 3000)); return out.join("\n");
})()
