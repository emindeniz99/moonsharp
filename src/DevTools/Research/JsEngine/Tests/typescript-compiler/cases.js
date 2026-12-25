// The test cases of TypeScript, each checked alone: makeCheck, ts, readFile and config are those of the host. A case is split at its lines "// @filename: x".
(function () {
	const parsed = new Map(), fresh = readFile;
	return function (path) {
		const texts = new Map(), text = fresh(path); let name = path.slice(path.lastIndexOf('/') + 1), lines = [];
		const end = () => { if (lines.some(x => x.trim())) texts.set('/' + name.replace(/^(\/|\.\/)+/, ''), lines.join('\n')); lines = []; };
		for (const line of text.split(/\r?\n/)) { const m = /^\/\/\s*@filename\s*:\s*(.*?)\s*$/i.exec(line); if (m) { end(); name = m[1]; } else lines.push(line); } end();
		const mine = new Map(parsed), check = makeCheck(ts, x => x.startsWith('/lib/') ? fresh(x) : texts.get(x), config(), mine); let said;
		try { said = check([...texts.keys()].map(x => x.slice(1)).join('\n')); } catch (e) { said = 'thrown: ' + e.name + ': ' + String(e.message).split('\n')[0]; }
		for (const [k, file] of mine) if (k.startsWith('/lib/')) parsed.set(k, file);
		return '=== ' + path.slice(path.lastIndexOf('/cases/') + 7) + '\n' + said;
	};
})()
