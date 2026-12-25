// Which turn of the promises everything of for await and yield* comes in.
const log = []; const tick = n => { let p = Promise.resolve(); for (let k = 1; k <= n; k++) p = p.then(() => log.push(k)); return p; };
const gens = { none: () => ({ next: () => ({ done: false }) }), obj: () => ({ next: () => ({ done: false }), return: () => ({}) }), one: () => ({ next: () => ({ done: false }), return: () => 1 }), rej: () => ({ next: () => ({ done: false }), return: () => Promise.reject('no') }), thr: () => ({ next: () => ({ done: false }), return() { throw 'thrown'; } }) };
for (const name in gens) for (const how of ['break', 'throw', 'return']) {
  log.length = 0; const it = { [Symbol.asyncIterator]: gens[name] };
  const f = async () => { for await (const x of it) { log.push('in'); if (how === 'break') break; if (how === 'throw') throw 'body'; return 'value'; } log.push('left'); };
  const t = tick(9); f().then(v => log.push('ok ' + v), e => log.push('error ' + (e.message ?? e))); await t; console.log(name, how, log.join());
}
for (const how of ['break', 'throw', 'return', 'end']) { log.length = 0; const it = (function* () { try { yield 1; } finally { log.push('fin'); } })();
  const f = async () => { for await (const x of it) { log.push('in'); if (how === 'break') break; if (how === 'throw') throw 'body'; if (how === 'return') return 'value'; } log.push('left'); };
  const t = tick(9); f().then(v => log.push('ok ' + v), e => log.push('error ' + e)); await t; console.log('sync', how, log.join()); }
for (const how of [0, 1]) { log.length = 0; const g = async function* () { yield* [1, Promise.resolve(2)]; log.push('after'); }; const t = tick(12); (async () => { const i = g(); if (how === 1) { await i.next(); log.push('n'); await i.return('x'); log.push('r'); } else for await (const x of i) log.push('v' + x); })(); await t; console.log('yield*', how, log.join()); }
