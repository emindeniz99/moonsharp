// packages.cjs PROGRAM...: the folder run in Node.js 24 and in our engine, and the mistakes of errors.txt.
'use strict';
const fs = require('fs'), path = require('path'), os = require('os'), { spawnSync } = require('child_process'), app = process.argv.slice(2);
const run = (command, cwd) => { const r = spawnSync(command[0], command.slice(1), { cwd, encoding: 'utf8' }); return (r.stdout + r.stderr).trimEnd().split('\n'); };
const ours = (folder, ...more) => run([...app, 'packages', folder, './main.mjs', ...more], folder);
let bad = 0;
const theirs = run([process.execPath, '--no-warnings', 'main.mjs'], path.join(__dirname, 'run')), mine = ours(path.join(__dirname, 'run'), 'node');
theirs.forEach((line, k) => { if (line !== mine[k]) { bad++; console.log(`run, line ${k + 1}\n  Node ${line}\n  ours ${mine[k]}`); } });
console.log(`CommonJS and ES modules: ${theirs.length} lines, ${bad} differ`);
let right = 0;
const all = fs.readFileSync(path.join(__dirname, 'errors.txt'), 'utf8').split(/^=== /m).slice(1);
all.forEach((one, k) => {
  const [expected, ...files] = one.split(/^--- /m), folder = fs.mkdtempSync(path.join(os.tmpdir(), 'packages-'));
  for (const f of files) { const at = f.indexOf('\n'), name = path.join(folder, f.slice(0, at)); fs.mkdirSync(path.dirname(name), { recursive: true }); fs.writeFileSync(name, f.slice(at + 1)); }
  // The error, with the place of the first line of its stack.
  const got = ours(folder), at = got.findIndex(l => / {4}at .*:\d+:\d+\)?$/.test(l)), place = at < 0 ? '' : ' (' + /([^\s(]+:\d+:\d+)\)?$/.exec(got[at])[1] + ')', from = got.findIndex(l => /^\w*Error: /.test(l));
  const text = from < 0 ? got.join('\n') : [...got.slice(0, from), got[from] + place].join('\n');
  if (text === expected.trimEnd()) right++; else { bad++; console.log(`errors.txt ${k + 1}\n  expected ${expected.trimEnd()}\n  got      ${text}`); }
});
console.log(`mistakes: ${right} of ${all.length} as expected`);
process.exit(bad ? 1 : 0);
