// node tables.mjs > FILE, then "tables FILE" of Program.cs.
// All code points: what each property holds and which characters are equal with the flag i, as Chromium says it.
import { readFileSync } from 'node:fs';
import { createRequire } from 'node:module';
const { chromium } = createRequire(import.meta.url)('playwright');
const names = [...readFileSync(new URL('Engine/UnicodeTables.cs', import.meta.url), 'utf8').split('internal const string Names =')[1].split(';\n')[0].matchAll(/"(.*)"/g)].map(m => m[1]).join('');
const browser = await chromium.launch(), page = await browser.newPage();
console.log(await page.evaluate(names => {
  let all = '', cased = '';
  for (let c = 0; c < 0x110000; c++) if (c < 0xD800 || c > 0xDFFF) all += String.fromCodePoint(c);
  for (const c of all) if (c.toLowerCase() !== c || c.toUpperCase() !== c || /\p{CWCF}|\p{CWKCF}/u.test(c) && c.codePointAt(0) < 0x20000) cased += c;
  const out = [];
  const say = (name, regex, text) => {
    let hash = 0, count = 0;
    for (const m of text.matchAll(regex)) { hash = (Math.imul(hash, 31) + m.index) | 0; hash = (Math.imul(hash, 31) + m[0].length) | 0; count++; }
    out.push(`${name} ${count} ${hash}`);
  };
  for (const entry of names.split(';')) {
    const [kind, list] = entry.split('=')[0].split(':');
    if (kind === 'q') continue;
    for (const name of list.split('|')) {
      const p = { g: 'gc=', s: 'sc=', x: 'scx=', b: '' }[kind] + name;
      let regex; try { regex = new RegExp(`\\p{${p}}+`, 'gu'); } catch { out.push(p + ' refused'); continue; }
      say(p, regex, all);
    }
  }
  out.push('cased ' + cased.length);
  for (const c of cased) for (const flags of ['gi', 'giu']) {
    const code = c.codePointAt(0);
    if (flags === 'gi' && code > 0xFFFF) continue;
    say('#' + code.toString(16) + flags, new RegExp(c, flags), cased);
  }
  return out.join('\n');
}, names));
await browser.close();
