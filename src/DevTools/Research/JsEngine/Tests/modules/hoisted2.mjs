import a, { once, value, C } from './hoisted1.mjs';
import './hoisted3.mjs';
export function twice(x) { return once(once(x)); }
export function late() { return value + C.name; }
export const K = await 5;
console.log('b', once(1), a(), twice(5));
try { late(); } catch (e) { console.log(e.name, e.message); }
export { twice as "a name" };
