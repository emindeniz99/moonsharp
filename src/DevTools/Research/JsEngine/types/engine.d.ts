// What the engine has besides the language's own library, which tsconfig.json names. There is no DOM and nothing of Node.

interface Console {
	debug(...data: unknown[]): void;
	log(...data: unknown[]): void;
	info(...data: unknown[]): void;
	warn(...data: unknown[]): void;
	error(...data: unknown[]): void;
	trace(...data: unknown[]): void;
	assert(condition?: unknown, ...data: unknown[]): void;
	count(label?: string): void;
	countReset(label?: string): void;
	time(label?: string): void;
	timeEnd(label?: string): void;
	timeLog(label?: string, ...data: unknown[]): void;
	group(...data: unknown[]): void;
	groupCollapsed(...data: unknown[]): void;
	groupEnd(): void;
	dir(item?: unknown, options?: { depth?: number | null }): void;
	table(data?: unknown, columns?: readonly string[]): void;
}
declare var console: Console;

declare function queueMicrotask(callback: () => void): void;

interface ErrorConstructor {
	/** At most how many calls `stack` shows: 10, up to 100. */
	stackTraceLimit: number;
	captureStackTrace(target: object, from?: Function): void;
}

interface RegExpConstructor {
	/** The text with a \ before each character that a pattern reads as something else. */
	escape(text: string): string;
}

interface ImportMeta {
	/** The name that the host gave this module. */
	readonly url: string;
}
