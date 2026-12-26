// node node-modules.mjs FOLDER: the programs of several modules that `ways modules` has written there with SHOW, against what the engine said. Each in a process of its own, since the globals stay.
import { execFile } from 'node:child_process';
import { readFileSync, readdirSync } from 'node:fs';
import { resolve } from 'node:path';
const folder = resolve(process.argv[2]), all = readdirSync(folder).filter(f => /^\d+$/.test(f)).sort((a, b) => a - b);
let same = 0, known = 0, wrong = 0;
// Without what is in the objects of modules. A name that `export *` finds twice below a module is in none of them; Node keeps it when the module finds it another way too.
const bare = s => { for (let last; last !== s;) { last = s; s = s.replace(/N\{[^{}]*\}/g, 'N').replace(/\{[^{}]*\}/g, 'O'); } return s; };
const one = n => new Promise(done => {
  const code = `process.on('unhandledRejection', () => 0); (0, eval)(require('fs').readFileSync(${JSON.stringify(folder + '/head.js')}, 'utf8')); let end = 'waits';
    import(${JSON.stringify(folder + '/' + n + '/m0.mjs')}).then(() => { end = 'ended'; }, e => { end = '! ' + e.name; }); setTimeout(() => { process.stdout.write(LOG.join('\\n') + '\\n' + LOG.last + '\\n' + end); process.exit(0); }, 150);`;
  execFile(process.execPath, ['--no-warnings', '-e', code], { maxBuffer: 1e8 }, (error, is) => {
    const said = readFileSync(`${folder}/${n}/said`, 'utf8');
    if (is === said) same++;
    else if (bare(is) === bare(said)) known++;
    else {
      wrong++; const a = is.split('\n'), b = said.split('\n'); let k = 0; while (a[k] === b[k]) k++;
      let at = 0; while (a[k]?.[at] === b[k]?.[at] && at < 1e5) at++;
      console.log(`WRONG ${folder}/${n}, line ${k}\n   Node ${a[k]?.slice(Math.max(0, at - 60), at + 140)}\n   here ${b[k]?.slice(Math.max(0, at - 60), at + 140)}`);
    }
    done();
  });
});
for (let k = 0; k < all.length;) await Promise.all(all.slice(k, k += 8).map(one));
console.log(`${wrong ? 'NODE_FAIL' : 'NODE_PASS'}: ${same} programs of modules the same, ${known} but for names that are there twice, ${wrong} not`);
process.exit(wrong ? 1 : 0);
