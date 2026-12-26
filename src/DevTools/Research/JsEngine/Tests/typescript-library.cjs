// typescript-library.cjs DIR ENGINE_FOLDER -- PROGRAM...: whether types/ says what the engine has. DIR holds the package `typescript`. Asks its checker for each global value and the members
// of it, of its prototype and of what a few calls give, and asks the engine for the same. Prints one name a line: "- x" is declared and not there, "+ x" is there and not declared.
'use strict';
const fs = require('fs'), os = require('os'), path = require('path'), { spawnSync } = require('child_process');
const [dir, engine] = process.argv.slice(2, 4), app = process.argv.slice(process.argv.indexOf('--') + 1), ts = require(path.join(dir, 'lib/typescript.js'));
const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'ts-')), config = ts.readConfigFile(path.join(engine, 'types/tsconfig.json'), ts.sys.readFile).config;
// An object of each kind, where the class alone does not show all that an object has.
const samples = { Error: 'new Error("", { cause: 1 })', AggregateError: 'new AggregateError([], "", { cause: 1 })', SuppressedError: 'new SuppressedError(1, 2)', RegExp: '/x/', String: 'Object("")', Function: 'function f() {}', Generator: '(function*() {})()',
  ArrayIterator: '[][Symbol.iterator]()', AsyncGenerator: '(async function*() {})()', RegExpExecArray: '/(?<a>x)/d.exec("x")' };
const empty = path.join(tmp, 'empty.ts'); fs.writeFileSync(empty, '');
const options = ts.convertCompilerOptionsFromJson(config.compilerOptions, tmp).options;
const program = ts.createProgram([path.join(engine, 'types/engine.d.ts'), path.join(engine, 'types/abort.d.ts'), empty], options), checker = program.getTypeChecker(), file = program.getSourceFile(empty);
const name = s => s.escapedName.toString().replace(/^__@([a-zA-Z]+)@\d+$/, '@@$1').replace(/^___/, '__');
const members = type => checker.getPropertiesOfType(type).map(name).filter(x => !/^\d+$|^__(call|new|index)$/.test(x));
const declared = new Set();
const symbols = checker.getSymbolsInScope(file, ts.SymbolFlags.Value | ts.SymbolFlags.Interface);
for (const s of symbols) {
  if (samples[s.name] && !(s.flags & ts.SymbolFlags.Value)) for (const m of members(checker.getDeclaredTypeOfSymbol(s))) declared.add(s.name + '.prototype.' + m);
  if (!(s.flags & ts.SymbolFlags.Value)) continue;
  declared.add(s.name);
  const type = checker.getTypeOfSymbolAtLocation(s, file);
  if (s.name === 'globalThis' || s.name === 'undefined' || s.name === 'NaN' || s.name === 'Infinity') continue;
  for (const m of members(type)) if (!type.getProperty('prototype') || !(m in Function.prototype) || s.name === 'Function') declared.add(s.name + '.' + m);
  const proto = type.getProperty('prototype');
  if (proto) { const p = checker.getTypeOfSymbolAtLocation(proto, file), name = p.symbol?.name; if (p.flags & ts.TypeFlags.Object) for (const m of members(p)) declared.add(s.name + '.prototype.' + m); }
}
const script = path.join(tmp, 'names.js');
fs.writeFileSync(script, `const out = [], samples = { ${Object.entries(samples).map(([k, v]) => k + ': ' + v).join(', ')} }, own = ['out', 'samples', 'own', 'key', 'text', 'has', 'print'];
const key = x => x.startsWith('@@') ? Symbol[x.slice(2)] : x, text = k => typeof k === 'symbol' ? '@@' + k.description.replace('Symbol.', '') : k;
const has = (o, k) => o !== null && o !== undefined && key(k) in Object(o);
for (const x of ${JSON.stringify([...declared].filter(x => !x.endsWith('.prototype')))}) {
  const [a, b, c] = x.split('.'), v = globalThis[a];
  if (!(b === undefined ? a in globalThis : c === undefined ? has(v, b) : v && has(v.prototype, c) || has(samples[a.endsWith('Error') && !samples[a] ? 'Error' : a], c))) out.push('- ' + x);
}
const declared = new Set(${JSON.stringify([...declared])}), inherited = ['length', 'name', 'prototype', 'constructor', 'arguments', 'caller', '@@toStringTag'];
const add = (at, o) => { for (const k of Reflect.ownKeys(o).map(text)) if (!inherited.includes(k) && !declared.has(at + k) && !(at.endsWith('.prototype.') && declared.has('Object.prototype.' + k)) && !k.startsWith('__')) out.push('+ ' + at + k); };
own.push('declared', 'inherited', 'add');
for (const k of Reflect.ownKeys(globalThis).map(text)) {
  if (own.includes(k) || k === 'globalThis') continue;
  if (!declared.has(k)) out.push('+ ' + k);
  const v = globalThis[k];
  if (v === null || typeof v !== 'object' && typeof v !== 'function') continue;
  add(k + '.', v); if (typeof v === 'function' && v.prototype) add(k + '.prototype.', v.prototype);
}
out.sort().join('\\n');`);
const lines = spawnSync(app[0], [...app.slice(1), 'run', script], { encoding: 'utf8' }).stdout.trim();
fs.rmSync(tmp, { recursive: true });
const errors = ts.getPreEmitDiagnostics(program).map(d => ts.flattenDiagnosticMessageText(d.messageText, ' '));
if (errors.length) { console.log(errors.join('\n')); process.exit(1); }
console.log(lines);
