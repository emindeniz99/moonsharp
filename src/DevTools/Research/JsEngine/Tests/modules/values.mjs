import { log } from "./log.mjs";
export let count = 0; export function up() { count++; inner(); } const inner = () => { count += 10; };
export class Thing { f() { return new Thing() instanceof Thing; } }
const secret = "s"; export { secret as renamed }; export var a = 1, b = [a, 2];
export default function twice(x) { return x * 2; }
log("values runs", twice(4), hoisted()); function hoisted() { return "h"; }
