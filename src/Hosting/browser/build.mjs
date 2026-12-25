// npm run build: the TypeScript of the package (tsc), and Monaco for the playground as one file (esbuild). dotnet publish takes both
// from wwwroot. The package itself, wwwroot/js/moonsharp.js and what it needs, has no part of Monaco.
import { execFileSync } from "node:child_process";
import fs from "node:fs";
import { build } from "esbuild";

const tsc = project => execFileSync(process.execPath, ["node_modules/typescript/bin/tsc", "-p", project], { stdio: "inherit" });
tsc("tsconfig.json");
tsc("monaco/tsconfig.json");

// What the editor knows: Lua's library, and the made-up game of moonsharp-luacats' own tests for the sample that has one.
const { writeApi } = await import("./api.mjs");
const made = "../../Tools/MoonSharp.LuaCats.Tests/expected";
writeApi("wwwroot/api/library.json", "api/library.lua", `${made}/_stdlib.lua`);
writeApi("wwwroot/api/game.json", "api/library.lua", made);

// The example with tests: the same files as the .NET and Java hosts run.
fs.rmSync("wwwroot/example", { recursive: true, force: true });
fs.mkdirSync("wwwroot/example/scripts", { recursive: true });
fs.copyFileSync("../fixtures/healing.suite.json", "wwwroot/example/healing.suite.json");
for (const script of Object.values(JSON.parse(fs.readFileSync("../fixtures/healing.suite.json", "utf8")).modules)) fs.copyFileSync(`../fixtures/${script}`, `wwwroot/example/${script}`);

fs.rmSync("wwwroot/monaco", { recursive: true, force: true });
await build({
  entryPoints: { monaco: "monaco/monaco.ts", "editor.worker": "node_modules/monaco-editor/esm/vs/editor/editor.worker.js" },
  outdir: "wwwroot/monaco", bundle: true, minify: true, format: "esm", target: "es2022", loader: { ".ttf": "file" }, assetNames: "[name]",
  legalComments: "none", logLevel: "warning",
});
// Monaco is under the MIT licence, and the notices name what it contains.
for (const name of ["LICENSE", "ThirdPartyNotices.txt"]) fs.copyFileSync(`node_modules/monaco-editor/${name}`, `wwwroot/monaco/${name}`);
