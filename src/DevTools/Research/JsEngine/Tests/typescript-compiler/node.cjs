// node node.cjs PACKAGE TSCONFIG FOLDER|LIST: what `app tsc` of the host does, in Node: the messages of the folder, and those after a change in its first file. Times go to stderr.
// The host: app tsc PACKAGE TSCONFIG FOLDER|LIST ../../TypeCheck/check.js, with absolute paths.
'use strict';
const fs = require('fs'), path = require('path'), [dir, config, folder] = process.argv.slice(2), lib = path.join(dir, 'lib'), run = f => (0, eval)(fs.readFileSync(f, 'utf8'));
let began = performance.now(); const since = name => { const now = performance.now(); console.error(name + ': ' + Math.round(now - began) + ' ms'); began = performance.now(); };
const list = fs.statSync(folder).isFile() && fs.readFileSync(folder, 'utf8').trim().split('\n'), names = list ? [] : fs.readdirSync(folder, { recursive: true }).map(x => x.replace(/\\/g, '/')).filter(x => /\.[cm]?ts$/.test(x)).sort(), added = {};
const readFile = p => { try { return fs.readFileSync(p.startsWith('/lib/') ? lib + p.slice(4) : list ? p : folder + p, 'utf8').replace(/^\uFEFF/, '') + (added[p] || ''); } catch { return undefined; } };
run(path.join(lib, 'typescript.js')); since('load');
if (list) { global.makeCheck = run(path.join(__dirname, '../../TypeCheck/check.js')); global.readFile = readFile; global.config = () => fs.readFileSync(config, 'utf8'); const one = run(path.join(__dirname, 'cases.js')); for (const x of list) console.log(one(x)); return; }
const check = run(path.join(__dirname, '../../TypeCheck/check.js'))(ts, readFile, fs.readFileSync(config, 'utf8'));
console.log(check(names.join('\n'))); since('first check');
added['/' + names[0]] = '\nexport const added: number = "text";\n'; console.log('--- after a change\n' + check(names[0])); since('second check');
names.forEach((name, k) => added['/' + name] = '\ndeclare global { var added_' + k + ': number; }\n'); console.log('--- after a change in all\n' + check(names.join('\n'))); since('third check, all files');
