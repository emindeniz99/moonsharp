// What the Web Platform Tests need around them, for web-tests and for wpt.cjs: `shell` has text(path), report(text), and the name and the variant of the test. The global object is `self`.
globalThis.self = globalThis;
globalThis.location = { search: shell.variant, href: "http://web-platform.test/" + shell.test, origin: "http://web-platform.test", pathname: "/" + shell.test, protocol: "http:", toString() { return this.href; } };
globalThis.GLOBAL = { isWindow: () => false, isWorker: () => true, isShadowRealm: () => false };
globalThis.shellStart = () => {
	setup({ explicit_timeout: true });
	// A line for each test, the first one for the file: its status, 0 when it passes, the name and the message.
	const line = (status, name, message) => [status, name, message].map(s => `${s}`.replace(/[\t\n\r]/g, " ")).join("\t");
	add_completion_callback((tests, status) => shell.report([line(status.status, "(the file)", status.message), ...tests.map(t => line(t.status, t.name, t.message))].join("\n")));
};
globalThis.WebAssembly = { Memory: class { buffer = new SharedArrayBuffer(0); } }; // where /common/sab.js takes the class from
globalThis.MessageChannel = class { port1 = { postMessage(value, list) { list.forEach(buffer => buffer.transfer()); } }; }; // how the tests of encodeInto detach a buffer
globalThis.Blob = class Blob { }; // no part is one: the tests of structuredClone make some before the first test runs, and those that look at them fail
globalThis.File = class File extends Blob { };
globalThis.FormData = class FormData { append() { } }; // the same for those of fetch
globalThis.ReadableStream = class ReadableStream { };
globalThis.crossOriginIsolated = false; // so a SharedArrayBuffer cannot be cloned
