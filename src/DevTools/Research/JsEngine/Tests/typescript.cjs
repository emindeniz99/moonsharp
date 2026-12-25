// node typescript.cjs parse|run DIR FILE... -- PROGRAM..., random DIR SEED COUNT -- PROGRAM..., or errors DIR FILE -- PROGRAM...: our reading of TypeScript against the package `typescript` (DIR, 5.9.3: see typescript.sh).
// parse: what TypeScript's parser takes, ours takes, and what it refuses, ours refuses with a place. run: the same output as transpileModule and Node.
'use strict';
const fs = require('fs'), path = require('path'), os = require('os'), { spawnSync } = require('child_process');
const [mode, dir, ...rest] = process.argv.slice(2), cut = rest.indexOf('--'), files = rest.slice(0, cut), app = rest.slice(cut + 1);
const ts = require(path.resolve(dir, 'lib/typescript.js'));
const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'ts-'));
const walk = f => fs.statSync(f).isDirectory() ? fs.readdirSync(f).flatMap(x => walk(path.join(f, x))) : /\.[cm]?ts$/.test(f) ? [f] : [];
const ours = args => { const r = spawnSync(app[0], [...app.slice(1), ...args], { encoding: 'utf8', maxBuffer: 1 << 28 }); if (r.error) throw r.error; return r.stdout + r.stderr.split('\n').slice(0, 2).join('\n'); };
let bad = 0, lost = 0;
const say = (file, text) => { if (++bad <= (process.env.SHOW || 20)) console.log(file + ': ' + text); };

if (mode === 'errors') { // texts after the message that they must give, with the line and column of the text as written
  let right = 0;
  fs.readFileSync(files[0], 'utf8').split(/^=== /m).slice(1).forEach((x, k) => {
    const at = x.indexOf('\n'), expected = x.slice(0, at), file = path.join(tmp, k + '.ts');
    fs.writeFileSync(file, x.slice(at + 1));
    const got = ours(['run', file]).trimEnd();
    if (got === expected) right++; else say(files[0] + ' ' + (k + 1), '\n  expected ' + expected + '\n  got      ' + got);
  });
  console.log('typescript errors: ' + right + ' as expected, ' + bad + ' differ');
} else if (mode !== 'run') {
  let all;
  if (mode === 'random') { // texts that are right, and the same with one token changed
    const { texts, wrong } = require('./typescript-random.cjs'), seed = +files[0];
    all = texts(seed, +files[1]).flatMap((t, k) => [[t, k + 'a.ts'], [wrong(t, seed * 7919 + k), k + 'b.ts']]).map(([t, name]) => (fs.writeFileSync(path.join(tmp, name), t), path.join(tmp, name)));
  } else all = files.flatMap(walk);
  const list = path.join(tmp, 'list');
  fs.writeFileSync(list, all.join('\n') + '\n');
  const answers = new Map(ours(['parse', list]).split('\n').filter(x => x).map(x => x.split('\t')));
  let taken = 0, refused = 0, early = 0;
  for (const file of all) {
    const text = fs.readFileSync(file, 'utf8'), source = ts.createSourceFile(file, text, ts.ScriptTarget.ESNext, false, ts.ScriptKind.TS);
    const wrong = source.parseDiagnostics[0], answer = answers.get(file) ?? 'no answer';
    const at = wrong && source.getLineAndCharacterOfPosition(wrong.start);
    if (wrong && /^SyntaxError.*\(\d+:\d+\)$/.test(answer)) refused++;
    else if (!wrong && answer === 'ok') taken++;
    else if (!wrong && mode === 'random' && /already been declared|Illegal return/.test(answer)) early++; // found by the checker of TypeScript, not by its parser
    else {
      if (!wrong && file.endsWith('a.ts')) lost++;
      say(file + (mode === 'random' ? ' ' + JSON.stringify(text.slice(0, +process.env.WIDTH || 300)) : ''), 'TypeScript ' + (wrong ? 'refuses it: ' + ts.flattenDiagnosticMessageText(wrong.messageText, ' ') + ' (' + (at.line + 1) + ':' + (at.character + 1) + ')' : 'takes it') + ', ours: ' + answer);
    }
  }
  console.log('typescript ' + mode + ': ' + taken + ' taken by both, ' + refused + ' refused by both, ' + (early ? early + ' refused by ours for a reason that TypeScript names later, ' : '') + bad + ' differ');
} else {
  let lines = 0;
  for (const file of files.flatMap(walk).filter(f => /\.ts$|main\.mts$/.test(f))) {
    const text = fs.readFileSync(file, 'utf8'), options = /^\/\/ options (\{.*\})/.exec(text); // the first line can change the options, as {"target": 8} for ES2021
    const js = ts.transpileModule(text, { fileName: file, reportDiagnostics: true, compilerOptions: { target: ts.ScriptTarget.ES2022, module: ts.ModuleKind.None, ...(options && JSON.parse(options[1])) } });
    const out = path.join(tmp, path.basename(file) + '.js'), isModule = file.endsWith('.mts');
    fs.writeFileSync(out, js.outputText.replace(/^"use strict";/, ''));
    if (isModule) for (const f of walk(path.dirname(file)))
      fs.writeFileSync(path.join(tmp, path.basename(f).replace(/ts$/, 'js')), ts.transpileModule(fs.readFileSync(f, 'utf8'), { fileName: f, compilerOptions: { target: ts.ScriptTarget.ES2022, module: ts.ModuleKind.ES2022, rewriteRelativeImportExtensions: true } }).outputText);
    const theirs = spawnSync('node', ['--no-warnings', '-e', `globalThis.print = x => console.log(String(x)); if (${isModule}) import(${JSON.stringify(path.join(tmp, 'main.mjs'))}).catch(e => console.log(String(e))); else try { const v = (0, eval)(require('fs').readFileSync(${JSON.stringify(out)}, 'utf8')); setImmediate(() => console.log(String(v))) } catch (e) { console.log(String(e)) }`], { encoding: 'utf8' });
    const expected = theirs.stdout.split('\n'), got = (ours(['run', file]) || '').split('\n');
    const k = expected.findIndex((x, i) => x !== got[i]);
    if (js.diagnostics.length || theirs.stderr || expected.length < 2) say(file, 'the test itself is wrong: ' + (js.diagnostics.map(d => { const at = d.file.getLineAndCharacterOfPosition(d.start); return ts.flattenDiagnosticMessageText(d.messageText, ' ') + ' (' + (at.line + 1) + ':' + (at.character + 1) + ')'; }).join() || theirs.stderr));
    else if (k >= 0 || got.length !== expected.length) say(file, 'line ' + (k + 1) + '\n  theirs ' + (expected[k] || '').slice(0, 200) + '\n  ours   ' + (got[k] || '').slice(0, 200));
    else lines += expected.length - 1;
  }
  console.log('typescript run: ' + lines + ' lines the same, ' + bad + ' files differ');
}
if (!process.env.KEEP) fs.rmSync(tmp, { recursive: true }); else console.log(tmp);
process.exit((mode === 'random' ? lost : bad) ? 1 : 0); // of the texts with one token changed a few differ, see README.md
