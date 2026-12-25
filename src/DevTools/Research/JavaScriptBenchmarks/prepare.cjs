// node prepare.cjs WORK HERE: WORK/programs/NAME.list, the files of each program in their order, from the lists of the suites themselves. programs.txt says how many rounds.
'use strict';
const fs = require('fs'), path = require('path'), vm = require('vm'), zlib = require('zlib'), [work, here] = process.argv.slice(2);
const out = path.join(work, 'programs'), js = path.join(work, 'jetstream'), octane = path.join(work, 'octane'); fs.mkdirSync(out, { recursive: true });
const rounds = new Map(fs.readFileSync(path.join(here, 'programs.txt'), 'utf8').split('\n').filter(x => x && x[0] !== '#').map(x => x.split(/\s+/)).map(x => [x[0], +x[1]])), names = [];
const write = (name, files, end) => { names.push(name); fs.writeFileSync(path.join(out, name + '.end.js'), end); fs.writeFileSync(path.join(out, name + '.list'), [path.join(here, 'prelude.js'), ...files, path.join(out, name + '.end.js')].join('\n') + '\n'); };
const fill = (file, values) => Object.entries(values).reduce((text, [k, v]) => text.replace(new RegExp('\\b' + k + '\\b(?=[,)])', 'g'), String(v)), fs.readFileSync(path.join(here, file), 'utf8'));

const parts = { gbemu: ['gbemu-part1', 'gbemu-part2'], zlib: ['zlib', 'zlib-data'], typescript: ['typescript', 'typescript-input', 'typescript-compiler'] };
for (const name of ['richards', 'deltablue', 'crypto', 'raytrace', 'earley-boyer', 'regexp', 'splay', 'navier-stokes', 'pdfjs', 'mandreel', 'gbemu', 'code-load', 'box2d', 'zlib', 'typescript'])
	write('octane-' + name, ['base', ...parts[name] || [name]].map(x => path.join(octane, x + '.js')), fill('octane.js', { ROUNDS: rounds.get('octane-' + name) ?? 2 }));

// The list of JetStream is in its driver, which is only read here: it stops before it would run something.
const driver = fs.readFileSync(path.join(js, 'JetStreamDriver.js'), 'utf8'), cut = driver.indexOf('const benchmarksByName');
const params = { testIterationCountMap: {}, testWorstCaseCountMap: {}, testList: [], testExcludeList: [] };
const all = vm.runInNewContext('var JetStreamParams = PARAMS, isInBrowser = false, isD8 = false, isSpiderMonkey = false; (function () {' + driver.slice(0, cut) + '\nreturn BENCHMARKS; }).call(globalThis)', { PARAMS: params, console, performance, URLSearchParams, self: {} });
const left = [], isAsync = b => { for (let c = b.constructor; c && c.name; c = Object.getPrototypeOf(c)) if (c.name === 'AsyncBenchmark') return true; return false; };
for (const b of all.flatMap(b => b.benchmarks || [b])) {
	const why = /Wasm/.test(b.constructor.name) || b.tags.has('wasm') ? 'wasm' : b.tags.has('octane') ? 'as in Octane' : b.tags.has('workertests') ? 'workers' : /-intl$/.test(b.name) ? 'Intl, which QuickJS-ng and our engine do not have'
		: ['Basic', 'WSL', 'OfflineAssembler'].includes(b.name) ? 'RegExp.lastMatch, which QuickJS-ng and our engine do not have' : b.name === 'source-map-wtb' ? 'wasm' : b.tags.has('default') || b.name.endsWith('-SP') ? null : 'not in the list that JetStream runs';
	if (why) { left.push(b.name + '\t' + why); continue; }
	const name = b.name.toLowerCase().replace(/[^a-z0-9]+/g, '-'), preloads = Object.fromEntries(b.preloadEntries);
	const files = b.files.map(f => { const p = path.join(js, f); if (f.endsWith('.z')) fs.writeFileSync(p.slice(0, -2), zlib.inflateSync(fs.readFileSync(p))); return f.endsWith('.z') ? p.slice(0, -2) : p; });
	const kept = {}; for (const [k, f] of Object.entries(preloads)) { const p = path.join(js, f); if (!fs.existsSync(p)) continue; kept[k] = p; if (/\.(glb|bin|png)$/.test(f)) fs.writeFileSync(p + '.text', fs.readFileSync(p).toString('latin1')); }
	fs.writeFileSync(path.join(out, name + '.start.js'), 'Object.assign(JetStream.preload, ' + JSON.stringify(kept) + '); Object.assign(JetStream.resources, ' + JSON.stringify(Object.fromEntries(Object.entries(kept).map(([k, p]) => [preloads[k], p]))) + ');');
	write(name, [path.join(out, name + '.start.js'), ...files], fill('jetstream.js', { ROUNDS: rounds.get(name) ?? 2, ARGUMENTS: JSON.stringify({ ...b._arguments, iterationCount: rounds.get(name) ?? 2 }), WAITS: isAsync(b), RESET: !!b._deterministicRandom }));
}
fs.writeFileSync(path.join(work, 'left-out.txt'), left.join('\n') + '\n'); fs.writeFileSync(path.join(work, 'names.txt'), names.join('\n') + '\n');
console.log(names.length + ' programs, ' + left.length + ' left out');
