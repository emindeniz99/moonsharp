// node.cjs FILE FIRST: what Node says of the cases that fail in our engine, each in a context of its own: a line of JSON for each. For run.py.
'use strict';
const vm = require('vm'), { prelude, cases } = JSON.parse(require('fs').readFileSync(process.argv[2], 'utf8')); let outs = [];
const text = e => { try { return e !== null && typeof e === 'object' && 'message' in e ? (e.name || 'Error') + '\t' + e.name + ': ' + e.message : 'thrown\t' + String(e); } catch { return 'thrown\t?'; } };
process.on('unhandledRejection', e => outs.push('unhandled ' + text(e))); process.on('uncaughtException', e => outs.push('unhandled ' + text(e)));
(async () => {
  for (const one of cases.slice(+process.argv[3])) {
    outs = []; let end = 'ran';
    try {
      const context = vm.createContext({ console: { log() { }, warn() { }, error() { }, info() { }, debug() { } } });
      vm.runInContext(prelude, context, { timeout: 5000 });
      for (const [name, code] of one.parts) vm.runInContext(code, context, { timeout: 5000, filename: name });
    } catch (e) { end = e && e.code === 'ERR_SCRIPT_EXECUTION_TIMEOUT' ? 'endless\t' : text(e); }
    for (let k = 0; k < 3; k++) await new Promise(r => setImmediate(r));
    process.stdout.write(JSON.stringify({ id: one.id, end, outs }) + '\n');
  }
})();
