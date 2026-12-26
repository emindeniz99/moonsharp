// A formatter with its own parsers and printers: our tests, and small texts of other languages.
const plugins = [require("prettier/plugins/babel"), require("prettier/plugins/estree"), require("prettier/plugins/typescript"), require("prettier/plugins/postcss"), require("prettier/plugins/markdown"), require("prettier/plugins/yaml"), require("prettier/plugins/html"), require("prettier/plugins/acorn"), require("prettier/plugins/graphql")].map(m => m.default ?? m), texts = require("./texts.json");
const wait = [], say = (name, text, options) => wait.push([name, lib.format(text, { plugins, ...options }).then(s => s, e => "! " + e.name + ": " + String(e.message).split("\n")[0])]);
for (const k in texts) say(k, texts[k], { parser: "babel" });
for (const k of ["language", "patterns", "syntax", "private"]) { say(k + " narrow", texts[k], { parser: "acorn", printWidth: 40, semi: false, singleQuote: true }); say(k + " as TypeScript", texts[k], { parser: "typescript" }); }
say("css", "a{color:red;b:c}@media (max-width:100px){.x>.y,.z:hover{margin:0 0 0 0}}", { parser: "css" });
say("scss", "$a:1px;@mixin m($x){width:$x}.a{&:hover{@include m(2px)}}", { parser: "scss" });
say("markdown", "# a\n* b\n* c\n\n| a | b |\n|--|:-:|\n| 1 | 22222 |\n\n```js\nlet  a=1\n```\n1. x\n1. y", { parser: "markdown" });
say("yaml", "a:   1\nb:\n    - x\n    -   {y: 2,   z: [1,2]}\n# c\nd: |\n   text\n", { parser: "yaml" });
say("html", "<!doctype html><ul><li>a<li>b</ul><script>let  a=1</script><style>a{b:c}</style><p>some <b>text</b>, more", { parser: "html" });
say("graphql", "query Q($a:Int=1){f(a:$a){...on X{b}}}", { parser: "graphql" });
say("types", "type A<T extends B=C>={[K in keyof T]?:T[K]}|(new()=>void);enum E{A=1,B}declare module 'x'{export let y:readonly string[]}abstract class Q<in out T>{private constructor(readonly a:T){super()}}", { parser: "typescript" });
say("a mistake", "let a = ;", { parser: "babel" });
wait.push(["cursor", lib.formatWithCursor("foo  ( 1 )", { cursorOffset: 3, parser: "babel", plugins }).then(r => r.cursorOffset + r.formatted)], ["check", lib.check("a;\n", { parser: "babel", plugins })]);
Promise.all(wait.map(w => w[1])).then(all => all.forEach((text, k) => String(text).split("\n").forEach((line, n) => log(wait[k][0] + " " + n, () => line))));
