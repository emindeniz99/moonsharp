// packages.cjs PROGRAM...: the folder run in Node.js 24 and in our engine, the mistakes of errors.txt, and the files of collect.txt.
'use strict';
const fs = require('fs'), path = require('path'), os = require('os'), { spawnSync } = require('child_process'), app = process.argv.slice(2);
const run = (command, cwd, env) => { const r = spawnSync(command[0], command.slice(1), { cwd, encoding: 'utf8', env: { ...process.env, ...env } }); return (r.stdout + r.stderr).trimEnd().split('\n'); };
const ours = (folder, ...more) => run([...app, 'packages', folder, './main.mjs', ...more], folder);
let bad = 0;
const theirs = run([process.execPath, '--no-warnings', 'main.mjs'], path.join(__dirname, 'run')), mine = ours(path.join(__dirname, 'run'), 'node');
theirs.forEach((line, k) => { if (line !== mine[k]) { bad++; console.log(`run, line ${k + 1}\n  Node ${line}\n  ours ${mine[k]}`); } });
console.log(`CommonJS and ES modules: ${theirs.length} lines, ${bad} differ`);
// === expected, and --- files: each in a folder of its own.
function cases(file, get) {
  const all = fs.readFileSync(path.join(__dirname, file), 'utf8').split(/^=== /m).slice(1); let right = 0;
  all.forEach((one, k) => {
    const [expected, ...files] = one.split(/^--- /m), folder = fs.mkdtempSync(path.join(os.tmpdir(), 'packages-'));
    for (const f of files) { const at = f.indexOf('\n'), name = path.join(folder, f.slice(0, at)); fs.mkdirSync(path.dirname(name), { recursive: true }); fs.writeFileSync(name, f.slice(at + 1)); }
    const text = get(folder);
    if (text === expected.trimEnd()) right++; else { bad++; console.log(`${file} ${k + 1}\n  expected ${expected.trimEnd()}\n  got      ${text}`); }
  });
  console.log(`${file}: ${right} of ${all.length} as expected`);
}
cases('errors.txt', folder => {
  // The error, with the place of the first line of its stack.
  const got = ours(folder), at = got.findIndex(l => / {4}at .*:\d+:\d+\)?$/.test(l)), place = at < 0 ? '' : ' (' + /([^\s(]+:\d+:\d+)\)?$/.exec(got[at])[1] + ')', from = got.findIndex(l => /^\w*Error: /.test(l));
  return from < 0 ? got.join('\n') : [...got.slice(0, from), got[from] + place].join('\n');
});
// COLLECT=0: the program is one as Unity compiles a finished game, which has no Collect.
if (process.env.COLLECT !== '0') cases('collect.txt', folder => {
  const r = spawnSync(app[0], [...app.slice(1), 'packages', folder, './main.mjs'], { cwd: folder, encoding: 'utf8', env: { ...process.env, JS_BUNDLE: 'list' } });
  return [...r.stdout.split('\n').filter(l => l.startsWith('bundle: ')), ...r.stderr.trimEnd().split('\n').map(l => l.replace(/^\d+ /, ''))].join('\n');
});
process.exit(bad ? 1 : 0);
