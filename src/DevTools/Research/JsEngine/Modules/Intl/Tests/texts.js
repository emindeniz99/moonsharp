// What String, Array and BigInt get from Intl.
(function () {
	const out = [], code = s => [...s].map(c => c.codePointAt(0) < 127 ? c : "<" + c.codePointAt(0).toString(16) + ">").join(""), attempt = f => { try { return f(); } catch (e) { return e.name; } };
	const texts = ["istanbul IĞDIR ığdır İzmir", "I\u0307 I\u0323\u0307 I\u0301\u0307 \u0130", "I\ud800\uddfd\u0307 I\ud834\udd65\u0307", "i\u0307 j\u0307 \u012f\u0307 i\u0323\u0307 x\u0307", "Ì Í Ĩ I\u0300 J\u0301 \u012e\u0303 I\u0323\u0300 IJ", "straße ﬁ ΣΑΣ", ""];

	for (const l of [undefined, "en", "tr", "tr-TR", "az", "lt", "de", ["az", "en"], [], "az-Latn-u-ca-gregory", "x", null])
		for (const s of texts)
			out.push(String(l) + ": " + attempt(() => code(s.toLocaleUpperCase(l))) + " " + attempt(() => code(s.toLocaleLowerCase(l))));

	const self = [1234.5]; self.push(self, 2);
	const usd = { style: "currency", currency: "USD" };

	for (const l of [undefined, "de", "ar-EG", "hi"])
		out.push([1234.5, null, undefined, "a", [5678.9, 1e6], new Date(0)].toLocaleString(l, { timeZone: "UTC" }), [1234.5, 6].toLocaleString(l, usd), self.toLocaleString(l), [].toLocaleString(l), new Float64Array([1234.5, -0.25]).toLocaleString(l), new Float64Array([1234.5]).toLocaleString(l, usd),
			123456789012345678901234567890n.toLocaleString(l), (-5n).toLocaleString(l, usd), Object(7n).toLocaleString(l), (1234.5).toLocaleString(l, { maximumFractionDigits: 0 }), new Number(-1234567.891).toLocaleString(l));

	out.push(attempt(() => Number.prototype.toLocaleString.call("5")), attempt(() => BigInt.prototype.toLocaleString.call(5)), attempt(() => String.prototype.toLocaleUpperCase.call(null)), Array.prototype.toLocaleString.call({ length: 2, 0: 1e6, 1: 5 }, "de"));
	return out.join("\n");
})()
