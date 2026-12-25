// Long chains give what short ones would: they are compiled in another way.
(function () {
	const out = [];
	const run = text => { try { return String(eval2(text)).slice(-60); } catch (e) { return e.name; } };
	const eval2 = globalThis.eval;
	const n = 3000, each = f => Array.from({ length: n }, (_, i) => f(i));
	const ops = ["+", "-", "*", "%", "&", "|", "^", "<<", ">>>", "/"];
	out.push(run(each(i => i).join("+")), run("''+" + each(i => i % 7).join("+")), run(each(i => "'" + i % 9 + "'").join("+")));
	out.push(run("1" + each(i => ops[i * 7 % 10] + (i % 13 + 1)).join("")));
	out.push(run("let x = 1; x = x" + each(i => i % 5 ? "+x" : "+(x=x+1)").join("") + "; x"));
	out.push(run("1" + each(i => "&&" + (i + 1)).join("")), run("0" + each(i => "||" + (i === n - 1 ? 8 : 0)).join("")), run("null" + each(i => "??" + (i === n - 5 ? 7 : null)).join("")));
	out.push(run("let k = 0; const f = v => (k++, v); if (f(1)" + each(i => i % 3 ? "&&f(1)" : "||f(0)").join("") + ") k = -k; k"));
	out.push(run("let k = 0; k = " + each(i => "(k++, " + i % 2 + ")").join(" || ") + "; k"));
	out.push(run("var r = '', q = 2999; " + each(i => "if (q === " + i + ") r = 'at " + i + "'; ").join("else ") + "else r = 'none'; r"));
	out.push(run("(function (q) { " + each(i => "if (q === " + i + ") return 'at " + i + "'; ").join("else ") + "else return 'none'; })(5000)"));
	out.push(run("1 + 2 * (3" + each(i => "+" + i).join("") + ") - 4"));
	return out.join("\n");
})()
