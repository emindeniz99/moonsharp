// temporal-polyfill and FormatJS as packages, before and after this script has put something that throws in place of the functions of the library. exec, toString and the like stay: the engine
// asks for those itself (README.md).
const lines = [], add = x => { lines[lines.length] = x; };

function use() {
	add(Temporal.PlainDate.from("2024-01-31").add({ months: 1 }).toString());
	add(Temporal.ZonedDateTime.from("2024-03-31T02:30[UTC]").add({ hours: 25 }).toString());
	add(Temporal.PlainDate.from("2020-02-29").until("2024-07-01", { largestUnit: "year" }).toString());
	try { Temporal.PlainDate.from("x"); } catch (e) { add(e.name + ": " + e.message); }
	add(new Intl.NumberFormat("tr").format(1234567.891));
	add(new Intl.NumberFormat("en", { style: "currency", currency: "USD" }).format(1234.5));
	add(new Intl.NumberFormat("tr", { style: "currency", currency: "TRY" }).format(1234.5));
	add(new Intl.NumberFormat("en", { notation: "compact" }).format(1234567));
}

use();
const kept = ["exec", "set", "add", "then", "toString", "valueOf", "join", "toJSON", "toISOString", "constructor", "prototype", "toLocaleString"];

for (const C of [Array, String, Number, Boolean, Map, Set, WeakMap, Promise, Date, RegExp, Function, Math, JSON])
	for (const o of [C, C.prototype])
		if (o)
			for (const k of Object.getOwnPropertyNames(o)) {
				let isKept = false;
				for (let i = 0; i < kept.length; i++) isKept ||= kept[i] === k;
				const d = Object.getOwnPropertyDescriptor(o, k);
				if (!isKept && typeof d.value == "function" && d.writable) o[k] = () => { throw new Error("changed " + k); };
			}

globalThis.Map = globalThis.Math = globalThis.Object = null;
use();
let all = "";
for (let i = 0; i < lines.length; i++) all += lines[i] + (i % 8 == 7 ? "\n" : " | ");
all;
