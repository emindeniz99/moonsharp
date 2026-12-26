// 40,000 random URLs from pieces, with a base and with setters: check.sh compares what this prints with Node.
(() => {
	let seed = 777;
	const random = n => (seed = Math.imul(seed, 1103515245) + 12345 >>> 0) % 65536 % n, lines = [];
	const pieces = ["http:", "https:", "file:", "ws:", "foo:", "mailto:", "blob:", "//", "/", "\\", "?", "#", "@", ":", "a", "b.c", "example.com", "..", ".", "%2e", "%41", "%zz", "[::1]", "[1:2::ffff:1.2.3.4]",
		"1.2.3.4", "0x7f.1", "256", "80", "443", "65536", " ", "\t", "\n", "é", "日本", "C:", "C|", "'", "\"", "<", "^", "`", "{", "|", "~", "\u{1F600}", "\uD800", "=", "&", "+", "localhost", "user:pw@", "%",
		"%C3%A9", "%FF", "-", "_", "ß", "\u00AD", "\u200B", "!", "$", "*", ",", ";", "(", "[", "]", "\x7F", "\x01"];
	const starts = ["http://", "https://a.b/c/d?e#f", "file:///", "foo://h/", "foo:/", "http:", "file:"], bases = [undefined, undefined, "http://u:p@h.x:81/p/q?r#s", "file:///C:/x/y", "foo://b/c/d", "foo:/a/b", "mailto:x", "file://srv/a"];
	const keys = ["protocol", "username", "password", "host", "hostname", "port", "pathname", "search", "hash"];
	const show = u => [u.href, u.origin, ...keys.map(key => u[key]), u.searchParams.toString()].join(" | ");

	function make(most) {
		let s = "";

		for (let k = random(most) + 1; k > 0; k--)
			s += pieces[random(pieces.length)];

		return s;
	}

	for (let k = 0; k < 40000; k++) {
		const s = random(3) ? starts[random(7)] + make(5) : make(6), base = bases[random(8)];
		let out;

		try {
			const u = new URL(s, base);
			out = show(u);

			if (random(2)) {
				const key = keys[random(9)], v = make(3);
				u[key] = v;
				out += " | " + key + " = " + v + " -> " + show(u);
			}
		} catch (e) {
			out = e.name;
		}

		lines.push(JSON.stringify([s, base, out]));
	}

	return lines.join("\n");
})()
