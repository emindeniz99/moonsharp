// What check.sh compares with Node. Every line goes through log, in the order of the evaluation.
import { log } from "./log.mjs";
import def, { count, up, Thing, renamed as other, a, b } from "./values.mjs";
import * as values from "./values.mjs";
import * as all from "./again.mjs";
import { ping } from "./cycle1.mjs";
import { waited } from "./waits.mjs";
import cls from "./class.mjs";
import "./log.mjs";
log("main starts", import.meta.url.length > 5, this);
log(def(2), count, other, a, b); up(); up(); log(count, values.count, new Thing().f());
log(Object.keys(values).join(), Object.keys(all).join(), all.nested.count, values[Symbol.toStringTag], typeof values, "count" in values, "zz" in values, values.zz);
for (const f of [() => { count = 5; }, () => { values.count = 5; }, () => { values.neu = 5; }, () => { delete values.count; }, () => up.x.y]) try { f(); log("no error"); } catch (e) { log(e.name); }
log(ping(3), waited, cls.name, new cls().v);
const later = await import("./later.mjs"); log(later.default, later.x, later === await import("./later.mjs"));
for (const f of ["./throws.mjs", "./throws.mjs", "./missing.mjs", "./wrong-name.mjs", "./wrong-syntax.mjs", { toString() { throw new RangeError("name"); } }]) try { await import(f); } catch (e) { log(e.name, e instanceof SyntaxError || f === "./missing.mjs" || e.message); }
const late = [1, 2].map(async x => (await import("./values.mjs")).count + x); log((await Promise.all(late)).join());
export { later as "a name", late }; export const [p, { q = 5 }] = [1, {}]; import("./main2.mjs").then(m => log(m.default()));
log("end");
