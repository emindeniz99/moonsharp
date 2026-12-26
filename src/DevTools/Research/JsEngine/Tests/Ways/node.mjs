// node node.mjs FOLDER: the programs that `ways write` has put there, as a script and as a module of their own, against what the engine said.
import { readFileSync, readdirSync } from 'node:fs';
import { resolve } from 'node:path';
import { createContext, runInContext } from 'node:vm';
process.on('unhandledRejection', () => 0);
globalThis.HIT = () => {};
const folder = resolve(process.argv[2]), wait = () => new Promise(f => setTimeout(f, 30));
let same = 0, wrong = 0;
for (const one of readdirSync(folder)) for (const kind of ['script', 'module']) {
  const file = `${folder}/${one}/${kind}`, said = readFileSync(file + '.said', 'utf16le').replace('\ufeff', '');
  let is;
  globalThis.LINE = null;
  const world = kind === 'script' ? createContext({ HIT: () => {} }) : globalThis; // const at the top of a script stays
  try {
    const main = kind === 'script' ? runInContext(readFileSync(file + '.js', 'utf8'), world) : await import(file + '.mjs');
    if (world.LINE || !main?.drive) { await wait(); is = 'ends ended\n' + (world.LINE?.() ?? ''); }
    else is = await main.drive(kind === 'script' ? main.tests : Object.keys(main).filter(k => /^t\d/.test(k)).sort((a, b) => a.slice(1) - b.slice(1)).map(k => main[k]));
  } catch (e) { await wait(); is = 'ends with ' + (e?.name ?? 'Uncaught') + '\n' + (world.LINE?.() ?? ''); }
  if (is === said || is.startsWith('ends with') && is.split('\n')[1] === said.split('\n')[1]) { same++; continue; } // Node and the host tell the end of a module in other ways
  wrong++;
  const a = is.split('\n'), b = said.split('\n'), k = a.findIndex((l, k) => l !== b[k]); let at = 0;
  while (a[k]?.[at] === b[k]?.[at] && at < 1e5) at++;
  console.log(`WRONG ${file}, line ${k}\n   Node ${a[k]?.slice(Math.max(0, at - 60), at + 140)}\n   here ${b[k]?.slice(Math.max(0, at - 60), at + 140)}`);
}
console.log(`${wrong ? 'NODE_FAIL' : 'NODE_PASS'}: ${same} texts the same, ${wrong} not`);
process.exit(wrong ? 1 : 0);
