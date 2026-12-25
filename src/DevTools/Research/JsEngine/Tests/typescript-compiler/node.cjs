// node node.cjs PACKAGE TSCONFIG FOLDER|LIST: what `app tsc` of the host does, in Node: the messages of the folder, and those after a change in its first file. Times go to stderr.
// The host: app tsc PACKAGE TSCONFIG FOLDER|LIST ../../TypeCheck/check.js, with absolute paths.
'use strict';
const fs = require('fs'), path = require('path'), [dir, config, folder] = process.argv.slice(2), lib = path.join(dir, 'lib'), run = f => (0, eval)(fs.readFileSync(f, 'utf8'));
let began = performance.now(); const since = name => { const now = performance.now(); console.error(name + ': ' + Math.round(now - began) + ' ms'); began = performance.now(); };
const list = fs.statSync(folder).isFile() && fs.readFileSync(folder, 'utf8').trim().split('\n'), names = list ? [] : fs.readdirSync(folder, { recursive: true }).map(x => x.replace(/\\/g, '/')).filter(x => /\.[cm]?ts$/.test(x)).sort(), added = {};
// As .NET reads a file: UTF-8 or, with its mark, UTF-16.
const text = p => { const b = fs.readFileSync(p); return (b[0] === 0xFF && b[1] === 0xFE ? b.toString('utf16le') : b[0] === 0xFE && b[1] === 0xFF ? b.swap16().toString('utf16le') : b.toString('utf8')).replace(/^\uFEFF/, ''); };
const readFile = p => { try { return text(p.startsWith('/lib/') ? lib + p.slice(4) : list ? p : folder + p) + (added[p] || ''); } catch { return undefined; } };
run(path.join(lib, 'typescript.js')); since('load');
if (list) { global.makeCheck = run(path.join(__dirname, '../../TypeCheck/check.js')); global.readFile = readFile; global.config = () => fs.readFileSync(config, 'utf8'); const one = run(path.join(__dirname, 'cases.js')); for (const x of list) console.log(one(x)); return; }
const check = run(path.join(__dirname, '../../TypeCheck/check.js'))(ts, readFile, fs.readFileSync(config, 'utf8'));
console.log(check(names.join('\n'))); since('first check');
added['/' + names[0]] = '\nexport const added: number = "text";\n'; console.log('--- after a change\n' + check(names[0])); since('second check');
names.forEach((name, k) => added['/' + name] = '\ndeclare global { var added_' + k + ': number; }\n'); console.log('--- after a change in all\n' + check(names.join('\n'))); since('third check, all files');
