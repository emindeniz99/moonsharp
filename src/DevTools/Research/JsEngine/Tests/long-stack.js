// The places of errors in a long text, with every kind of line end: around the marks that the engine keeps for it, in any order, and against a count of our own.
(function () {
  const ends = ["\n", "\r\n", "\r", String.fromCharCode(0x2028), String.fromCharCode(0x2029)], out = []; let text = "(function (all) {", n = 0, seed = 7;
  const random = k => (seed = seed * 48271 % 2147483647) % k;
  while (text.length < 200000) { text += ends[random(5)].repeat(1 + random(3)) + " ".repeat(random(60)) + "all.push(function () { return new Error('" + n++ + "').stack; });"; if (random(40) === 0) text += "/*" + "x".repeat(random(9000)) + "*/"; }
  const all = []; (0, eval)(text + "})\n//# sourceURL=long.js")(all);
  const place = k => { const at = text.indexOf("new Error('" + k + "'"); let line = 1, start = 0; for (let i = 0; i < at; i++) { const c = text[i]; if (c === "\r" && text[i + 1] === "\n") continue; if (ends.includes(c)) { line++; start = i + 1; } } return line + ":" + (at - start + 1); };
  let wrong = 0; for (let k = 0; k < 400; k++) { const which = random(n), stack = all[which]().split("\n")[1]; if (!stack.includes(":" + place(which) + ")") && !stack.endsWith(":" + place(which))) { wrong++; if (wrong < 4) out.push(stack + " and not " + place(which)); } }
  const t = Date.now(); for (let k = 0; k < 20000; k++) all[n - 1](); out.push("wrong: " + wrong, "fast: " + (Date.now() - t < 1500)); return out.join("\n");
})()
