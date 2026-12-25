// Makes one JSON file for the editor from the LuaCATS files that moonsharp-luacats writes (docs/browser-editor.md).
// usage: npm run build:ts && node api.mjs <out.json> <file or folder>...
import fs from "node:fs";
import path from "node:path";
import { emptyApi, readLuaCats } from "./wwwroot/js/luacats.js";

export function writeApi(out, ...sources) {
  const files = sources.flatMap(s => (fs.statSync(s).isDirectory() ? fs.readdirSync(s).filter(f => f.endsWith(".lua")).sort().map(f => path.join(s, f)) : [s]));
  if (files.length === 0) throw new Error(`no .lua files in ${sources.join(", ")}`);
  const api = files.reduce((all, f) => readLuaCats(all, fs.readFileSync(f, "utf8")), emptyApi());
  fs.mkdirSync(path.dirname(out), { recursive: true });
  fs.writeFileSync(out, JSON.stringify(api));
  return api;
}

if (process.argv[1] === import.meta.filename) {
  const [out, ...sources] = process.argv.slice(2);
  if (sources.length === 0) { console.error("usage: node api.mjs <out.json> <file or folder>..."); process.exit(2); }
  const api = writeApi(out, ...sources);
  console.log(`${out}: ${Object.keys(api.globals).length} globals, ${Object.keys(api.classes).length} classes, ${fs.statSync(out).size} bytes`);
}
