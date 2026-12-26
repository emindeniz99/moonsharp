// The type check of a folder with the package `typescript`, in any engine. ts: the compiler; readFile(path): a text or undefined, "/lib/lib.es5.d.ts" for the files of the compiler and
// "/main.ts" for those of the folder; config: the text of a tsconfig.json, of which only compilerOptions count. The result is a function that checks: it gets the names of the files
// that are new, changed or gone since the last time, a line each, keeps the rest, and gives what tsc says, a line for each message. parsed: the files of the compiler that another one read.
// isStopped(): the check is not wanted any more; it then gives undefined, and the next one goes on with what is done.
(function (ts, readFile, config, parsed = new Map(), isStopped = () => false) {
	const files = new Set(), versions = new Map(); let builder;
	const read = ts.parseConfigFileTextToJson('/tsconfig.json', config), converted = ts.convertCompilerOptionsFromJson((read.config || {}).compilerOptions, '/');
	const settings = Object.assign(converted.options, { noEmit: true }), wrong = [read.error, ...converted.errors].filter(Boolean);
	const exists = path => path.startsWith('/lib/') ? parsed.has(path) || readFile(path) !== undefined : files.has(path) || /\/node_modules\/|\.json$/.test(path) && readFile(path) !== undefined;
	const token = { isCancellationRequested: isStopped, throwIfCancellationRequested() { if (isStopped()) throw new ts.OperationCanceledException(); } };
	const host = {
		getSourceFile(path, languageVersion) {
			token.throwIfCancellationRequested();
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
		let all;
		try {
			builder = ts.createSemanticDiagnosticsBuilderProgram([...files].filter(x => /\.([cm]?ts|tsx)$/.test(x)), settings, host, builder);
			all = [...wrong, ...builder.getOptionsDiagnostics(token), ...builder.getSyntacticDiagnostics(undefined, token), ...builder.getGlobalDiagnostics(token), ...builder.getSemanticDiagnostics(undefined, token)];
		} catch (e) {
			if (e instanceof ts.OperationCanceledException) return undefined; throw e;
		}
		return ts.sortAndDeduplicateDiagnostics(all).map(d => {
			const at = d.file && ts.getLineAndCharacterOfPosition(d.file, d.start);
			return (d.file ? d.file.fileName.slice(1) + '(' + (at.line + 1) + ',' + (at.character + 1) + '): ' : '') + ts.DiagnosticCategory[d.category].toLowerCase() + ' TS' + d.code + ': ' + ts.flattenDiagnosticMessageText(d.messageText, '\n');
		}).join('\n');
	};
})
