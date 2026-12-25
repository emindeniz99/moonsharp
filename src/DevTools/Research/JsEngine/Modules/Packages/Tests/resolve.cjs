// resolve.cjs FROM COUNT -- PROGRAM...: which file a specifier means, against Node.js 24. A table of odd packages, and COUNT random ones from the seed FROM on. Node is asked with
// import.meta.resolve and require.resolve; the names of its errors are compared, not their texts.
'use strict';
const fs = require('fs'), path = require('path'), os = require('os'), { spawnSync } = require('child_process'), { createRequire } = require('module'), { pathToFileURL, fileURLToPath } = require('url');
if (!process.execArgv.includes('--experimental-import-meta-resolve')) process.exit(spawnSync(process.execPath, ['--experimental-import-meta-resolve', '--no-warnings', '--no-deprecation', ...process.argv.slice(1)], { stdio: 'inherit' }).status);
const cut = process.argv.indexOf('--'), [first, count] = process.argv.slice(2, cut), app = process.argv.slice(cut + 1), top = fs.mkdtempSync(path.join(os.tmpdir(), 'resolve-'));

const p = (o) => JSON.stringify(o);
// [title, files by path, specifiers, importer = main.mjs]
const table = [
  ['no package.json', { 'node_modules/a/index.js': '', 'node_modules/b.js': '', 'node_modules/c/x.js': '' }, ['a', 'b', 'c', 'c/x', 'c/x.js', 'd', 'a/index.js', 'a/']],
  ['main', { 'node_modules/a/package.json': p({ main: 'lib' }), 'node_modules/a/lib/index.js': '', 'node_modules/b/package.json': p({ main: './x' }), 'node_modules/b/x.js': '', 'node_modules/c/package.json': p({ main: 'gone.js' }), 'node_modules/c/index.js': '', 'node_modules/d/package.json': p({ main: 'gone.js' }),
    'node_modules/e/package.json': p({ main: 5 }), 'node_modules/e/index.js': '', 'node_modules/f/package.json': p({ main: './lib/' }), 'node_modules/f/lib/index.js': '', 'node_modules/f/lib.js': '', 'node_modules/g/package.json': p({ main: '' }), 'node_modules/g/index.js': '', 'node_modules/h/package.json': p({ main: '.' }), 'node_modules/h/index.js': '',
    'node_modules/i/package.json': p({ main: 'x.json' }), 'node_modules/i/x.json': '{}', 'node_modules/j/package.json': p({ main: 'x' }), 'node_modules/j/x': '', 'node_modules/j/x.js': '', 'node_modules/k/package.json': '{}', 'node_modules/k/index.json': '{}' }, ['a', 'b', 'c', 'd', 'e', 'f', 'g', 'h', 'i', 'j', 'k', 'a/lib', 'a/lib/index.js']],
  ['exports', { 'node_modules/a/package.json': p({ main: 'old.js', exports: './new.js' }), 'node_modules/a/new.js': '', 'node_modules/a/old.js': '', 'node_modules/b/package.json': p({ exports: { '.': './x.js', './sub': './y.js', './gone': './gone.js', './no': null, './dir/*': './d/*.js', './dir/private/*': null, './all/*.js': './d/*.js', './in/*/deep': './d/*.js' } }), 'node_modules/b/x.js': '', 'node_modules/b/y.js': '', 'node_modules/b/d/a.js': '', 'node_modules/b/d/b/c.js': '', 'node_modules/b/d/private/p.js': '',
    'node_modules/c/package.json': p({ exports: ['./x.js', './y.js'] }), 'node_modules/c/x.js': '', 'node_modules/d/package.json': p({ exports: { require: './r.js', import: './i.js' } }), 'node_modules/d/r.js': '', 'node_modules/d/i.js': '', 'node_modules/e/package.json': p({ exports: { node: { import: './ni.js', require: './nr.js' }, default: './d.js' } }), 'node_modules/e/ni.js': '', 'node_modules/e/nr.js': '', 'node_modules/e/d.js': '' },
    ['a', 'a/old.js', 'a/new.js', 'b', 'b/sub', 'b/sub.js', 'b/gone', 'b/no', 'b/dir/a', 'b/dir/b/c', 'b/dir/private/p', 'b/dir/', 'b/dir', 'b/all/a.js', 'b/all/a', 'b/in/a/deep', 'b/package.json', 'c', 'd', 'e', 'b/dir/../x', 'b/dir/./a', 'b/dir/node_modules/a', 'b//sub', 'b/']],
  ['odd exports', { 'node_modules/a/package.json': p({ exports: null }), 'node_modules/a/index.js': '', 'node_modules/b/package.json': p({ exports: {} }), 'node_modules/b/index.js': '', 'node_modules/c/package.json': p({ exports: [] }), 'node_modules/c/index.js': '', 'node_modules/d/package.json': p({ exports: { '.': './x.js', import: './y.js' } }), 'node_modules/d/x.js': '', 'node_modules/e/package.json': p({ exports: '../a/index.js' }), 'node_modules/f/package.json': p({ exports: 'x.js' }), 'node_modules/f/x.js': '',
    'node_modules/g/package.json': p({ exports: './a/../x.js' }), 'node_modules/g/x.js': '', 'node_modules/h/package.json': p({ exports: './node_modules/z/x.js' }), 'node_modules/i/package.json': p({ exports: 5 }), 'node_modules/j/package.json': p({ exports: { '.': [null, 'bad', './x.js'] } }), 'node_modules/j/x.js': '', 'node_modules/k/package.json': p({ exports: { '.': ['bad', null] } }), 'node_modules/l/package.json': p({ exports: { '.': [{ nothing: './y.js' }, './x.js'] } }), 'node_modules/l/x.js': '',
    'node_modules/m/package.json': p({ exports: { '.': { nothing: './x.js' } } }), 'node_modules/n/package.json': p({ exports: { import: { nothing: './x.js' }, require: { nothing: './x.js' }, default: './x.js' } }), 'node_modules/n/x.js': '', 'node_modules/o/package.json': p({ exports: { default: null } }), 'node_modules/q/package.json': '{ not json', 'node_modules/q/index.js': '', 'node_modules/r/package.json': p({ exports: false }), 'node_modules/r/index.js': '', 'node_modules/s/package.json': p({ exports: { '.': ['bad', 'worse'] } }), 'node_modules/t/package.json': p({ exports: { '.': [null, null] } }),
    'node_modules/u/package.json': p({ exports: './dir' }), 'node_modules/u/dir/index.js': '', 'node_modules/v/package.json': p({ exports: './x' }), 'node_modules/v/x.js': '', 'node_modules/w/package.json': '[]', 'node_modules/w/index.js': '', 'node_modules/x/package.json': p({ exports: './%2e/x.js' }) },
    [...'abcdefghijklmnoqrstuvwx']],
  ['patterns', { 'node_modules/a/package.json': p({ exports: { './*': './x/*.js', './f/*': './y/*.js', './f/*.css': './z/*.css', './f/a*': './w/*.js', './g/*/b/*': './x/*.js', './dbl/*': './x/*/*.js', './lit/a': './x/a.js', './lit/*': './y/*.js' } }), 'node_modules/a/x/a.js': '', 'node_modules/a/x/b/c.js': '', 'node_modules/a/y/a.js': '', 'node_modules/a/y/b.js': '', 'node_modules/a/z/s.css': '', 'node_modules/a/w/b.js': '', 'node_modules/a/x/d/d.js': '' },
    ['a/a', 'a/b/c', 'a/f/a', 'a/f/b', 'a/f/ab', 'a/f/s.css', 'a/f/.css', 'a/f/', 'a/dbl/d', 'a/lit/a', 'a/lit/b', 'a/g/1/b/2', 'a/*', 'a/f/*', 'a']],
  ['scopes', { 'node_modules/@s/a/package.json': p({ exports: { '.': './x.js', './y': './y.js' } }), 'node_modules/@s/a/x.js': '', 'node_modules/@s/a/y.js': '', 'node_modules/@s/b/index.js': '', 'node_modules/@s/b/c.js': '' }, ['@s/a', '@s/a/y', '@s/a/z', '@s/b', '@s/b/c.js', '@s/b/c', '@s', '@', '@/a', '@s/', '.a', 'a%2fb', 'a\\b', '%', 'node:fs']],
  ['relative', { 'a.js': '', 'b/index.js': '', 'c/package.json': p({ main: 'x.js' }), 'c/x.js': '', 'd': '', 'd.js': '', 'e.json': '{}', 'f.mjs': '', 'g.js': '', 'g/index.js': '', 'h.js': '', 'h.json': '' }, ['./a.js', './a', './b', './b/', './b/index', './c', './c/', './d', './e', './e.json', './f', './g', './g/', './h', '.', './', './b/../a.js', './/a.js', './none', './b/.', './b/..']],
  ['upward', { 'x/y/main.mjs': '', 'node_modules/a/index.js': '', 'x/node_modules/b/index.js': '', 'x/node_modules/a/other.js': '', 'x/y/node_modules/c/package.json': p({ exports: { './z': './z.js' } }), 'x/y/node_modules/c/z.js': '', 'node_modules/c/index.js': '' }, ['a', 'b', 'c', 'c/z', '../../node_modules/a/index.js', '../node_modules/b'], 'x/y/main.mjs'],
  ['packages in packages', { 'node_modules/a/package.json': '{}', 'node_modules/a/lib/m.mjs': '', 'node_modules/a/node_modules/b/index.js': '', 'node_modules/b/index.js': '', 'node_modules/c/index.js': '', 'node_modules/a/lib/b.js': '' }, ['a', 'b', 'c', './b.js', '../node_modules/b/index.js', '../../b/index.js'], 'node_modules/a/lib/m.mjs'],
  ['itself', { 'package.json': p({ name: 'me', exports: { '.': './main.mjs', './x': './lib/x.js', './no': null } }), 'lib/x.js': '', 'node_modules/me/index.js': '' }, ['me', 'me/x', 'me/no', 'me/y', './lib/x.js']],
  ['itself without exports', { 'package.json': p({ name: 'me', main: 'x.js' }), 'x.js': '' }, ['me', 'me/x.js']],
  ['imports', { 'package.json': p({ name: 'me', imports: { '#a': './a.js', '#dep': 'dep', '#deep': 'dep/deep.js', '#both': { require: './r.js', import: './i.js' }, '#x/*': './x/*.js', '#gone': './gone.js', '#no': null, '#up': '../x.js', '#abs': '/x.js', '#url': 'https://a.b/c.js', '#list': ['nothing', './a.js'], '#missing': 'missing', '#self': '#a', '#ext/*.js': './x/*.js', '#d/*': 'dep/*', '#/a': './a.js', '#/*': './x/*' } }), 'a.js': '', 'r.js': '', 'i.js': '', 'x/a.js': '',
    'node_modules/dep/package.json': p({ main: 'm.js' }), 'node_modules/dep/m.js': '', 'node_modules/dep/deep.js': '' }, ['#a', '#dep', '#deep', '#both', '#x/a', '#x/b', '#gone', '#no', '#up', '#abs', '#list', '#missing', '#none', '#', '#self', '#ext/a.js', '#d/deep.js', '#/a', '#/a.js', '#x/']],
  ['no imports', { 'package.json': '{}' }, ['#a']],
  ['imports are of the nearest package.json', { 'package.json': p({ imports: { '#a': './a.js' } }), 'a.js': '', 'sub/package.json': '{}', 'sub/main.mjs': '' }, ['#a'], 'sub/main.mjs'],
  ['"module" is for bundlers', { 'node_modules/a/package.json': p({ main: 'm.js', module: 'e.js' }), 'node_modules/a/m.js': '', 'node_modules/a/e.js': '' }, ['a']],
];

function random(seed) {
  let state = seed * 2654435761 | 0;
  const next = n => { state = Math.imul(state ^ state >>> 15, 1 | state) + 0x6D2B79F5 | 0; let t = state; t = Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0) % n; }, pick = l => l[next(l.length)];
  const files = ['x.js', 'y.js', 'a/x.js', 'a/y.js', 'a/b/x.js', 'b/x.css', 'index.js', 'a.js', 'a/index.js', 'm.mjs', 'c.cjs', 'd.json'];
  const target = d => { switch (next(d > 0 ? 12 : 7)) { case 0: return null; case 1: return pick(['bad', '../x.js', './../x.js', './a/./x.js', './node_modules/x.js', './none.js', '.', './', 7, true, 'dep', 'dep/x.js']); case 2: return './*.js'; case 3: return './a/*.js'; case 4: return './a/*';
    case 5: case 6: return './' + pick(files); case 7: return Array.from({ length: next(4) }, () => target(d - 1)); default: return Object.fromEntries(Array.from({ length: next(4) }, () => [pick(['import', 'require', 'node', 'default', 'browser', 'development', 'module-sync', 'types']), target(d - 1)])); } };
  const keys = ['.', './x', './x.js', './a', './a/*', './*', './a/*.js', './a/b/*', './*/x', './b/*.css', './a/', './a*', './*.js', './a/b/x', './a/*/x', '.x', './', '*'];
  const map = (names, prefix) => Object.fromEntries(Array.from({ length: 1 + next(6) }, () => [prefix + pick(names), target(2)]));
  const exports = pick([() => target(2), () => map(keys, ''), () => map(keys, ''), () => map(keys, '')])();
  const inside = ['', '/x', '/x.js', '/a', '/a/x', '/a/x.js', '/a/b/x', '/b/x.css', '/a/y', '/y', '/none', '/a/', '/index.js', '/package.json', '/a/b/../x', '/*', '/a/*'];
  const all = Object.fromEntries(files.map(f => ['node_modules/pack/' + f, '']));
  all['node_modules/pack/package.json'] = p({ name: 'pack', ...(next(8) ? { exports } : {}), ...(next(3) ? {} : { main: pick(['x', './a', 'a/', 'none', 'd', 'm.mjs']) }) });
  all['node_modules/dep/index.js'] = all['node_modules/dep/x.js'] = '';
  all['package.json'] = p({ name: 'me', imports: map(['a', 'b', 'x/*', 'x/*.js', '*', 'x/a', 'x/'], '#') }); all['x.js'] = all['a/x.js'] = all['a.js'] = '';
  return ['random ' + seed, all, [...inside.map(x => 'pack' + x), '#a', '#b', '#x/a', '#x/x', '#x/x.js', '#c', '#x/']];
}

const kinds = [[/^Cannot find (module|package) /, 'not found'], [/^(Package subpath|No "exports" main)/, 'ERR_PACKAGE_PATH_NOT_EXPORTED'], [/^Invalid "(ex|im)ports" target/, 'ERR_INVALID_PACKAGE_TARGET'], [/^Invalid module /, 'ERR_INVALID_MODULE_SPECIFIER'], [/^Invalid package config/, 'ERR_INVALID_PACKAGE_CONFIG'],
  [/^Package import specifier/, 'ERR_PACKAGE_IMPORT_NOT_DEFINED'], [/part of Node.js/, 'of Node.js']];
(async () => {
  const { resolve: metaResolve } = (await import("data:text/javascript,export const resolve = import.meta.resolve;"));
  const asks = [];
  for (const [title, files, specifiers, importer = 'main.mjs'] of [...table, ...Array.from({ length: +count }, (_, k) => random(+first + k))]) {
    const folder = path.join(top, String(asks.length));
    for (const [name, text] of Object.entries({ [importer]: '', ...files })) { fs.mkdirSync(path.dirname(path.join(folder, name)), { recursive: true }); fs.writeFileSync(path.join(folder, name), text); }
    for (const kind of ['import', 'require']) for (const specifier of specifiers) asks.push({ title, folder, kind, importer, specifier });
  }
  const file = path.join(top, 'asks'); fs.writeFileSync(file, asks.map(a => [a.folder, a.kind, 'node', a.importer, a.specifier].join('\t')).join('\n') + '\n');
  const r = spawnSync(app[0], [...app.slice(1), 'resolve', file], { encoding: 'utf8', maxBuffer: 1 << 28 }), answers = r.stdout.split('\n');
  let same = 0, more = 0, differ = 0; const extra = [];
  asks.forEach((a, k) => {
    const from = path.join(a.folder, a.importer); let theirs;
    try {
      const at = a.kind === 'require' ? createRequire(from).resolve(a.specifier) : fileURLToPath(metaResolve(a.specifier, pathToFileURL(from).href));
      theirs = !path.isAbsolute(at) || at === a.specifier && !at.startsWith(top) ? 'of Node.js' : fs.statSync(at, { throwIfNoEntry: false })?.isFile() ? path.relative(a.folder, at) : 'not found';
    } catch (e) { theirs = /MODULE_NOT_FOUND|DIR_IMPORT/.test(e.code) ? 'not found' : e.code ?? e.message; if (/scheme|node:/.test(e.message)) theirs = 'of Node.js'; }
    const text = answers[k] ?? 'nothing ' + r.stderr.slice(0, 300), ours = text[0] === '!' ? (kinds.find(([x]) => x.test(text.slice(1))) ?? [0, text])[1] : text;
    // require() says of what is no name of a package, and of # without "imports", only that it is not there.
    if (ours === theirs || a.kind === 'require' && theirs === 'not found' && /SPECIFIER|IMPORT_NOT_DEFINED/.test(ours)) same++;
    else if (theirs === 'not found' && text[0] !== '!') { more++; if (a.kind === 'require' || !a.title.startsWith('random')) extra.push(`${a.title}: ${a.kind} ${a.specifier} -> ${text}`); }
    else if (++differ <= (process.env.SHOW || 20)) console.log(`${a.title}: ${a.kind} ${a.specifier}\n  Node ${theirs}\n  ours ${text}${process.env.TEXT ? '\n  ' + fs.readFileSync(path.join(a.folder, 'node_modules/pack/package.json')) + '\n  ' + fs.readFileSync(path.join(a.folder, 'package.json')) : ''}`);
  });
  if (process.env.MORE) console.log(extra.join('\n'));
  console.log(`resolution: ${same} of ${asks.length} as Node.js, ${more} that only ours finds, ${differ} differ`);
  process.exit(differ ? 1 : 0);
})();
