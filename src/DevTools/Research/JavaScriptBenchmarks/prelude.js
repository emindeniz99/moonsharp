// What the programs expect of a shell, for every engine the same. The host gives print(text), clock() in ms and readText(path).
var self = globalThis, performance = { now: clock, mark: name => ({ name }), measure() { }, timeOrigin: 0 }, top = {}, read = readText, alert = x => { throw new Error('alert: ' + x); };
var console = { said: 0, log() { this.said++; }, warn() { }, error() { }, info() { }, debug() { }, trace() { }, assert(ok, ...x) { if (!ok) throw new Error('assert: ' + x.join(' ')); } };
// Without a clock: what waits runs after what promises have waiting.
var setTimeout = (f, ms, ...x) => { Promise.resolve().then(() => f(...x)); return 1; }, clearTimeout = () => { }, setInterval = () => 1, clearInterval = () => { };
var queueMicrotask = f => { Promise.resolve().then(f); };
var JetStream = { isInBrowser: false, isD8: false, preload: {}, resources: {}, getString: async path => readText(path), getBinary: async path => { const hex = readText(path + '.hex'), all = new Int8Array(hex.length / 2); for (let k = 0; k < all.length; k++) all[k] = parseInt(hex.substr(2 * k, 2), 16); return all; } };
{ // the numbers of both suites
	const first = 49734321; let seed = first;
	Math.random = () => {
		seed = ((seed + 0x7ed55d16) + (seed << 12)) & 0xffffffff; seed = ((seed ^ 0xc761c23c) ^ (seed >>> 19)) & 0xffffffff; seed = ((seed + 0x165667b1) + (seed << 5)) & 0xffffffff;
		seed = ((seed + 0xd3a2646c) ^ (seed << 9)) & 0xffffffff; seed = ((seed + 0xfd7046c5) + (seed << 3)) & 0xffffffff; seed = ((seed ^ 0xb55a4f09) ^ (seed >>> 16)) & 0xffffffff;
		return (seed >>> 0) / 0x100000000;
	};
	Math.random.__resetSeed = () => { seed = first; };
}
