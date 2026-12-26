#!/usr/bin/env bash
# types.sh: web.d.ts against tsc (types.ts and its own check, beside engine.d.ts and without "DOM"), and against the parts as they are at run time: the same names, and the same members of each.
# TS_DIR is that of ../../../Tests/typescript.sh, which downloads the compiler.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"; out="$(mktemp -d)"; trap 'rm -rf "$out"' EXIT
ts="${TS_DIR:-${TMPDIR:-/tmp}/typescript-judge}/typescript"
[ -f "$ts/bin/tsc" ] || { echo "no $ts/bin/tsc: run Tests/typescript.sh first" >&2; exit 1; }
cp "$here/types.ts" "$here"/../web.d.ts "$here"/../../../types/* "$out/"; rm "$out/abort.d.ts" # web.d.ts has them
node "$ts/bin/tsc" -p "$out" && echo "types.ts: as tsc says"
cat > "$out/names.cjs" <<'JS'
// NAME: member member ..  of each interface that has a variable of the same name
const ts = require(process.argv[2]), text = require("fs").readFileSync(process.argv[3], "utf8"), all = {};
const file = ts.createSourceFile("web.d.ts", text, ts.ScriptTarget.Latest, true), names = [];
for (const s of file.statements) {
	if (ts.isInterfaceDeclaration(s)) all[s.name.text] = { from: (s.heritageClauses ?? []).flatMap(h => h.types.map(t => t.expression.text)), members: s.members.filter(m => ts.isIdentifier(m.name)).map(m => m.name.text) };
	else if (ts.isVariableStatement(s)) names.push([s.declarationList.declarations[0].name.text, s.declarationList.declarations[0].type.members?.filter(m => m.name && m.name.text !== "prototype").map(m => m.name.text) ?? []]);
	else if (ts.isFunctionDeclaration(s)) names.push([s.name.text, []]);
}
console.log("const wanted = " + JSON.stringify(names.map(([name, own]) => [name, own, (all[name] ?? all[name[0].toUpperCase() + name.slice(1)] ?? { members: [] }).members, all[name]?.from ?? []])) + ";");
JS
node "$out/names.cjs" "$ts/lib/typescript.js" "$here/../web.d.ts" > "$out/run.js"
cat >> "$out/run.js" <<'JS'
const parts = "DOMException Event CustomEvent EventTarget AbortController AbortSignal URL URLSearchParams atob btoa TextEncoder TextDecoder structuredClone performance crypto fetch Headers Request Response Blob File FormData WebSocket MessageEvent CloseEvent".split(" ");
const wrong = [], same = (what, there, said) => { const a = [...new Set(there)].sort().join(" "), b = [...new Set(said)].sort().join(" "); if (a !== b) wrong.push(`${what}: there is ${a}, web.d.ts says ${b}`); };
same("globals", parts, wanted.map(w => w[0]));
for (const [name, own, members] of wanted) {
	const it = globalThis[name], keys = o => Object.getOwnPropertyNames(o).filter(k => !/^(constructor|prototype|length|[A-Z_]+)$/.test(k));
	if (typeof it === "object") same(name, keys(Object.getPrototypeOf(it)), members);
	else if (it.prototype) {
		same(name, keys(it).filter(k => k !== "name"), own.filter(k => !/^[A-Z_]+$/.test(k)));
		same(name + ".prototype", [...keys(it.prototype), ...name === "Event" ? ["isTrusted"] : []], [...members.filter(k => !/^[A-Z_]+$/.test(k) && !(k === "addEventListener" && name === "WebSocket")), ...name === "DOMException" ? ["name", "message"] : [], ...name === "Request" || name === "Response" ? ["bodyUsed", "text", "json", "blob", "formData", "bytes", "arrayBuffer"] : []]);
	}
}
console.log(wrong.length ? wrong.join("\n") : "web.d.ts: as the parts are");
JS
"${@:?types.sh PROGRAM, such as: dotnet web-tests.dll}" run "$out/run.js" | tee "$out/said"; grep -q "as the parts are" "$out/said"
