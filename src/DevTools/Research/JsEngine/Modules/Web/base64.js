// atob and btoa, by https://html.spec.whatwg.org/multipage/webappapis.html#atob
// JsPackage.Global("atob btoa", () => text)
// The work is that of Uint8Array.fromBase64 and toBase64, 3 to 10 times as fast as a loop here: it needs JsLibrary.TypedArrays. With DOMException its errors are of that class.

const fail = message => typeof DOMException === "function" ? new DOMException(message, "InvalidCharacterError") : Object.assign(new Error(message), { name: "InvalidCharacterError" });

function need(given, what) {
	if (given < 1)
		throw new TypeError(what + ": 1 argument required, but only 0 present");
}

export function atob(data) {
	need(arguments.length, "atob");
	let bytes, text = "";

	try {
		bytes = Uint8Array.fromBase64(`${data}`);
	} catch (e) {
		if (!(e instanceof SyntaxError))
			throw e;

		throw fail("The string to be decoded is not correctly encoded.");
	}

	for (let k = 0; k < bytes.length; k += 4096)
		text += String.fromCharCode.apply(null, bytes.subarray(k, k + 4096));

	return text;
}

export function btoa(data) {
	need(arguments.length, "btoa");
	data = `${data}`;
	const count = data.length, bytes = new Uint8Array(count);

	for (let k = 0; k < count; k++) {
		const c = data.charCodeAt(k);

		if (c > 255)
			throw fail("The string to be encoded contains characters outside of the Latin1 range.");

		bytes[k] = c;
	}

	return bytes.toBase64();
}
