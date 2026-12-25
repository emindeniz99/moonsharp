// node typescript.cjs parse|run DIR FILE... -- PROGRAM...: our reading of TypeScript against the package `typescript` (DIR, 5.9.3: see typescript.sh).
// parse: what TypeScript's parser takes, ours takes, and what it refuses, ours refuses with a place. run: the same output as transpileModule and Node.
'use strict';
const fs = require('fs'), path = require('path'), os = require('os'), { spawnSync } = require('child_process');
const [mode, dir, ...rest] = process.argv.slice(2), cut = rest.indexOf('--'), files = rest.slice(0, cut), app = rest.slice(cut + 1);
const ts = require(path.resolve(dir, 'lib/typescript.js'));
const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'ts-'));
const walk = f => fs.statSync(f).isDirectory() ? fs.readdirSync(f).flatMap(x => walk(path.join(f, x))) : /\.[cm]?ts$/.test(f) ? [f] : [];
const ours = args => { const r = spawnSync(app[0], [...app.slice(1), ...args], { encoding: 'utf8', maxBuffer: 1 << 28 }); return r.stdout + r.stderr.split('\n').slice(0, 2).join('\n'); };
let bad = 0;
const say = (file, text) => { if (++bad <= (process.env.SHOW || 20)) console.log(file + ': ' + text); };

if (mode === 'parse') {
  const all = files.flatMap(walk), list = path.join(tmp, 'list');
  fs.writeFileSync(list, all.join('\n') + '\n');
  const answers = new Map(ours(['parse', list]).split('\n').filter(x => x).map(x => x.split('\t')));
  let taken = 0, refused = 0;
  for (const file of all) {
    const text = fs.readFileSync(file, 'utf8'), source = ts.createSourceFile(file, text, ts.ScriptTarget.ESNext, false, ts.ScriptKind.TS);
    const wrong = source.parseDiagnostics[0], answer = answers.get(file) ?? 'no answer';
    const at = wrong && source.getLineAndCharacterOfPosition(wrong.start);
    if (wrong && /^SyntaxError.*\(\d+:\d+\)$/.test(answer)) refused++;
    else if (!wrong && answer === 'ok') taken++;
    else say(file, 'TypeScript ' + (wrong ? 'refuses it: ' + ts.flattenDiagnosticMessageText(wrong.messageText, ' ') + ' (' + (at.line + 1) + ':' + (at.character + 1) + ')' : 'takes it') + ', ours: ' + answer);
  }
  console.log('typescript parse: ' + taken + ' taken by both, ' + refused + ' refused by both, ' + bad + ' differ');
} else {
  let lines = 0;
  for (const file of files.flatMap(walk).filter(f => /\.ts$|main\.mts$/.test(f))) {
    const text = fs.readFileSync(file, 'utf8'), options = /^\/\/ options (\{.*\})/.exec(text); // the first line can change the options, as {"target": 8} for ES2021
    const js = ts.transpileModule(text, { fileName: file, reportDiagnostics: true, compilerOptions: { target: ts.ScriptTarget.ES2022, module: ts.ModuleKind.None, ...(options && JSON.parse(options[1])) } });
    const out = path.join(tmp, path.basename(file) + '.js'), isModule = file.endsWith('.mts');
    fs.writeFileSync(out, js.outputText.replace(/^"use strict";/, ''));
    if (isModule) for (const f of walk(path.dirname(file)))
      fs.writeFileSync(path.join(tmp, path.basename(f).replace(/ts$/, 'js')), ts.transpileModule(fs.readFileSync(f, 'utf8'), { fileName: f, compilerOptions: { target: ts.ScriptTarget.ES2022, module: ts.ModuleKind.ES2022, rewriteRelativeImportExtensions: true } }).outputText);
    const theirs = spawnSync('node', ['--no-warnings', '-e', `globalThis.print = x => console.log(String(x)); if (${isModule}) import(${JSON.stringify(path.join(tmp, 'main.mjs'))}).catch(e => console.log(String(e))); else try { console.log(String((0, eval)(require('fs').readFileSync(${JSON.stringify(out)}, 'utf8')))) } catch (e) { console.log(String(e)) }`], { encoding: 'utf8' });
    const expected = theirs.stdout.split('\n'), got = (ours(['run', file]) || '').split('\n');
    const k = expected.findIndex((x, i) => x !== got[i]);
    if (js.diagnostics.length || theirs.stderr || expected.length < 2) say(file, 'the test itself is wrong: ' + (js.diagnostics.map(d => { const at = d.file.getLineAndCharacterOfPosition(d.start); return ts.flattenDiagnosticMessageText(d.messageText, ' ') + ' (' + (at.line + 1) + ':' + (at.character + 1) + ')'; }).join() || theirs.stderr));
    else if (k >= 0 || got.length !== expected.length) say(file, 'line ' + (k + 1) + '\n  theirs ' + (expected[k] || '').slice(0, 200) + '\n  ours   ' + (got[k] || '').slice(0, 200));
    else lines += expected.length - 1;
  }
  console.log('typescript run: ' + lines + ' lines the same, ' + bad + ' files differ');
}
fs.rmSync(tmp, { recursive: true });
process.exit(bad ? 1 : 0);
