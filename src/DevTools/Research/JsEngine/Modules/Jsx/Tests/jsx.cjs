// jsx.cjs TYPESCRIPT FROM COUNT -- PROGRAM...: our JSX against transpileModule of the package `typescript` (TYPESCRIPT, its folder) and Node; jsx.sh calls it.
// cases.txt has the cases written by hand, errors.txt wrong texts after the message that they must give, and COUNT seeds from FROM on make random files, each also with one
// character changed: what TypeScript's parser takes, ours takes, and what it refuses, ours refuses.
'use strict';
const fs = require('fs'), path = require('path'), os = require('os'), vm = require('vm'), { spawnSync } = require('child_process');
if (!vm.SourceTextModule) process.exit(spawnSync(process.execPath, ['--experimental-vm-modules', '--no-warnings', ...process.argv.slice(1)], { stdio: 'inherit' }).status);
const cut = process.argv.indexOf('--'), [dir, first, count] = process.argv.slice(2, cut), app = process.argv.slice(cut + 1), ts = require(path.resolve(dir, 'lib/typescript.js'));
const escape = s => s.replace(/[\\\n\r\t\u0085\u2028\u2029\ud800-\udfff]/g, c => c === '\\' ? '\\\\' : c === '\n' ? '\\n' : c === '\r' ? '\\r' : c === '\t' ? '\\t' : '\\u' + c.charCodeAt(0).toString(16).padStart(4, '0'));
const unescape = s => s.replace(/\\(.)/g, (_, c) => c === 'n' ? '\n' : c === 'r' ? '\r' : c);

// What the elements call. A file shows a value with show(x). Each source is a module of its own that says when it runs, so the order of the imports is seen.
const runtime = from => `const from = '${from}', call = f => (...a) => ({ f: f + ' of ' + from, a }); show(from); export const Fragment = 'Fragment', jsx = call('jsx'), jsxs = call('jsxs'), createElement = call('createElement');`;
// The keys of random values are sorted: V8 puts a getter, and a name that comes twice, at the end of { ...a, get g() {}, b: 1 }, which the standard does not.
const prelude = isSorted => `var show = (function (out) {
  const text = v => typeof v === 'function' ? 'f ' + v.name : v === undefined ? 'undefined' : Array.isArray(v) ? '[' + Array.from(v, text).join() + ']' : v && typeof v === 'object'
    ? '{' + Reflect.ownKeys(v)${isSorted ? '.sort()' : ''}.map(k => { const d = Object.getOwnPropertyDescriptor(v, k); return JSON.stringify(String(k)) + ':' + (d.get ? 'get' : text(d.value)); }).join() + '}' + (Object.getPrototypeOf(v) === Object.prototype ? '' : 'proto') : JSON.stringify(v);
  return v => out(text(v));
})(__out);`;
const sources = ['react', 'other', './mine'].flatMap(s => [s, s + '/jsx-runtime']);

const isScript = name => name.startsWith('script.'); // as with Engine.Run, and else a module

// form: "react", "other", or "=h =F" for the classic one with these names, as JS_JSX of the host.
function theirs({ name, text, form, isSorted }) {
  const classic = form[0] === '=' && form.split(' ').map(x => x.slice(1));
  const options = { target: ts.ScriptTarget.ES2022, module: ts.ModuleKind.ES2022, moduleDetection: isScript(name) ? ts.ModuleDetectionKind.Legacy : ts.ModuleDetectionKind.Force, ...classic ? { jsx: ts.JsxEmit.React, jsxFactory: classic[0], jsxFragmentFactory: classic[1] } : { jsx: ts.JsxEmit.ReactJSX, jsxImportSource: form } };
  const source = ts.createSourceFile(name, text, ts.ScriptTarget.ESNext, false), wrong = source.parseDiagnostics[0], out = [];
  let js, early, end = 'ran';
  if (wrong) return { wrong: ts.flattenDiagnosticMessageText(wrong.messageText, ' '), at: source.getLineAndCharacterOfPosition(wrong.start) };
  try { js = ts.transpileModule(text, { fileName: name, compilerOptions: options }).outputText; } catch (e) { return { early: 'the package fails: ' + e.message }; }
  const context = vm.createContext({ __out: s => { out.push(s); } });
  if (isScript(name)) return { js, out, run: async () => { vm.runInContext(prelude(isSorted), context); try { vm.runInContext(js, context); } catch (e) { end = e.name; } return end; } };
  try { new vm.SourceTextModule(js, { context }); } catch (e) { return { early: e.message, js }; }
  return { js, out, run: async () => {
    vm.runInContext(prelude(isSorted), context);
    try {
      const main = new vm.SourceTextModule(js, { context });
      const all = new Map(sources.map(s => [s, new vm.SourceTextModule(runtime(s), { context })]));
      for (const one of all.values()) await one.link(() => { });
      await main.link(s => { if (all.has(s)) return all.get(s); throw new Error('no module ' + s); });
      await main.evaluate();
    } catch (e) { end = e.name; }
    return end;
  } };
}

function ours(all) {
  const file = path.join(fs.mkdtempSync(path.join(os.tmpdir(), 'jsx-')), 'cases');
  fs.writeFileSync(file, ['prelude\t' + escape(prelude(all[0].isSorted)), ...all.flatMap(c => ['case\t' + c.id, 'jsx\t' + c.form, `parse\t${c.name}\t${+!isScript(c.name)}\t${escape(c.text)}`, ...sources.flatMap((s, k) => [`link\t${c.name}\t${s}\trt${k}.js`, `module\trt${k}.js\t${escape(runtime(s))}`]),
    `module\t${c.name}\t${escape(c.text)}`, `run\t${c.name}\t${isScript(c.name) ? '0\t' + escape(c.text) : '1\t'}`, 'go'])].join('\n') + '\n');
  const r = spawnSync(app[0], [...app.slice(1), 'cases', file, '0'], { encoding: 'utf8', maxBuffer: 1 << 29 }), answers = [];
  for (const line of r.stdout.split('\n')) {
    const at = line.indexOf('\t'), kind = line.slice(0, at), text = unescape(line.slice(at + 1));
    if (kind === 'case') answers.push({ out: [], end: 'no answer ' + r.stderr.slice(0, 500) });
    else if (kind === 'parse') answers.at(-1).parse = text.slice(text.indexOf('\t') + 1);
    else if (kind === 'out') answers.at(-1).out.push(text);
    else if (kind === 'end') [answers.at(-1).end, answers.at(-1).message] = text.split('\t');
  }
  return answers;
}

// ---- random files ----

function random(seed) {
  let state = seed * 2654435761 | 0;
  const next = n => { state = Math.imul(state ^ state >>> 15, 1 | state) + 0x6D2B79F5 | 0; let t = state; t = Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0) % n; };
  const pick = l => l[next(l.length)], some = (n, f) => Array.from({ length: next(n) }, f).join('');
  const isTS = next(4) > 0, form = pick(['react', 'react', 'other', '=h =F', '=React.createElement =React.Fragment']);
  const space = () => pick(['', '', ' ', ' ', '\n', '\n  ', ' /* c */ ', ' // c <b> {\n', '\t', '\r\n', '\u00a0']);
  const some1 = () => pick([' ', ' ', '\n', ' /* > */ ', '\r\n  ', '\t', ' // x\n']);
  const words = () => some(6, () => pick(['a', 'word', ' ', '  ', '\n', '\n    ', '\t', '\r\n', '\u00a0', '\u0085', '\u200b', '\u2028', '\u3000', '\ufeff', '&amp;', '&lt;', '&nbsp;', '&#65;', '&#x1F600;', '&#X41;', '&#0;', '&eacute;', '&Eacute;', '&hearts;', '&none;', '&amp', '&', '&&amp;', '&toString;', '&__proto__;', '"', "'", '\\', '\\n', '//', '/*', '*/', '`', '$', '=', 'é', '😀', ';', '#', '/', '&#xd800;', '&yuml;', '&diams;', '&quot;', '&amp;lt;']));
  const attributeText = () => words().replace(/["']/g, '');
  const tag = () => pick(['a', 'div', 'a-b', 'A-b', 'x:y', 'X:y-z', 'svg', 'Foo', 'Foo', 'N.M', 'n.m', 'N.M.O', '_x', '$y', 'class', 'delete', 'a--', 'é', 'this.t', 'Foo\u00e9']);
  const names = ['a', 'b', 'className', 'data-x', 'x:y', 'key', 'ref', 'class', 'children', 'aria-hidden', '_b', '$c', 'x-', 'default', 'key-a', 'constructor', 'in', 'ns:key'];
  function expression(d) {
    switch (next(d > 0 ? 17 : 6)) {
      case 0: return '1'; case 1: return `'s'`; case 2: return 'p'; case 3: return 'x + 1'; case 4: return '/<a>/g.source'; case 5: return '`t${x}`';
      case 6: return `(${expression(d - 1)})`; case 7: return `x < 3 ? ${element(d - 1)} : ${element(d - 1)}`; case 8: return `[1, 2].map(v => ${element(d - 1)})`; case 9: return `x && ${element(d - 1)}`;
      case 10: return `{ a: ${element(d - 1)}, ...p }`; case 11: return `[${element(d - 1)}, ${element(d - 1)}]`; case 12: return isTS ? `(<T,>(v: T) => ${element(d - 1)})(1)` : element(d - 1);
      case 13: return isTS ? `(${element(d - 1)} as any)` : element(d - 1); case 14: return `(() => { return ${element(d - 1)}; })()`; case 15: return `x ? (${element(d - 1)}) : null`; default: return element(d - 1);
    }
  }
  function attribute(d) {
    if (next(6) === 0) return `{${space()}...${pick(['p', 'p', '{ q: 1 }', '{ ...p, key: 2 }', '{}', '(p)', '{ get g() { return 1; } }', '{ "__proto__": { z: 1 } }', '{ __proto__() {} }', '{ [\'__proto__\']: 1 }', 'null', '{ a, b: 2 }'.replace('a,', 'p,')])}${space()}}`;
    const name = pick(names);
    switch (next(7)) {
      case 0: return name; case 1: return `${name}="${attributeText()}"`; case 2: return `${name}='${attributeText()}'`; case 3: return `${name}${space()}=${pick([' ', '\n'])}"plain &amp; \\x41"`;
      case 4: return d > 0 ? `${name}=${element(d - 1)}` : name; default: return `${name}=${pick(['', ' '])}{${space()}${expression(d)}${space()}}`;
    }
  }
  function child(d) {
    switch (next(d > 0 ? 9 : 5)) {
      case 0: case 1: case 2: return words(); case 3: return `{${space()}}`; case 4: return `{${space()}${expression(0)}${space()}}`; case 5: return `{...[1, ${element(d - 1)}]}`; case 6: return `{${expression(d - 1)}}`; default: return element(d - 1);
    }
  }
  function element(d) {
    if (next(6) === 0) return `<${space()}>${some(4, () => child(d))}</${space()}>`;
    const t = tag(), types = isTS && next(8) === 0 ? pick(['<string>', '<{ a: 1 }>', '<A<B>>']) : '', attributes = some(4, () => some1() + attribute(d));
    return `<${space()}${t}${types}${attributes}${space()}` + (next(3) === 0 ? '/>' : `>${some(4, () => child(d))}</${space()}${t.replace('.', next(5) ? '.' : ' . ')}${space()}>`);
  }
  const pragma = next(5) ? '' : pick(['/** @jsx h */', '/* @jsx h\n * @jsxFrag F */', '/** @jsxRuntime classic */', '/** @jsxImportSource ./mine */', '// @jsx h', '/** @jsxRuntime automatic */', '/* text */ /**\n * @jsxImportSource other\n */', '/** @jsx h @jsxFrag F */',
    '#!/x\n/** @jsx h */', '/** @JSX N.M */', '/** @jsx h */ /** @jsx N.M */', '/** @jsxImportSource other */ /** @jsxImportSource ./mine */', '/** @jsx\n h */', '/** mail@jsx h */', '/** @jsx */', '/** @jsxImportSource */', '"x"; /** @jsx h */', '/** @jsx 1+ */', '/** @jsxFrag N.M */']) + '\n';
  const head = `${pragma}const React = { createElement: (...a) => ['React', ...a], Fragment: 'React.F' }, h = (...a) => ['h', ...a], F = 'F', Foo = () => {}, Foo\u00e9 = 1, é = 2, _x = 3, $y = 4, p = { a: 5, key: 6 }, x = 1, N = { M: Object.assign(() => 1, { O: 2 }) }, n = { m: 7 };\n`;
  const body = Array.from({ length: 1 + next(4) }, () => { const e = element(1 + next(3)); return pick([`show(${e});`, `show(x ? ${e} : 0);`, `show(\n${e}\n);`, `{ const y = ${e}; show(y); }`, `show((function () { return ${e}; }).call({ t: 8 }));`]); }).join('\n');
  const text = head.replace(/, é = 2/, '') + body;
  const changed = () => { const at = head.length - 3 + next(body.length); return text.slice(0, at) + pick(['', '', '<', '>', '{', '}', '/', '=', '"', ' ', '\n', '.', ':', '-', 'a', ',', '&', '</a>', '/>', '<b/>', '\\']) + text.slice(at + next(2)); };
  return [text, changed(), changed()].map((t, k) => ({ id: `random ${seed}${'abc'[k]}`, name: isTS ? 'main.tsx' : 'main.jsx', form, text: t, isSorted: true }));
}

// What TypeScript's parser takes and its checker refuses: a comma at the end of a const, a => on a new line. And <a-b.c/>, which it takes and writes as a - b.c.
const onlyLater = /,\s*;|\)\s*\n\s*=>|<[^<>]*-\w*\s*\./;

(async () => {
  const read = name => fs.readFileSync(path.join(__dirname, name), 'utf8').split(/^=== /m).slice(1).map(x => [x.slice(0, x.indexOf('\n')), x.slice(x.indexOf('\n') + 1)]);
  let differ = 0;
  const show = (c, text) => { if (++differ <= (process.env.SHOW || 10)) console.log(`${c.id} (${c.name}, ${c.form}): ${text}${process.env.TEXT ? '\n' + JSON.stringify(c.text) : ''}`); };
  // === main.jsx | =h =F | a title: the name, the form
  const hand = read('cases.txt').map(([head, text], k) => { const [name, form, ...title] = head.split(' | '); return { id: `case ${k + 1}, ${title}`, name, form, text }; });
  for (const [kind, all] of [['by hand', hand], ['random', Array.from({ length: +count }, (_, k) => random(+first + k)).flat()]]) {
    let same = 0, lines = 0, refused = 0, early = 0; const before = differ, answers = ours(all);
    for (let k = 0; k < all.length; k++) {
      const c = all[k], want = theirs(c), got = answers[k];
      if (!got || /^(no answer|crash)/.test(got.end) || /^crash/.test(got.parse)) show(c, got ? got.end + ' ' + got.message + got.parse : 'no answer');
      else if (want.wrong) { if (got.parse === 'ok') show(c, `TypeScript refuses it: ${want.wrong} (${want.at.line + 1}:${want.at.character + 1})`); else refused++; }
      else if (want.early) { early++; if (kind === 'by hand') show(c, 'the case itself is wrong: ' + want.early); }
      else if (got.parse !== 'ok' && (onlyLater.test(c.text) || /Invalid left-hand side/.test(got.parse))) early++;
      else if (got.parse !== 'ok') show(c, 'TypeScript takes it, ours: ' + got.parse);
      else {
        const end = await want.run(), at = want.out.findIndex((x, i) => x !== got.out[i]);
        if (end !== got.end) show(c, `ends with ${got.end} ${got.message}, and not ${end}`);
        else if (at >= 0 || got.out.length !== want.out.length) show(c, `line ${at + 1}\n  theirs ${want.out[at]}\n  ours   ${got.out[at]}`);
        else { same++; lines += want.out.length; }
      }
    }
    console.log(`jsx ${kind}: ${same} files with ${lines} values the same, ${refused} refused by both, ${early ? early + ' that only V8 or the checker refuses, ' : ''}${differ - before} differ`);
  }
  // === MESSAGE | main.tsx
  const errors = read('errors.txt').map(([head, text], k) => { const [message, name, form] = head.split(' | '); return { id: 'error ' + (k + 1), message, name: name ?? 'main.tsx', form: form ?? 'react', text }; });
  let right = 0;
  ours(errors).forEach((got, k) => {
    const c = errors[k], isRefused = c.message.startsWith('SyntaxError'), message = got.message ?? got.end;
    if (message !== c.message) show(c, '\n  expected ' + c.message + '\n  got      ' + message);
    else if (isRefused && !theirs(c).wrong && !/ is only | needs | can stand only | too deep /.test(message)) show(c, 'TypeScript takes it');
    else right++;
  });
  console.log(`jsx errors: ${right} of ${errors.length} as expected`);
  process.exit(differ ? 1 : 0);
})();
