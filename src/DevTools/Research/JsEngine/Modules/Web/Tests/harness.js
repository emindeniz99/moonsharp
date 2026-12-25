// What the Web Platform Tests need around them, for web-tests and for wpt.cjs: `shell` has text(path), report(json), and the name and the variant of the test. The global object is `self`.
globalThis.self = globalThis;
globalThis.location = { search: shell.variant, href: "http://web-platform.test/" + shell.test, origin: "http://web-platform.test", pathname: "/" + shell.test };
globalThis.GLOBAL = { isWindow: () => false, isWorker: () => true, isShadowRealm: () => false };
globalThis.shellStart = () => {
	setup({ explicit_timeout: true });
	add_completion_callback((tests, status) => shell.report(JSON.stringify({ status: status.status, message: status.message, tests: tests.map(t => [t.name, t.status, t.message]) })));
};
