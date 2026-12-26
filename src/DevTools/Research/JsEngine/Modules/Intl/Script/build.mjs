// node build.mjs [FILE.txt]... > intl.js: Intl in JavaScript as one text, with English and the files that are named here: tr.txt and the others of ../Languages, and the zones.txt of ../../Zones. README.md says how a game
// gives it to an engine. It takes the types away and the lines that are comments, and leaves the names, which stand in the stack of an error. `npx esbuild --minify` makes it smaller by 40%.
import { readFileSync } from "node:fs";
import { stripTypeScriptTypes } from "node:module";
import { fileURLToPath } from "node:url";

const here = path => readFileSync(fileURLToPath(new URL(path, import.meta.url)), "utf8");
// Those that others stand on come first. What they give is put beside what they got; the others give classes and functions of Intl.
const shared = ["languages", "shared", "tags", "numbers", "zones", "temporal"], parts = ["number-format", "plural-rules", "locale", "date-time-format", "relative-time-format", "list-format", "display-names", "duration-format", "collator", "segmenter", "texts"];
const script = name => stripTypeScriptTypes(here(`./${name}.ts`)).split("\n").map(line => line.trim()).filter(line => line && !line.startsWith("//")).join("\n");
const constant = path => /@"([^]*?)";\n/.exec(here(path))[1].replace(/""/g, '"');
const texts = process.argv.slice(2).map(path => readFileSync(path, "utf8")), isZones = text => text.startsWith("JsEngine zones ");

process.stdout.write(`// Intl of JsEngine. Data: CLDR, copyright © 2004-2025 Unicode, Inc., Unicode License v3, https://www.unicode.org/license.txt
(() => {
const { locale, timeZone } = globalThis.intlPlayer ?? {};
const own = { player: "en-US", timeZone, zoneText: ${JSON.stringify(texts.find(isZones)) ?? "undefined"}, files: ${JSON.stringify([constant("../SharedData.cs"), constant("../EnglishData.cs"), ...texts.filter(text => !isZones(text))])} };
const Intl = Object.defineProperty({}, Symbol.toStringTag, { value: "Intl", configurable: true });
${shared.map(name => `Object.assign(own, (${script(name)})(own));`).join("\n")}
own.player = own.playerOf(locale);
${parts.map(name => `own.replace(Intl, (${script(name)})(own));`).join("\n")}
own.replace(globalThis, { Intl });
})();
`);
