// The type check of a folder with the package `typescript`, in any engine. ts: the compiler; readFile(path): a text or undefined, "/lib/lib.es5.d.ts" for the files of the compiler and
// "/main.ts" for those of the folder; config: the text of a tsconfig.json, of which only compilerOptions count. The result is a function that checks: it gets the names of the files
// that are new, changed or gone since the last time, a line each, keeps the rest, and gives what tsc says, a line for each message.
(function (ts, readFile, config) {
	const files = new Set(), versions = new Map(), parsed = new Map(); let builder;
	const read = ts.parseConfigFileTextToJson('/tsconfig.json', config), converted = ts.convertCompilerOptionsFromJson((read.config || {}).compilerOptions, '/');
	const settings = Object.assign(converted.options, { noEmit: true }), wrong = [read.error, ...converted.errors].filter(Boolean);
	const exists = path => path.startsWith('/lib/') ? parsed.has(path) || readFile(path) !== undefined : files.has(path);
	const host = {
		getSourceFile(path, languageVersion) {
			let file = parsed.get(path); if (file) return file;
			const text = exists(path) ? readFile(path) : undefined; if (text === undefined) return undefined;
			file = ts.createSourceFile(path, text, languageVersion); file.version = String(versions.get(path) || 0); parsed.set(path, file); return file;
		},
		getDefaultLibFileName: o => '/lib/' + ts.getDefaultLibFileName(o), getDefaultLibLocation: () => '/lib', writeFile() { }, getCurrentDirectory: () => '/', getDirectories: () => [],
		getCanonicalFileName: x => x, useCaseSensitiveFileNames: () => true, getNewLine: () => '\n', fileExists: exists, readFile: path => exists(path) ? readFile(path) : undefined,
	};
	return function (changed) {
		for (const name of changed.split('\n')) {
			const path = '/' + name; versions.set(path, (versions.get(path) || 0) + 1); parsed.delete(path);
			if (readFile(path) === undefined) files.delete(path); else files.add(path);
		}
		builder = ts.createSemanticDiagnosticsBuilderProgram([...files].filter(x => /\.[cm]?ts$/.test(x)), settings, host, builder);
		const all = [...wrong, ...builder.getOptionsDiagnostics(), ...builder.getSyntacticDiagnostics(), ...builder.getGlobalDiagnostics(), ...builder.getSemanticDiagnostics()];
		return ts.sortAndDeduplicateDiagnostics(all).map(d => {
			const at = d.file && ts.getLineAndCharacterOfPosition(d.file, d.start);
			return (d.file ? d.file.fileName.slice(1) + '(' + (at.line + 1) + ',' + (at.character + 1) + '): ' : '') + ts.DiagnosticCategory[d.category].toLowerCase() + ' TS' + d.code + ': ' + ts.flattenDiagnosticMessageText(d.messageText, '\n');
		}).join('\n');
	};
})
