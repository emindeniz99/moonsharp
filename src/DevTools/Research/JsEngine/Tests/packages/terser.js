// A compiler that makes scripts small: our tests with every way of it, its trees, names and source maps.
const whole = (name, f) => { let s; try { s = f(); } catch (e) { s = "! " + e.name + ": " + e.message; } if (typeof s !== "string") s = show(s); for (let k = 0; k * 1500 < s.length || k === 0; k++) log(name + " " + k, () => s.slice(k * 1500, k * 1500 + 1500)); };
const texts = require("./texts.json"), minify = lib.minify_sync, said = (name, options) => whole(name, () => { const r = minify(texts[name.split(" ")[0]], options); return r.code + (r.map ? "\n" + r.map : ""); });
for (const k in texts) said(k, { sourceMap: true, ecma: 2020 });
for (const k of ["language", "semantics", "patterns", "syntax", "closures", "generator-loops"]) {
	said(k + " hard", { ecma: 5, toplevel: true, compress: { passes: 3, unsafe: true, unsafe_math: true, pure_getters: true, keep_fargs: false }, mangle: { properties: { regex: /^_/ } }, format: { comments: "all" } });
	said(k + " beautiful", { compress: false, mangle: false, format: { beautify: true, quote_style: 1, braces: true } });
}
log("tree", () => JSON.stringify(minify(texts.parts, { format: { spidermonkey: true, code: false }, compress: false, mangle: false }).ast ?? null).length);
log("names", () => { const nameCache = {}; const code = ["let abc = 1, def = abc + 1; f(def)", "f(abc, def)"].map(c => minify(c, { nameCache, toplevel: true, compress: false }).code); return [code, nameCache]; });
log("a mistake", () => { try { minify("let a = ;"); } catch (e) { return [e.name, e.message, e.line, e.col, e.pos]; } });
