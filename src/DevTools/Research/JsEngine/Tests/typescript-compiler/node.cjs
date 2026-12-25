// node node.cjs PACKAGE TSCONFIG FOLDER: what `app tsc` of the host does, in Node: the messages of the folder, and those after a change in its first file. Times go to stderr.
'use strict';
const fs = require('fs'), path = require('path'), [dir, config, folder] = process.argv.slice(2), lib = path.join(dir, 'lib'), run = f => (0, eval)(fs.readFileSync(f, 'utf8'));
let began = performance.now(); const since = name => { const now = performance.now(); console.error(name + ': ' + Math.round(now - began) + ' ms'); began = performance.now(); };
const names = fs.readdirSync(folder, { recursive: true }).map(x => x.replace(/\\/g, '/')).filter(x => /\.[cm]?ts$/.test(x)).sort(), added = {};
const readFile = p => { try { return fs.readFileSync(p.startsWith('/lib/') ? lib + p.slice(4) : folder + p, 'utf8') + (added[p] || ''); } catch { return undefined; } };
run(path.join(lib, 'typescript.js')); since('load');
const check = run(path.join(__dirname, 'check.js'))(ts, readFile, fs.readFileSync(config, 'utf8'));
console.log(check(names.join('\n'))); since('first check');
added['/' + names[0]] = '\nexport const added: number = "text";\n'; console.log('--- after a change\n' + check(names[0])); since('second check');
delete added['/' + names[0]]; console.log('--- and back\n' + check(names[0])); since('third check');
