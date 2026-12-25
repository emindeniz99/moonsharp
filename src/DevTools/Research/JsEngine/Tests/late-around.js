// A function inside one with an eval of code that is not strict, or inside a `with`, asks for its names when it runs: no function of such a text is late.
(function () {
  const out = [], log = (name, ...v) => out.push(name + ": " + v.map(x => JSON.stringify(x)).join(" "));
  function around(text) { eval(text); return function () { /* ...................................................................................... */ return typeof added + typeof out; }; } log("eval around", around("var added = 1")(), around("")(), around("var out = 1")());
  const within = new Function("o", "with (o) { return function () { /* ............................................................................................ */ return added; } }"); log("with around", within({ added: 7 })()); // a text of its own: one `with` is enough for all of a text
  const arrow = (text, f = () => { /* ............................................................................................... */ return typeof added; }) => { eval(text); return [f(), (() => { /* ........................................................................................... */ return typeof added; })()]; }; log("parameters", arrow("var added = 1"), arrow(""));
  return out.join("\n");
})()
