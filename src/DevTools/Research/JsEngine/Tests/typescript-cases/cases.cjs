// cases.cjs PACKAGE CASES CACHE [--shorten] [--only TEXT] [--show N] -- PROGRAM...: the test cases of TypeScript itself against our engine; see cases.sh, which calls it, and README.md.
// PACKAGE is the folder of the package `typescript`, CASES the folder tests/cases of its repository. What the package and Node say is kept in CACHE, since it does not change.
'use strict';
const fs = require('fs'), path = require('path'), os = require('os'), crypto = require('crypto'), { spawn, fork } = require('child_process');
const cut = process.argv.indexOf('--'), args = process.argv.slice(2, cut), app = process.argv.slice(cut + 1), [pack, cases, cache] = args;
const option = name => args.includes(name) ? args[args.indexOf(name) + 1] : undefined;
const escape = s => s.replace(/[\\\n\r\t\u2028\u2029\ud800-\udfff]/g, c => c === '\\' ? '\\\\' : c === '\n' ? '\\n' : c === '\r' ? '\\r' : c === '\t' ? '\\t' : '\\u' + c.charCodeAt(0).toString(16));
const unescape = s => s.replace(/\\(.)/g, (_, c) => c === 'n' ? '\n' : c === 'r' ? '\r' : c);

// ---- a case: its files and settings ---------------------------------------------------------------------------------

function read(ts, file) {
  const text = ts.sys.readFile(file), settings = {}, names = {}, files = [];
  let name = path.basename(file), lines = [], named = false;
  const end = () => { if (named || lines.some(l => l.trim())) files.push({ name, text: lines.join('\n') }); lines = []; };
  for (const line of text.split(/\r?\n/)) {
    const m = /^\/\/\s*@(\w+)\s*:\s*([^\r\n]*)/.exec(line);
    if (!m) { lines.push(line); continue; }
    if (m[1].toLowerCase() === 'filename') { if (named) end(); lines = []; named = true; name = m[2].trim().replace(/\\/g, '/'); } else { names[m[1].toLowerCase()] = m[2].trim(); settings[m[1].toLowerCase()] = m[2].trim().toLowerCase().replace(/;$/, ''); }
  }
  end();
  return { settings, jsx: jsxOf(settings, names), files: files.map(f => ({ ...f, name: path.posix.normalize(f.name).replace(/^(\.\/|\/|[a-z]:\/)/i, '') })) };
}

// Where the elements of a case come from, as JS_JSX of the host says it: the module that has jsx, or "=h =Fragment" for the classic form, which is also taken for `preserve`.
function jsxOf(settings, names) {
  if (/^react-jsx/.test(settings.jsx ?? '') || names.jsximportsource) return names.jsximportsource ?? 'react';
  const form = `=${names.jsxfactory ?? (names.reactnamespace ?? 'React') + '.createElement'} =${names.jsxfragmentfactory ?? 'React.Fragment'}`;
  return /^=[A-Za-z_][\w.]* =(?!null$)[A-Za-z_][\w.]*$/.test(form) ? form : classic;
}
const classic = '=React.createElement =React.Fragment';

const isTs = f => /\.([cm]?ts|tsx)$/.test(f.name), isDeclaration = f => /\.d(\.\w+)?\.[cm]?ts$/.test(f.name);

// Why a case is not run, or undefined.
function leftOut(ts, one, sources) {
  const s = one.settings, is = (k, v) => (s[k] ?? '').split(',').map(x => x.trim()).includes(v);
  if (one.jsx === classic && (s.jsxfactory || s.reactnamespace || s.jsxfragmentfactory)) return 'options with another meaning'; // a wrong name for the function that elements call
  if (is('experimentaldecorators', 'true')) return 'the older decorators';
  if (one.files.some(f => /\.([cm]?js|jsx)$/.test(f.name)) || is('allowjs', 'true') || is('checkjs', 'true')) return 'JavaScript files';
  if (one.files.some(f => /(^|\/)(node_modules|package\.json|tsconfig\.json)/.test(f.name)) || s.paths || s.baseurl || s.typeroots || s.types || s.link) return 'packages';
  if (one.files.some(f => !isTs(f))) return 'other files';
  if (is('usedefineforclassfields', 'false') || is('verbatimmodulesyntax', 'true') || is('preservevalueimports', 'true') || is('importsnotusedasvalues', 'preserve') || is('importsnotusedasvalues', 'error')) return 'options with another meaning';
  const code = sources.filter(x => !isDeclaration(x));
  if (!code.length) return 'declarations only';
  if (sources.some(x => x.source.parseDiagnostics.length)) return 'a syntax error on purpose';
  if (code.some(x => /\.cts$/.test(x.name) || x.source.statements.some(n => n.kind === ts.SyntaxKind.ExportAssignment && n.isExportEquals || n.kind === ts.SyntaxKind.ImportEqualsDeclaration && n.moduleReference.kind === ts.SyntaxKind.ExternalModuleReference))) return 'CommonJS';
}

// What runs in both engines before a case: __top shows the names at the top of a file. React and the module in `elements` say what each element is.
const prelude = `var __top = (function () {
  const own = Reflect.ownKeys, text = k => typeof k === 'symbol' ? String(k) : k;
  const source = Function.prototype.toString, proto = Object.getPrototypeOf, of = Object.getOwnPropertyDescriptor, string = String, quote = JSON.stringify, out = __out;
  delete globalThis.__out; Math.random = () => 0.5;
  const members = (o, depth, not) => own(o).filter(k => !not.includes(k)).slice(0, 40).map(k => { const d = of(o, k); return text(k) + (d.get || d.set ? '=' + (d.get ? 'get' : '') + (d.set ? 'set' : '') : '=' + show(d.value, depth - 1)); }).join(', ');
  function show(v, depth) {
    if (v === null) return 'null';
    if (typeof v === 'string') return quote(v);
    if (typeof v === 'bigint') return v + 'n';
    if (typeof v !== 'object' && typeof v !== 'function') return Object.is(v, -0) ? '-0' : string(v);
    if (v === globalThis) return 'global';
    if (typeof v === 'function') {
      const s = source.call(v);
      if (/\\[native code\\]/.test(s)) return 'native';
      const p = of(v, 'prototype')?.value;
      return (/^(abstract\\s+)?class\\b/.test(s) ? 'class ' : 'function ') + (typeof v.name === 'string' ? v.name : '?') + '/' + v.length + (depth > 0 ? '{' + members(v, depth, ['length', 'name', 'prototype', 'arguments', 'caller']) + '}' + (p && typeof p === 'object' ? '[' + members(p, 0, ['constructor']) + ']' : '') : '');
    }
    if (depth <= 0) return Array.isArray(v) ? '[..]' : '{..}';
    let kind = ''; try { kind = proto(v)?.constructor?.name; } catch { }
    return (Array.isArray(v) ? '' : typeof kind === 'string' ? kind : '?') + '{' + members(v, depth, ['stack']) + '}';
  }
  const element = name => (...a) => { out(name + ' ' + show(a, 4)); return { element: name }; };
  globalThis.React = { createElement: element('createElement'), Fragment: 'Fragment', Component: class Component { constructor(props) { this.props = props; } }, jsx: element('jsx'), jsxs: element('jsxs') };
  return names => { for (const k in names) { let s; try { s = show(names[k](), 2); } catch (e) { s = 'throws ' + e?.name; } out(k + ' = ' + s); } };
})();`;

const elements = 'export const { createElement, Fragment, Component, jsx, jsxs } = React; export default React;';

// The names at the top of a file that have a value, by its text and by what the package makes of it.
function names(ts, source, js) {
  const K = ts.SyntaxKind, all = new Set(), made = new Set();
  const collect = (file, into) => {
    const name = n => { if (n.kind === K.Identifier) into.add(n.text); else for (const e of n.elements) if (e.name) name(e.name); };
    for (const s of file.statements) {
      if (s.modifiers?.some(m => m.kind === K.DeclareKeyword)) continue;
      if (s.kind === K.VariableStatement) s.declarationList.declarations.forEach(d => name(d.name));
      else if ([K.FunctionDeclaration, K.ClassDeclaration, K.EnumDeclaration, K.ModuleDeclaration].includes(s.kind) && s.name?.kind === K.Identifier) into.add(s.name.text);
    }
  };
  collect(source, all); collect(ts.createSourceFile('a.js', js, ts.ScriptTarget.ESNext), made);
  return [...all].filter(n => made.has(n) && !n.startsWith('__') && n !== 'console');
}

// The syntax errors that TypeScript's checker finds and not its parser: those of the numbers from 1000 to 1999 in this case alone, without the library. By name of the file.
function grammar(ts, sources, settings) {
  const byName = new Map(sources.map(x => ['/' + x.name, x])), found = new Map();
  if (!sources.length || sources.some(x => x.source.parseDiagnostics.length)) return found;
  // these say something about the settings, the library or other files
  const about = new Set([1202, 1203, 1205, 1208, 1259, 1269, 1286, 1287, 1295, 1309, 1323, 1324, 1343, 1361, 1362, 1371, 1375, 1378, 1432, 1448, 1470, 1471, 1479, 1484, 1485, 1541, 1542, 1543]);
  const options = { noLib: true, target: ts.ScriptTarget.ESNext, module: ts.ModuleKind.ESNext, moduleResolution: ts.ModuleResolutionKind.Bundler, allowImportingTsExtensions: true, noEmit: true, alwaysStrict: false, allowUnreachableCode: true, allowUnusedLabels: true, experimentalDecorators: settings.experimentaldecorators === 'true' };
  const host = { getSourceFile: n => byName.get(n)?.source, getDefaultLibFileName: () => 'lib.d.ts', writeFile() { }, getCurrentDirectory: () => '/', getCanonicalFileName: n => n, useCaseSensitiveFileNames: () => true, getNewLine: () => '\n', fileExists: n => byName.has(n), readFile: n => byName.get(n)?.text, directoryExists: () => true, getDirectories: () => [] };
  try {
    for (const d of ts.createProgram([...byName.keys()], options, host).getSemanticDiagnostics()) if (d.file && (d.code >= 1000 && d.code < 2000 && !about.has(d.code) || d.code === 2369)) { const n = d.file.fileName.slice(1); if (!found.has(n)) found.set(n, d.code + ' ' + ts.flattenDiagnosticMessageText(d.messageText, ' ')); }
  } catch (e) { }
  return found;
}

function specifiers(ts, source) {
  const all = new Set(), visit = n => {
    if ((n.kind === ts.SyntaxKind.ImportDeclaration || n.kind === ts.SyntaxKind.ExportDeclaration) && n.moduleSpecifier) all.add(n.moduleSpecifier.text);
    if (n.kind === ts.SyntaxKind.CallExpression && n.expression.kind === ts.SyntaxKind.ImportKeyword && n.arguments[0]?.text) all.add(n.arguments[0].text);
    ts.forEachChild(n, visit);
  };
  visit(source); return [...all];
}

// The settings that TypeScript has for the form in jsxOf.
function jsxOptions(ts, form) {
  const [factory, fragment] = form.split(' ').map(x => x.slice(1));
  return form[0] === '=' ? { jsx: ts.JsxEmit.React, jsxFactory: factory, jsxFragmentFactory: fragment } : { jsx: ts.JsxEmit.ReactJSX, jsxImportSource: form, moduleDetection: ts.ModuleDetectionKind.Force };
}

// ---- what the package and Node say: in processes of their own, once ------------------------------------------------

async function judge() {
  const vm = require('vm'), util = require('util'), ts = require(path.resolve(pack, 'lib/typescript.js')), list = JSON.parse(fs.readFileSync(option('--list'), 'utf8')), all = [];
  let out = [];
  process.on('unhandledRejection', e => out.push('unhandled ' + (e?.name ?? 'thrown')));
  process.on('uncaughtException', e => out.push('uncaught ' + e?.name));
  for (const id of list) {
    const one = read(ts, path.join(cases, id));
    const options = { target: ts.ScriptTarget.ES2022, module: ts.ModuleKind.ES2022, alwaysStrict: false, ...jsxOptions(ts, one.jsx) };
    const sources = one.files.filter(isTs).map(f => ({ ...f, source: ts.createSourceFile('/' + f.name, f.text, { languageVersion: ts.ScriptTarget.ESNext, impliedNodeFormat: undefined }, true) }));
    const result = { id, jsx: one.jsx, parse: [], run: [], links: [], out: [] };
    for (const x of sources) {
      const wrong = x.source.parseDiagnostics[0]; x.module = !!x.source.externalModuleIndicator || one.jsx[0] !== '=' && x.name.endsWith('x');
      x.js = undefined; let early;
      if (!wrong && !isDeclaration(x)) {
        try { x.js = ts.transpileModule(x.text, { fileName: x.name, compilerOptions: options }).outputText; } catch (e) { x.js = 'throw new Error("the package fails")'; }
        try { x.module ? new vm.SourceTextModule(x.js) : new vm.Script(x.js); } catch (e) { early = e.name + ': ' + e.message; }
      }
      result.parse.push({ name: x.name, module: x.module, text: x.text, wrong: wrong && ts.flattenDiagnosticMessageText(wrong.messageText, ' '), early });
    }
    const late = grammar(ts, sources, one.settings);
    result.parse.forEach(p => { if (!p.wrong && late.has(p.name)) p.early = p.early ?? late.get(p.name); });
    result.why = leftOut(ts, one, sources) ?? (late.size ? 'a syntax error that only the checker finds' : undefined);
    if (!result.why) {
      const code = sources.filter(x => !isDeclaration(x)), byName = new Map(code.map(x => [x.name, x]));
      for (const x of code) {
        const top = names(ts, x.source, x.js);
        x.whole = x.text + (top.length ? '\n;__top({ ' + top.map(n => n + ': () => ' + n).join(', ') + ' });' : '');
        x.js = ts.transpileModule(x.whole, { fileName: x.name, compilerOptions: options }).outputText;
        x.links = new Map();
        for (const s of new Set([...specifiers(ts, x.source), 'react', one.jsx, one.jsx + '/jsx-runtime'])) {
          const at = path.posix.normalize(s.startsWith('/') ? s.slice(1) : path.posix.join(path.posix.dirname(x.name), s));
          const to = /^[./]/.test(s) && [at, at + '.ts', at + '.mts', at + '/index.ts', at.replace(/\.(m?)js$/, '.$1ts')].find(n => byName.has(n));
          if (!to && x.name.endsWith('x') && /^(react|preact|@emotion\/react|\/?jsx)(\/jsx-runtime)?$/.test(s)) { x.links.set(s, '__jsx.js'); result.links.push([x.name, s, '__jsx.js']); }
          if (to) { x.links.set(s, to); result.links.push([x.name, s, to]); }
        }
        result.run.push({ name: x.name, module: x.module, text: x.whole });
      }
      byName.set('__jsx.js', { name: '__jsx.js', js: elements, links: new Map() });
      result.empty = code.every(x => !x.js.replace(/^"use strict";|export \{\s*\};|^\/\/.*$|\/\*[^]*?\*\/|\s/gm, ''));
      out = [];
      const context = vm.createContext({}, { microtaskMode: undefined }), modules = new Map();
      for (const name of ['WebAssembly', 'SharedArrayBuffer', 'Atomics', 'Intl', 'console']) vm.runInContext(`delete globalThis.${name}`, context);
      context.__out = s => { out.push(s); };
      context.console = Object.fromEntries(['log', 'info', 'warn', 'error', 'debug'].map(k => [k, (...a) => { out.push(util.format(...a)); }]));
      const load = name => {
        if (!modules.has(name)) {
          const x = byName.get(name);
          modules.set(name, new vm.SourceTextModule(x.js, { context, identifier: name, importModuleDynamically: s => dynamic(name, s), initializeImportMeta: m => { m.url = name; } }));
        }
        return modules.get(name);
      };
      const missing = s => { const e = vm.runInContext('new Error("Cannot find module")', context); throw e; };
      const start = async name => { const m = load(name); if (m.status === 'unlinked') await m.link((s, from) => { const to = byName.get(from.identifier).links.get(s); return to ? load(to) : missing(s); }); await m.evaluate({ timeout: 2000 }); return m; };
      const dynamic = (from, s) => { const to = byName.get(from).links.get(s); return to ? start(to) : missing(s); };
      result.end = 'ran';
      try {
        vm.runInContext(prelude, context);
        for (const x of code) {
          if (x.module) {
            let timer; const late = new Promise(done => { timer = setTimeout(() => done('late'), 300); });
            if (await Promise.race([start(x.name), late]) === 'late') result.end = 'waits';
            clearTimeout(timer);
          } else new vm.Script(x.js, { filename: x.name, importModuleDynamically: s => dynamic(x.name, s) }).runInContext(context, { timeout: 2000 });
          await new Promise(done => setImmediate(done));
        }
      } catch (e) { result.end = e?.code === 'ERR_SCRIPT_EXECUTION_TIMEOUT' ? 'endless' : e?.name ?? 'thrown'; result.message = String(e?.message); }
      await new Promise(done => setImmediate(done));
      result.out = out.slice(0, 500);
    }
    all.push(result);
  }
  fs.writeFileSync(option('--to'), JSON.stringify(all)); process.exit(0);
}

// ---- our engine ----------------------------------------------------------------------------------------------------

// A file of cases through the host. When the host ends or says nothing for 10 seconds, that is the answer for the case it was at, and the next one starts a new host.
async function ours(list, file) {
  fs.writeFileSync(file, ['prelude\t' + escape(prelude), ...list.flatMap(c => ['case\t' + c.id, 'jsx\t' + c.jsx, ...c.parse.map(p => `parse\t${p.name}\t${+p.module}\t${escape(p.text)}`), ...c.links.map(l => 'link\t' + l.map(escape).join('\t')),
    'module\t__jsx.js\t' + elements, ...c.run.filter(r => r.module).map(r => `module\t${r.name}\t${escape(r.text)}`), ...c.run.map(r => `run\t${r.name}\t${+r.module}\t${r.module ? '' : escape(r.text)}`), 'go'])].join('\n') + '\n');
  const answers = [];
  while (answers.length < list.length) {
    const before = answers.length;
    await new Promise(done => {
      const child = spawn(app[0], [...app.slice(1), 'cases', file, String(answers.length)], { stdio: ['ignore', 'pipe', 'pipe'] });
      let rest = '', now, error = '', timer;
      const alive = () => { clearTimeout(timer); timer = setTimeout(() => { if (now) now.hang = true; child.kill('SIGKILL'); }, 10000); };
      alive(); child.stdout.setEncoding('utf8'); child.stderr.on('data', d => { if (error.length < 2000) error += d; });
      child.stdout.on('data', d => {
        alive(); const lines = (rest + d).split('\n'); rest = lines.pop();
        for (const line of lines) {
          const at = line.indexOf('\t'), kind = line.slice(0, at), text = unescape(line.slice(at + 1));
          if (kind === 'case') now = { parse: {}, out: [] };
          else if (kind === 'parse') { const t = text.indexOf('\t'); now.parse[text.slice(0, t)] = text.slice(t + 1); }
          else if (kind === 'out') now.out.push(text);
          else { const [end, message] = text.split('\t'); Object.assign(now, { end, message }); answers.push(now); now = undefined; }
        }
      });
      child.on('close', () => {
        clearTimeout(timer);
        if (now || answers.length === before) answers.push({ parse: {}, out: [], ...now, end: now?.hang ? 'hang' : 'crash', message: error.split('\n').slice(0, 3).join(' ') });
        done();
      });
    });
  }
  return answers;
}

// What is wrong with our answer: [how, what]. how: parse, run or broken.
function compare(want, got) {
  const all = [], broken = got.end === 'crash' || got.end === 'hang';
  if (broken) all.push(['broken', got.end + ' ' + (got.message ?? '')]);
  for (const p of want.parse) {
    const answer = got.parse[p.name] ?? 'no answer', took = answer === 'ok';
    if (answer.startsWith('crash')) all.push(['broken', p.name + ': ' + answer]);
    else if (p.wrong && took) all.push(['parse', p.name + ': takes what is wrong: ' + p.wrong]);
    else if (!p.wrong && !took && !p.early) all.push(['parse', p.name + ': ' + answer]);
  }
  if (want.why || broken) return all;
  const kind = s => s.replace(/^unhandled (\w+).*$/s, 'unhandled $1').replace(/\n    at .*$/s, ''), a = want.out.map(kind), b = got.out.map(kind);
  if (want.end !== got.end) all.push(['run', `ends with ${got.end}${got.message ? ' (' + got.message + ')' : ''} and not ${want.end}${want.message ? ' (' + want.message + ')' : ''}`]);
  else { const k = a.findIndex((x, i) => x !== b[i]); if (k >= 0 || b.length > a.length && a.length < 500) all.push(['run', `says ${(b[k < 0 ? a.length : k] ?? 'nothing').slice(0, 200)} and not ${(k < 0 ? 'nothing' : a[k]).slice(0, 200)}`]); }
  return all;
}

async function main() {
  const here = __dirname, walk = f => fs.statSync(f).isDirectory() ? fs.readdirSync(f).sort().flatMap(x => walk(path.join(f, x))) : /\.tsx?$/.test(f) ? [f] : [];
  const ids = ['conformance', 'compiler'].flatMap(d => fs.existsSync(path.join(cases, d)) ? walk(path.join(cases, d)) : []).map(f => path.relative(cases, f));
  const key = crypto.createHash('sha256').update(fs.readFileSync(__filename, 'utf8').split('// ---- our engine')[0]).update(process.version + ids.length).digest('hex').slice(0, 16), kept = path.join(cache, `judge-${key}.json`), cores = os.availableParallelism();
  const tmp = fs.mkdtempSync(path.join(cache, 'run-'));
  if (!fs.existsSync(kept)) {
    const parts = await Promise.all(Array.from({ length: cores }, (_, k) => new Promise((done, fail) => {
      const list = path.join(tmp, 'list' + k), to = path.join(tmp, 'judge' + k);
      fs.writeFileSync(list, JSON.stringify(ids.filter((_, i) => i % cores === k)));
      fork(__filename, [pack, cases, cache, '--judge', '--list', list, '--to', to, '--'], { execArgv: ['--experimental-vm-modules', '--no-warnings', '--max-old-space-size=3000', '--stack-size=6000'] }).on('close', c => c ? fail(new Error('the judge ended with ' + c)) : done(JSON.parse(fs.readFileSync(to, 'utf8'))));
    })));
    fs.writeFileSync(kept, JSON.stringify(parts.flat().sort((a, b) => a.id < b.id ? -1 : 1)));
  }
  let list = JSON.parse(fs.readFileSync(kept, 'utf8'));
  const only = option('--only'); if (only) list = list.filter(c => c.id.includes(only));
  const chunks = Array.from({ length: cores }, () => []); list.forEach((c, k) => chunks[k % cores].push(c));
  const answers = await Promise.all(chunks.map((c, k) => ours(c, path.join(tmp, 'cases' + k))));
  const got = new Map(chunks.flatMap((c, k) => c.map((x, i) => [x.id, answers[k][i]])));
  fs.rmSync(tmp, { recursive: true });

  const expectedFile = path.join(here, 'expected.txt'), known = new Set(fs.existsSync(expectedFile) ? fs.readFileSync(expectedFile, 'utf8').split('\n').filter(l => l && !l.startsWith('#')).map(l => l.split('\t').slice(0, 2).join('\t')) : []);
  const now = new Map(), rows = new Map(), why = new Map(), total = { files: 0 };
  const row = name => { if (!rows.has(name)) rows.set(name, { cases: 0, parsed: 0, run: 0, ran: 0, empty: 0, defines: 0, broken: 0 }); return rows.get(name); };
  for (const c of list) {
    const wrong = compare(c, got.get(c.id)), parts = c.id.split('/'), has = k => wrong.some(w => w[0] === k);
    for (const k of ['broken', 'parse', 'run']) if (has(k)) now.set(c.id + '\t' + k, wrong.find(w => w[0] === k)[1].replace(/\s+/g, ' ').slice(0, 300));
    if (c.why) why.set(c.why, (why.get(c.why) ?? 0) + 1);
    total.files += c.parse.length;
    for (const r of [row('all'), row(parts[0]), ...parts.length > 2 ? [row(parts.slice(0, 2).join('/'))] : []]) {
      if (c.parse.length) { r.cases++; if (!has('parse') && !has('broken')) r.parsed++; }
      if (!c.why) { r.run++; if (!has('run') && !has('broken')) r.ran++; if (c.empty) r.empty++; else if (c.end === 'ran' && c.out.every(l => / = (class |function |undefined$|native)/.test(l))) r.defines++; }
      if (has('broken')) r.broken++;
    }
  }
  const inList = l => !only || l.includes(only), worse = [...now.keys()].filter(k => !known.has(k)), better = [...known].filter(k => inList(k) && !now.has(k) && got.has(k.split('\t')[0]));
  const show = +(option('--show') ?? 20);
  for (const k of worse.slice(0, show)) console.log('worse: ' + k.replace('\t', ' ') + ': ' + now.get(k));
  if (worse.length > show) console.log(`and ${worse.length - show} more`);
  for (const k of better.slice(0, show)) console.log('better: ' + k.replace('\t', ' '));
  const percent = (a, b) => b ? (Math.floor(a * 1000 / b) / 10).toFixed(1) + '%' : '', line = (n, r) => `| ${n} | ${r.cases} | ${r.parsed} | ${percent(r.parsed, r.cases)} | ${r.run} | ${r.ran} | ${percent(r.ran, r.run)} | ${r.empty} | ${r.defines} | ${r.broken} |`;
  const a = row('all');
  console.log(`read: ${a.parsed} of ${a.cases} cases (${percent(a.parsed, a.cases)}), ${total.files} files; run: ${a.ran} of ${a.run} (${percent(a.ran, a.run)}); broken: ${a.broken}; ${better.length} better, ${worse.length} worse than expected.txt`);
  if (args.includes('--reasons')) { const by = new Map(); for (const [k, v] of now) { const m = v.replace(/^[^:]*\.[cm]?ts: /, '').replace(/'[^']*'|"[^"]*"|\(\S*\d+:\d+\)|\d+/g, '_').slice(0, 110), q = k.split('\t')[1] + ' ' + m; (by.get(q) ?? by.set(q, []).get(q)).push(k.split('\t')[0]); } console.log([...by].sort((x, y) => y[1].length - x[1].length).slice(0, 60).map(([m, l]) => `${l.length}\t${m}\t${l.slice(0, 2).join(' ')}`).join('\n')); }
  if (args.includes('--shorten') || args.includes('--rewrite')) {
    const keep = args.includes('--rewrite') ? [...now.keys()] : [...known].filter(k => now.has(k) || !got.has(k.split('\t')[0]));
    fs.writeFileSync(expectedFile, '# What fails today, by cases.sh: the case, how, and why at the time.\n' + keep.sort().map(k => k + '\t' + (now.get(k) ?? '')).join('\n') + '\n');
    const out = [...why].sort((x, y) => y[1] - x[1]).map(([w, n]) => `| ${w} | ${n} |`);
    fs.writeFileSync(path.join(here, 'cases.md'), `# Our engine and the test cases of TypeScript\n\nMade by \`cases.sh\`; [README.md](README.md) says what the columns mean.\n\n| Folder | Cases | Read | | To run | As in Node | | of them: types only | only define | Broken |\n|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|\n`
      + [...rows].sort((x, y) => x[0] === 'all' ? -1 : y[0] === 'all' ? 1 : x[0] < y[0] ? -1 : 1).map(([n, r]) => line(n.includes('/') ? n : `**${n}**`, r)).join('\n') + `\n\nNot run, only read:\n\n| Why | Cases |\n|---|---:|\n${out.join('\n')}\n`);
  }
  process.exit(worse.length ? 1 : 0);
}

(args.includes('--judge') ? judge() : main()).catch(e => { console.error(e); process.exit(2); });
