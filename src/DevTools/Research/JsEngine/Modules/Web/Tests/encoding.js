// Random bytes and texts through TextEncoder, TextDecoder, atob and btoa: check.sh compares what this prints with Node, with the C# of the engine and without it.
(() => {
	let seed = 12345;
	const random = n => (seed = Math.imul(seed, 1103515245) + 12345 >>> 0) % 65536 % n, lines = [];
	const pieces = [0x41, 0x7F, 0x80, 0xBF, 0xC0, 0xC1, 0xC2, 0xDF, 0xE0, 0x9F, 0xA0, 0xED, 0xEF, 0xBB, 0xF0, 0x90, 0x8F, 0xF4, 0xF5, 0xFF, 0xE2, 0x82, 0xAC, 0xD8, 0xDC, 0x00];
	const codes = s => [...Array(s.length).keys()].map(k => s.charCodeAt(k).toString(16)).join(" ");
	let hash = 0;
	const add = s => { for (let k = 0; k < s.length; k++) hash = Math.imul(hash, 31) + s.charCodeAt(k) | 0; };

	for (let round = 0; round < 6000; round++) {
		const bytes = Uint8Array.from({ length: random(24) }, () => pieces[random(pieces.length)]), first = random(bytes.length + 1), second = first + random(bytes.length + 1 - first);
		const parts = [bytes.subarray(0, first), bytes.subarray(first, second), bytes.subarray(second)];

		for (const label of ["utf-8", "utf-16le", "utf-16be", "latin1"])
			for (const ignoreBOM of [false, true]) {
				const decoder = new TextDecoder(label, { ignoreBOM }), whole = decoder.decode(bytes), pieced = decoder.decode(parts[0], { stream: true }) + decoder.decode(parts[1], { stream: true }) + decoder.decode(parts[2]);
				let strict;

				try {
					strict = new TextDecoder(label, { fatal: true, ignoreBOM }).decode(bytes);
				} catch (e) {
					strict = e.name;
				}

				add(whole);
				add(pieced);
				add(strict);

				if (round < 60)
					lines.push(label + " " + codes(whole) + " | " + (whole === pieced) + " " + (strict === whole ? "" : strict));
			}

		const text = String.fromCharCode(...Array.from({ length: random(12) }, () => [random(128), random(2048), random(65536), 0xD800 + random(1024), 0xDC00 + random(1024)][random(5)]));
		const encoded = new TextEncoder().encode(text), room = new Uint8Array(random(20)), did = new TextEncoder().encodeInto(text, room);
		add(encoded.join());
		add(room.join() + did.read + "," + did.written);
		const latin = String.fromCharCode(...bytes);
		add(btoa(latin));
		add(atob(btoa(latin)) === latin ? "y" : "n");

		if (round < 60)
			lines.push(encoded.join(), room.join() + " " + did.read + " " + did.written, btoa(latin));

		if (round % 1000 === 999)
			lines.push("up to " + (round + 1) + ": " + hash);
	}

	return lines.join("\n");
})()
