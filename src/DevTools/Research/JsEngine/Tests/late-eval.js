// Functions that are compiled at their first call, beside a direct eval: only what is around the eval is compiled at once.
(function () {
  const out = [], log = (name, ...v) => out.push(name + ": " + v.map(x => JSON.stringify(x)).join(" "));
  function beside() { "use strict"; let k = 1; const f = () => { /* ....................................................................................... */ return ++k; }; return [f(), eval("k += 10; f()"), f()]; } log("eval beside", beside());
  function inside(a) { let n = a; return (function () { /* ............................................................................................ */ return eval("n + a"); })(); } log("eval inside", inside(4));

  const secret = 5; function asks() { /* ................................................................................................. */ return eval("secret + 1"); } log("only the eval names it", asks());
  function far(n) { /* ........................................................................................................ */ out.push("far"); return n ? far(n - 1) : out.length > 3; } log("far from it", far(1));
  const own = (function () { "use strict"; let n = 1; function up() { /* ............................................................................ */ return ++n; } up(); eval("n *= 5; up()"); return [n, up()]; })(); log("shared", own);
  return out.join("\n");
})()
