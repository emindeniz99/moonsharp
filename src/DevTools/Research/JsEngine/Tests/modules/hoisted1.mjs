// Functions are there before any module of a cycle runs, and the namespace object of one that has not run.
import { twice, late, K } from './hoisted2.mjs';
import * as ns from './hoisted1.mjs';
import dflt from './hoisted1.mjs';
export function once(x) { return x + 1; }
export default function () { return 'default ' + dflt.name; }
export let value = 7;
export class C { static v = once(1); }
console.log('a', twice(2), dflt(), late(), Object.keys(ns).join(), C.v, K);
try { console.log(early); } catch (e) { console.log(e.message); }
let early = 1;
for (const get of [() => { throw 'get'; }, () => undefined, () => () => ({}), () => () => 1])
  try { for await (const x of { [Symbol.asyncIterator]: () => ({ next: () => ({ done: false }), get return() { return get(); } }) }) break; console.log('left'); } catch (e) { console.log(e.message ?? e); }
const order = [], asked = import('./hoisted4.mjs').then(m => order.push(m.x)); order.push('script'); await asked; console.log(order.join());
