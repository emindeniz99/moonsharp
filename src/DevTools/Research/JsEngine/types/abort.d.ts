// As on the web, but for its events: a listener is a function.

interface AbortSignal {
	readonly aborted: boolean;
	readonly reason: any;
	onabort: ((event: { type: "abort"; target: AbortSignal }) => void) | null;
	throwIfAborted(): void;
	addEventListener(type: "abort", listener: (event: { type: "abort"; target: AbortSignal }) => void): void;
	removeEventListener(type: "abort", listener: (event: { type: "abort"; target: AbortSignal }) => void): void;
}
declare var AbortSignal: { prototype: AbortSignal; abort(reason?: any): AbortSignal; timeout(ms: number): AbortSignal; any(signals: Iterable<AbortSignal>): AbortSignal };

interface AbortController {
	readonly signal: AbortSignal;
	abort(reason?: any): void;
}
declare var AbortController: { prototype: AbortController; new(): AbortController };
