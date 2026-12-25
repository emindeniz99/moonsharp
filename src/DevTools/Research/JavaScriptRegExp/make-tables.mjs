// make-tables.mjs <folder with node_modules>: writes Engine/UnicodeTables.cs from the packages of Unicode's data that README.md names.
import { writeFileSync, readdirSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import path from 'node:path';
const here = path.dirname(fileURLToPath(import.meta.url)), modules = path.resolve(process.argv[2], 'node_modules');
const unicode = '@unicode/unicode-17.0.0', load = async p => (await import(path.join(modules, unicode, p))).default;
const module = async p => { const m = await import(path.join(modules, p, 'index.mjs')); return m.default || Object.values(m)[0]; };
const aliases = await module('unicode-property-aliases-ecmascript'), values = await module('unicode-property-value-aliases-ecmascript');

const points = async p => { const out = []; for (const r of await load(p + '/ranges.mjs')) out.push([r.begin, r.end - 1]); return merge(out); };
function merge(list) {
  const out = [];
  for (const [a, b] of list.slice().sort((x, y) => x[0] - y[0])) {
    const last = out[out.length - 1];
    if (last && a <= last[1] + 1) last[1] = Math.max(last[1], b); else out.push([a, b]);
  }
  return out;
}
// The places where membership changes, as distances: 7 bits a byte, the high bit when more follow.
function encode(ranges) {
  const bytes = []; let at = 0;
  const put = n => { while (n > 127) { bytes.push(n & 127 | 128); n >>>= 7; } bytes.push(n); };
  put(ranges.length);
  for (const [a, b] of ranges) { put(a - at); put(b - a); at = b + 1; }
  return bytes;
}
const edges = r => r.flatMap(([a, b]) => [a, b + 1]);
function difference(x, y) { // symmetric
  const all = new Map(); for (const e of [...edges(x), ...edges(y)]) all.set(e, (all.get(e) || 0) + 1);
  const e = [...all].filter(([, n]) => n % 2).map(([p]) => p).sort((a, b) => a - b), out = [];
  for (let i = 0; i < e.length; i += 2) out.push([e[i], e[i + 1] - 1]);
  return out;
}

const names = [], data = [];
function add(key, ranges) { names.push(key + '=' + data.length); data.push(...encode(ranges)); }
const shortOf = (map, long) => [...map].filter(([, l]) => l === long).map(([s]) => s);

const gc = values.get('General_Category'), composite = new Set(['Any', 'L', 'LC', 'M', 'N', 'P', 'S', 'Z', 'C']);
const longs = [...new Set(gc.values())], categories = [];
for (const long of longs) {
  const all = [...new Set([...shortOf(gc, long), long])], short = all.find(n => n.length <= 2);
  if (composite.has(short) || long === 'Unassigned') { names.push('g:' + all.join('|') + '='); continue; }
  categories.push(short); add('g:' + all.join('|'), await points('General_Category/' + long));
}
const sc = values.get('Script'), scripts = [...new Set(sc.values())];
for (const long of scripts) {
  const all = [...new Set([...shortOf(sc, long), long])].join('|');
  let script; try { script = await points('Script/' + long); } catch { console.error('no script', long); continue; }
  add('s:' + all, script);
  const more = difference(script, await points('Script_Extensions/' + long).catch(() => script));
  if (more.length) add('x:' + long, more);
}
const wanted = `ASCII ASCII_Hex_Digit Alphabetic Any Assigned Bidi_Control Bidi_Mirrored Case_Ignorable Cased Changes_When_Casefolded Changes_When_Casemapped
Changes_When_Lowercased Changes_When_NFKC_Casefolded Changes_When_Titlecased Changes_When_Uppercased Dash Default_Ignorable_Code_Point Deprecated Diacritic
Emoji Emoji_Component Emoji_Modifier Emoji_Modifier_Base Emoji_Presentation Extended_Pictographic Extender Grapheme_Base Grapheme_Extend Hex_Digit
IDS_Binary_Operator IDS_Trinary_Operator ID_Continue ID_Start Ideographic Join_Control Logical_Order_Exception Lowercase Math Noncharacter_Code_Point
Pattern_Syntax Pattern_White_Space Quotation_Mark Radical Regional_Indicator Sentence_Terminal Soft_Dotted Terminal_Punctuation Unified_Ideograph Uppercase
Variation_Selector White_Space XID_Continue XID_Start`.split(/\s+/);
for (const long of wanted) {
  if (long === 'Assigned' || long === 'Any' || long === 'ASCII') { names.push('b:' + long + '='); continue; }
  add('b:' + [...new Set([...shortOf(aliases, long), long])].join('|'), await points('Binary_Property/' + long));
}

// Case. Without u and v: toUpperCase of one unit when that is one unit and does not lead into ASCII. With them: simple case folding.
function runs(pairs) {
  const out = [];
  for (const [c, to] of pairs) {
    const r = out[out.length - 1];
    if (r && r.delta === to - c && (r.n === 1 ? c - r.at <= 2 : c === r.at + r.n * r.step)) { if (r.n === 1) r.step = c - r.at; r.n++; }
    else out.push({ at: c, n: 1, step: 1, delta: to - c });
  }
  return out.map(r => `${r.at},${r.n},${r.step},${r.delta}`);
}
const upper = [], fold = [];
for (let c = 0; c < 65536; c++) {
  const u = String.fromCharCode(c).toUpperCase();
  if (u.length === 1 && u.charCodeAt(0) !== c && !(c >= 128 && u.charCodeAt(0) < 128)) upper.push([c, u.charCodeAt(0)]);
}
for (const kind of ['C', 'S']) for (const [c, to] of await load(`Case_Folding/${kind}/code-points.mjs`)) fold.push([c, to]);
fold.sort((a, b) => a[0] - b[0]);

// Emoji of several code points. Flags, keycaps and skin tones follow rules; the joined ones have a byte for each code point, and '1' for five skin tones.
const joined = (await load('Sequence_Property/RGI_Emoji_ZWJ_Sequence/index.mjs')).map(s => [...s].map(c => c.codePointAt(0)));
const tone = c => c >= 0x1F3FB && c <= 0x1F3FF, any = 1;
let set = new Map(joined.map(s => [s.join(), s]));
for (let round = 0; round < 2; round++)
  for (const s of [...set.values()]) for (let i = 0; i < s.length; i++) {
    if (!tone(s[i]) || !set.has(s.join())) continue;
    const five = [0, 1, 2, 3, 4].map(t => { const o = s.slice(); o[i] = 0x1F3FB + t; return o; });
    if (five.every(o => set.has(o.join()))) { for (const o of five) set.delete(o.join()); const o = s.slice(); o[i] = any; set.set(o.join(), o); }
  }
const letters = [...new Set([...set.values()].flat())].sort((a, b) => a - b), text = [];
for (const s of set.values()) { for (const c of s) text.push(letters.indexOf(c) + 1); text.push(0); }
const flags = (await load('Sequence_Property/RGI_Emoji_Flag_Sequence/index.mjs')).map(s => [...s].map(c => String.fromCharCode(c.codePointAt(0) - 0x1F1E6 + 65)).join('')).join('');
const tags = (await load('Sequence_Property/RGI_Emoji_Tag_Sequence/index.mjs')).map(s => [...s].slice(1, -1).map(c => String.fromCharCode(c.codePointAt(0) - 0xE0000)).join(''));
const basic = (await load('Sequence_Property/Basic_Emoji/index.mjs')).filter(s => [...s].length === 2).map(s => [s.codePointAt(0), s.codePointAt(0)]);
add('q:Basic_Emoji', merge(basic));

const wrap = list => { let out = '', line = '\t\t\t'; for (const x of list) { if (line.length > 150) { out += line + '\n'; line = '\t\t\t'; } line += x + ','; } return out + line; };
const file = (name, body) => writeFileSync(path.join(here, 'Engine', name), `// Written by make-tables.mjs from the data of Unicode 17.0.0 (Unicode License v3). Do not edit.\nnamespace JavaScriptRegExp\n{\n${body}}\n`);
file('CaseTables.cs', `\tstatic class CaseTables\n\t{\n\t\t// In fours: the first character, how many, the step between them, what to add.\n\t\tinternal static readonly int[] Upper =\n\t\t{\n${wrap(runs(upper))}\n\t\t};\n\n\t\tinternal static readonly int[] Fold =\n\t\t{\n${wrap(runs(fold))}\n\t\t};\n\t}\n`);
file('UnicodeTables.cs', `\tstatic class UnicodeTables\n\t{\n\t\tinternal const string Names =\n${names.join(';').match(/.{1,150}/g).map(l => '\t\t\t"' + l + '"').join(' +\n')};\n\n\t\tinternal static readonly byte[] Ranges =\n\t\t{\n${wrap(data)}\n\t\t};\n\n\t\tinternal const string Flags = "${flags}";\n\t\tinternal const string Tags = "${tags.join(' ')}";\n\n\t\tinternal static readonly int[] JoinedLetters = { ${letters.join(', ')} };\n\n\t\tinternal static readonly byte[] Joined =\n\t\t{\n${wrap(text)}\n\t\t};\n\t}\n`);
// toUpperCase and toLowerCase of the engine around it: one code point each, and the ones that become several.
const map = async kind => [...(await load(`Simple_Case_Mapping/${kind}/code-points.mjs`))].sort((a, b) => a[0] - b[0]);
const quote = s => [...s].map(c => c.length === 1 ? '\\u' + c.charCodeAt(0).toString(16).padStart(4, '0') : c).join('');
const several = [...(await load('Special_Casing/Uppercase/code-points.mjs'))].filter(([, to]) => to.length > 1).sort((a, b) => a[0] - b[0]);
writeFileSync(path.join(here, '../JsEngine/Engine/Library/CaseMappings.cs'), `// Written by ../JavaScriptRegExp/make-tables.mjs from the data of Unicode 17.0.0 (Unicode License v3). Do not edit.
namespace JsEngine
{
	static class CaseMappings
	{
		// In fours, as CaseTables: the first character, how many, the step between them, what to add.
		internal static readonly int[] Upper =
		{
${wrap(runs(await map('Uppercase')))}
		};

		internal static readonly int[] Lower =
		{
${wrap(runs(await map('Lowercase')))}
		};

		// A character and the two or three that are its upper case, padded with a space.
		internal const string Several =
${several.map(([c, to]) => quote(String.fromCodePoint(c)) + quote(String.fromCodePoint(...to).padEnd(3))).join('').match(/.{1,144}/g).map(l => '\t\t\t"' + l + '"').join(' +\n')};
	}
}
`);
console.log(`names ${names.join(';').length}, ranges ${data.length}, joined ${text.length} of ${joined.length} in ${set.size}, letters ${letters.length}, upper ${runs(upper).length} runs of ${upper.length}, fold ${runs(fold).length} runs of ${fold.length}`);
