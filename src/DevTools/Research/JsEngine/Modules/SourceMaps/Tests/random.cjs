// random.cjs PACKAGES FOLDER SEED COUNT: writes COUNT random programs of several files in TypeScript into FOLDER, and makes scripts with maps from each with esbuild and TypeScript, which are
// in PACKAGES/node_modules. Each script prints the stack of the errors that its functions throw. random.sh compares what Node and the engine print.
const fs = require("fs"), path = require("path");
const [, , packages, folder, seed, count] = process.argv;
const esbuild = require(path.join(packages, "node_modules/esbuild")), ts = require(path.join(packages, "node_modules/typescript"));

let state;
const next = n => { state = Math.imul(state ^ state >>> 15, 0x2c1b3c6d) + 0x9e3779b9 | 0; const x = Math.imul(state ^ state >>> 13, 0x297a2d39); return ((x ^ x >>> 16) >>> 0) % n; };
const pick = (...all) => all[next(all.length)], maybe = (n, text) => next(n) === 0 ? text : "";
const words = ["enemy", "spawn", "target", "damage", "über", "speed", "wave", "score", "level", "hit"];

function program() {
  const files = {}, known = [], files_ = 2 + next(3);
  let id = 0;

  for (let f = 0; f < files_; f++) {
    const lines = [], from = {}, name = () => pick(...words) + "_" + id++;
    const gap = () => { for (let k = next(3); k > 0; k--) lines.push(pick("", "// a line that says 😀 nothing", "/* two\n   lines */", "type T" + id++ + " = { a: number, b?: string };", "interface I" + id++ + " { x: number }")); };
    const use = () => {
      const one = pick(...known);
      if (one.file !== f) (from[one.file] ??= new Set()).add(one.name.split(".")[0]);
      return one.call;
    };
    const bad = v => {
      const calls = known.length > 0 && next(5) > 1 ? use() : null;
      if (calls) return calls.replace("X", v);
      return pick(`(null as any).${pick(...words)}`, `(${v} as any).${pick(...words)}.${pick(...words)}`, `(${v} as any).${pick(...words)}()`, `raise("${pick(...words)} 😀")`, `(1).toFixed(101)`, `(undefined as any)()`);
    };
    const body = (v, depth = 0) => {
      const tab = "\t".repeat(depth + 1);
      const at = pick(
        `return ${bad(v)};`, `const more = ${v} * 2 + ${next(100)};\n${tab}return more + ${bad(v)};`, `if (${v} > ${next(5)}) {\n${tab}\treturn ${bad(v)};\n${tab}}\n${tab}return [${v},\n${tab}\t${bad(v)}];`,
        `return [1, 2].map(each => ${bad("each")});`, `return [3].map(function (each) {\n${tab}\treturn ${bad("each")};\n${tab}});`, `const inner = (part: number) => ${bad("part")};\n${tab}return inner(${v});`,
        `for (const each of [${v}]) {\n${tab}\t${bad("each")};\n${tab}}`, `throw new ${pick("Error", "TypeError")}("no ${pick(...words)}");`, `const text = \`a \${${v}}\nb \${${bad(v)}}\`;\n${tab}return text;`,
        `function local(part: number): any {\n${tab}\treturn ${bad("part")};\n${tab}}\n${tab}return local(${v} + 1);`, `try { ${bad(v)}; } finally { ${v}; }`, `return { a: 1, get b(): any { return ${bad(v)}; } }.b;`);
      return at;
    };

    lines.push(`function raise(text: string): never { throw new Error(text); }`);

    for (let k = 3 + next(6); k > 0; k--) {
      gap();
      const n = name();

      switch (next(5)) {
        case 0: case 1: lines.push(`export function ${n}(value: number${maybe(2, ", other = 1")}): any {`, "\t" + body("value"), "}"); known.push({ file: f, name: n, call: n + "(X)" }); break;
        case 2: lines.push(`export const ${n} = (value: number): any => ${pick("{\n\t" + body("value") + "\n}", bad("value"))};`); known.push({ file: f, name: n, call: n + "(X)" }); break;
        case 3: {
          const c = n[0].toUpperCase() + n.slice(1), m = pick(...words), s = pick(...words) + "s", isArray = next(3) === 0;
          lines.push(`export class ${c} ${isArray ? "extends Array " : ""}{`, `\tprivate ${maybe(2, "readonly ")}count: number = 1;`, ...(next(3) === 0 && !isArray ? [`\tconstructor(value: number) {`, "\t\t" + body("value", 1), "\t}"] : []),
            `\t${m}(value: number): any {`, "\t\t" + body("value", 1), "\t}", `\tstatic ${s}(value: number): any {`, "\t\t" + body("value", 1), "\t}", "}");
          known.push({ file: f, name: c, call: `new ${c}(X).${m}(X)`.replace("X", "1") }, { file: f, name: c, call: `${c}.${s}(X)` });
          break;
        }
        case 4: lines.push(`export const ${n} = { deep: { ${pick(...words)}: 1, run(value: number): any {`, "\t" + body("value"), "} } };"); known.push({ file: f, name: n, call: n + ".deep.run(X)" }); break;
      }
    }

    const imports = Object.entries(from).map(([k, names]) => `import { ${[...names].join(", ")} } from "./${k % 2 ? "deep/" : ""}part${k}${"JS"}";`.replace("./", f % 2 ? "../" : "./"));
    files[`${f % 2 ? "deep/" : ""}part${f}.ts`] = imports.join("\n") + "\n" + lines.join("\n") + "\n";
  }

  const main = [], names = new Set(known.map(k => k.file + ":" + k.name));
  for (const n of names) main.push(`import { ${n.split(":")[1]} } from "./${n[0] % 2 ? "deep/" : ""}part${n[0]}JS";`);
  main.push(`declare const console: any;`, `function show(f: () => any) {\n\ttry { f(); console.log("fine"); }\n\tcatch (e: any) { console.log(e.stack); }\n}`);
  for (const k of known) main.push(`show(() => ${k.call.replace("X", next(9))});`);
  files["main.ts"] = main.join("\n") + "\n";
  return files;
}

for (let n = +seed; n < +seed + +count; n++) {
  state = Math.imul(n, 0x9e3779b1) ^ 0x5bd1e995;
  for (let k = 0; k < 5; k++) next(2);
  const files = program(), home = path.join(folder, "p" + n), src = path.join(home, "src");
  fs.mkdirSync(path.join(src, "deep"), { recursive: true });
  for (const [name, text] of Object.entries(files)) fs.writeFileSync(path.join(src, name), text.replaceAll('JS";', '.js";'));

  // esbuild finds part0.ts for part0.js.
  const inside = pick("inline", "linked");
  for (const [name, more] of [["bundle", {}], ["minified", { minify: true }], ["kept", { minify: true, keepNames: true }], ["old", { target: "es2015", minifySyntax: true }], ["names", { minifyIdentifiers: true, sourcesContent: false }], ["lines", { minify: true, lineLimit: 80, charset: "utf8" }]])
    esbuild.buildSync({ entryPoints: [path.join(src, "main.ts")], bundle: true, format: "esm", sourcemap: inside, outfile: path.join(home, "out", name + ".mjs"), logLevel: "error", ...more });

  // TypeScript: a file for each file.
  for (const name of Object.keys(files)) {
    const options = { module: ts.ModuleKind.ESNext, target: pick(ts.ScriptTarget.ES2015, ts.ScriptTarget.ESNext), removeComments: next(2) === 0, sourceRoot: name.includes("/") ? "../../src/deep" + maybe(2, "/") : "../src/", ...(inside === "inline" ? { inlineSourceMap: true } : { sourceMap: true }) };
    const text = fs.readFileSync(path.join(src, name), "utf8"), out = path.join(home, "tsc", name.replace(".ts", ".js"));
    const made = ts.transpileModule(text, { compilerOptions: options, fileName: name });
    fs.mkdirSync(path.dirname(out), { recursive: true });
    fs.writeFileSync(out, made.outputText);
    if (made.sourceMapText) fs.writeFileSync(out + ".map", made.sourceMapText);
    fs.writeFileSync(path.join(home, "tsc", "package.json"), '{"type":"module"}');
  }
}
