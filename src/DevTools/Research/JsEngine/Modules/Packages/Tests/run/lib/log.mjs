export const order = ['log.mjs'];
globalThis.order = order;
const show = v => typeof v === 'function' ? 'f ' + v.name : v === undefined ? 'undefined' : Array.isArray(v) ? '[' + v.map(show).join(', ') + ']' : v && typeof v === 'object' ? '{' + Object.keys(v).map(k => k + ': ' + show(v[k])).join(', ') + '}' : JSON.stringify(v);
export function log(name, f) {
  let v;
  try { v = f(); } catch (e) { v = 'threw ' + e; }
  if (v instanceof Promise) v.then(x => console.log(name + ': ' + show(x)), e => console.log(name + ': rejected ' + e)); else console.log(name + ': ' + show(v));
}
