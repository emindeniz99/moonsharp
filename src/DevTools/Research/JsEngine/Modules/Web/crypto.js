// crypto.getRandomValues and randomUUID, by https://w3c.github.io/webcrypto/ . There is no crypto.subtle. JsWeb.Crypto(() => text), which adds the random bytes. Needs JsLibrary.TypedArrays.

const fail = (message, name) => typeof DOMException === "function" ? new DOMException(message, name) : Object.assign(new Error(message), { name });
const isWhole = /^(Big)?(Int|Uint)\d+(Clamped)?Array$/;
const typeOf = Object.getOwnPropertyDescriptor(Object.getPrototypeOf(Uint8Array.prototype), Symbol.toStringTag).get;

class Crypto {
	#isOne = true;

	getRandomValues(array) {
		this.#isOne;
		const type = typeOf.call(array);

		if (!ArrayBuffer.isView(array))
			throw new TypeError("getRandomValues: the argument is not a typed array");

		if (type === undefined || !isWhole.test(type))
			throw fail("The data provided to an operation does not have whole numbers for its elements", "TypeMismatchError");

		if (array.byteLength > 65536)
			throw fail(`getRandomValues: ${array.byteLength} bytes are more than 65536`, "QuotaExceededError");

		nativeRandom(array);
		return array;
	}

	randomUUID() {
		this.#isOne;
		const bytes = new Uint8Array(16);
		nativeRandom(bytes);
		bytes[6] = bytes[6] & 15 | 64;
		bytes[8] = bytes[8] & 63 | 128;
		return bytes.toHex().replace(/^(.{8})(.{4})(.{4})(.{4})/, "$1-$2-$3-$4-");
	}
}

for (const key of ["getRandomValues", "randomUUID"])
	Object.defineProperty(Crypto.prototype, key, { enumerable: true });

Object.defineProperty(Crypto.prototype, Symbol.toStringTag, { value: "Crypto", configurable: true });
export const crypto = new Crypto();
