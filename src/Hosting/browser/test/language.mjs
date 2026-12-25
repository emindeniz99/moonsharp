// Completion, hover and call help without a browser: ts/luacats.ts and ts/language.ts on the LuaCATS files of the sample host.
// usage: npm run build && node test/language.mjs
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url)), files = path.join(here, "../../../Tools/MoonSharp.LuaCats.Tests/expected");
const { emptyApi, readLuaCats, readType, functionType } = await import("../wwwroot/js/luacats.js");
const { complete, explain, callHelp } = await import("../wwwroot/js/language.js");
const read = f => fs.readFileSync(f, "utf8");
const api = emptyApi();
readLuaCats(api, read(path.join(here, "../api/library.lua")));
for (const f of fs.readdirSync(files).filter(f => f.endsWith(".lua"))) readLuaCats(api, read(path.join(files, f)));

let failed = 0, count = 0;
function check(name, seen, wanted) {
  count++;
  if (JSON.stringify(seen) === JSON.stringify(wanted)) return;
  failed++;
  console.log(`FAIL  ${name}\n  wanted ${JSON.stringify(wanted)}\n  got    ${JSON.stringify(seen)}`);
}

// "|" is the cursor.
const at = text => { const i = text.indexOf("|"); return [api, text.slice(0, i) + text.slice(i + 1), i]; };
const names = text => complete(...at(text)).map(s => s.name);
const has = (text, ...wanted) => check(text, wanted.filter(w => !names(text).includes(w)), []);
const hasNot = (text, ...unwanted) => check(text, unwanted.filter(w => names(text).includes(w)), []);
const hover = (text, wanted) => check(text, explain(...at(text))?.code ?? null, wanted);
const call = (text, wanted, active) => { const h = callHelp(...at(text)); check(text, h && [h.label, h.active], wanted && [wanted, active]); };

check("a type with a space", readType("fun(player: P, title: string?): string? the rest"), ["fun(player: P, title: string?): string?", "the rest"]);
check("a union", readType('"a b" | number x'), ['"a b" | number', "x"]);
check("a function type", functionType("fun(a?: number, f: fun(b: string)): boolean, string"),
  { params: [{ name: "a", type: "number", optional: true }, { name: "f", type: "fun(b: string)" }], returns: ["boolean", "string"] });

const later = readLuaCats(readLuaCats(emptyApi(), "function lib.a() end\n"), "---@class liblib\nlib = {}\n\nfunction lib.b() end\n");
check("a function declared before its table", complete(later, "lib.", 4).map(s => s.name).sort(), ["a", "b"]);

// Names of the host and of the library, fields, methods, base classes.
has("|", "hero", "game", "string", "print", "local", "while");
has("her|", "hero");
has("hero.|", "Health", "Inventory", "Heal", "IsAlive");
has("hero:|", "Heal", "IsAlive");
hasNot("hero:|", "Health", "Name");
has("game.|", "find", "gravity", "log");
has("local x = game.find('orc', true).|", "Health");
has("hero.Inventory:|", ...Object.entries(api.classes["Sample.Inventory"].members).filter(([, m]) => m.signatures).map(([n]) => n));
has("hero.Damaged.|", "add", "remove");
has("Player.Create('x'):|", "Heal");
has("string.|", "format", "rep", "startsWith");
has("local s = 'x' s:|", "upper", "rep");
has("('x'):|", "upper");
has("hero.Name:|", "upper");
has("hero\n  .Position.|", "X", "Magnitude");
has("print(hero.|)", "Health");
has("if hero.Hea| then end", "Health");

// Variables of the script.
has("local h = hero\nh.|", "Health");
has("local a, b = hero, game\nb.|", "find");
has("local ok, item = hero:TryGetItem('x')\nitem.|", ...Object.keys(api.classes["Sample.Item"].members));
has("---@param p Sample.Player\nlocal function f(p)\n  p.|\nend", "Health");
has("local M = {}\n---@param p Sample.Player\n---@param n integer\nfunction M.f(p, n)\n  p:|\nend\nreturn M", "Heal");
has("---@type Sample.Player\nlocal p = something()\np.|", "Health");
has("---@type Sample.Player[]\nlocal all = {}\nfor i, p in ipairs(all) do p.| end", "Health");
has("---@type Sample.Player[]\nlocal all = {}\nall[1].|", "Health");
has("---@type table<string, Sample.Player>\nlocal all = {}\nfor name, p in pairs(all) do p.| end", "Health");
has("local M = {}\nfunction M.first() end\nM.second = 1\nfunction M:third() end\nM.|", "first", "second", "third");
has("local M = {}\nM.f = function(a) end\nM.|", "f");
has("local t = { size = 1, name = 'x', inner = { deep = 1 } }\nt.|", "size", "name");
hasNot("local t = { size = 1, inner = { deep = 1 } }\nt.|", "deep");
has("local player = 1\nlocal function helper() end\n|", "player", "helper");

// Only what is visible, and the nearest of two.
hasNot("do local gone = 1 end\n|", "gone");
hasNot("local function f(gone) end\n|", "gone");
hasNot("if a then local gone = 1 else | end", "gone");
hasNot("local later = |", "later");
has("local x = hero\ndo local x = game end\nx.|", "Health");
has("local x = hero\ndo local x = game x.| end", "find");
has("for i = 1, 3 do | end", "i");
hasNot("for i = 1, 3 do end |", "i");
has("while true do local a = 1 | end", "a");
has("repeat local a = 1 until |", "print");

// Where nothing is to be said.
check("a comment", names("-- hero.|"), []);
check("a long comment", names("--[[ hero.| ]]"), []);
check("a string", names("print('hero.|')"), []);
check("an open string", names("print('hero.|"), []);
check("a new variable", names("local her|"), []);
check("a number", names("local x = 1.|"), []);
check("what is not known", names("unknown.|"), []);
check("a field that is not known", names("hero.Nothing.|"), []);
check("a name of JavaScript", names("constructor.|"), []);
check("another one", names("local toString = 1 hasOwnProperty.|"), []);
check("arithmetic", names("local n = hero.Health + 1 n.|"), []);
has("local s = hero.Name .. 'x' s:|", "upper");

hover("he|ro", "hero: Sample.Player");
hover("hero.Hea|lth = 1", "Health: number");
hover("hero:He|al(1)", "Heal(amount: number, overheal?: boolean): boolean");
hover("hero.I|d", "Id: integer  -- read-only");
hover("game.fi|nd('x', true)", "find(name: string, create: boolean): Sample.Player?");
hover("hero:Gre|et('x')", "Greet(name: string): string\nGreet(other: Sample.Player): string");
hover("local h = hero\nprint(|h)", "h: Sample.Player");
hover("local h = hero.Health * 2 return |h", "h: number");
hover("unkn|own", null);
hover("loc|al x", null);
hover("-- he|ro", null);

call("hero:Heal(|", "Heal(amount: number, overheal?: boolean): boolean", 0);
call("hero:Heal(1, |)", "Heal(amount: number, overheal?: boolean): boolean", 1);
call("hero.Heal(hero, |)", "Heal(self: any, amount: number, overheal?: boolean): boolean", 1);
call("('x'):rep(|", "rep(n: integer, sep?: string): string", 0);
call("print(math.max(1, |", "max(x: number, ...: number): number", 1);
call("print(math.max(1, 2), |", "print(...: any)", 1);
call("string.format('%d, %d', 1, |)", "format(format: string, ...: any): string", 2);
call("game.log({ 1, 2, | })", "log(s: string)", 0);
call("local function add(a, b) end\nadd(1, |", "add(a: any, b: any)", 1);
call("local function f(|", null);
call("print('x') |", null);
call("unknown(|", null);

// Every prefix of every script of the corpus, as somebody types it: no exception, and no long wait.
const scripts = path.join(here, "../../fixtures/scripts");
let slowest = 0, places = 0;
for (const f of fs.readdirSync(scripts).filter(f => f.endsWith(".lua"))) {
  const text = read(path.join(scripts, f));
  for (let i = 0; i <= text.length; i += 3) {
    const start = performance.now();
    complete(api, text.slice(0, i), i); complete(api, text, i); explain(api, text, i); callHelp(api, text, i);
    slowest = Math.max(slowest, performance.now() - start);
    places++;
  }
}
const long = "local h = hero\nfunction f(a) if a then return h.Health end end\n".repeat(2000);
const start = performance.now();
check("a text of 4,000 lines", complete(api, long + "h.", long.length + 2).some(s => s.name === "Health"), true);
console.log(`${count} checks, ${places} places in scripts (the slowest ${slowest.toFixed(0)} ms), a text of 4,000 lines in ${(performance.now() - start).toFixed(0)} ms, ${failed} wrong`);
process.exit(failed === 0 ? 0 : 1);
