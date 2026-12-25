// What the parts of the module Web have, for code editors and tsc: beside engine.d.ts, in place of "DOM" in the lib of tsconfig.json. A game has the parts that it adds, so delete what it does not.

// ---- dom-exception.js, events.js ----

interface DOMException extends Error {
	readonly code: number;
	readonly [Symbol.toStringTag]: string;
}
declare var DOMException: { new(message?: string, name?: string): DOMException; readonly prototype: DOMException; readonly ABORT_ERR: 20; readonly DATA_CLONE_ERR: 25; readonly SYNTAX_ERR: 12; readonly TIMEOUT_ERR: 23 };

interface EventInit { bubbles?: boolean; cancelable?: boolean; composed?: boolean }
interface Event {
	readonly type: string;
	readonly target: EventTarget | null;
	readonly srcElement: EventTarget | null;
	readonly currentTarget: EventTarget | null;
	readonly eventPhase: number;
	readonly bubbles: boolean;
	readonly cancelable: boolean;
	readonly composed: boolean;
	readonly defaultPrevented: boolean;
	readonly isTrusted: boolean;
	readonly timeStamp: number;
	cancelBubble: boolean;
	returnValue: boolean;
	composedPath(): EventTarget[];
	stopPropagation(): void;
	stopImmediatePropagation(): void;
	preventDefault(): void;
	initEvent(type: string, bubbles?: boolean, cancelable?: boolean): void;
	readonly NONE: 0;
	readonly CAPTURING_PHASE: 1;
	readonly AT_TARGET: 2;
	readonly BUBBLING_PHASE: 3;
}
declare var Event: { new(type: string, init?: EventInit): Event; readonly prototype: Event; readonly NONE: 0; readonly CAPTURING_PHASE: 1; readonly AT_TARGET: 2; readonly BUBBLING_PHASE: 3 };

interface CustomEventInit<T = any> extends EventInit { detail?: T }
interface CustomEvent<T = any> extends Event {
	readonly detail: T;
	initCustomEvent(type: string, bubbles?: boolean, cancelable?: boolean, detail?: T): void;
}
declare var CustomEvent: { new <T>(type: string, init?: CustomEventInit<T>): CustomEvent<T>; readonly prototype: CustomEvent };

type EventListener = (event: Event) => void;
interface EventListenerObject { handleEvent(event: Event): void }
type EventListenerOrEventListenerObject = EventListener | EventListenerObject;
interface EventListenerOptions { capture?: boolean }
interface AddEventListenerOptions extends EventListenerOptions { once?: boolean; passive?: boolean; signal?: AbortSignal }
interface EventTarget {
	addEventListener(type: string, callback: EventListenerOrEventListenerObject | null, options?: AddEventListenerOptions | boolean): void;
	removeEventListener(type: string, callback: EventListenerOrEventListenerObject | null, options?: EventListenerOptions | boolean): void;
	dispatchEvent(event: Event): boolean;
}
declare var EventTarget: { new(): EventTarget; readonly prototype: EventTarget };

interface AbortSignal extends EventTarget {
	readonly aborted: boolean;
	readonly reason: any;
	onabort: ((this: AbortSignal, event: Event) => any) | null;
	throwIfAborted(): void;
}
declare var AbortSignal: { readonly prototype: AbortSignal; abort(reason?: any): AbortSignal; timeout(milliseconds: number): AbortSignal; any(signals: Iterable<AbortSignal>): AbortSignal };
interface AbortController {
	readonly signal: AbortSignal;
	abort(reason?: any): void;
}
declare var AbortController: { new(): AbortController; readonly prototype: AbortController };

// ---- url.js ----

interface URL {
	href: string;
	readonly origin: string;
	protocol: string;
	username: string;
	password: string;
	host: string;
	hostname: string;
	port: string;
	pathname: string;
	search: string;
	readonly searchParams: URLSearchParams;
	hash: string;
	toString(): string;
	toJSON(): string;
}
declare var URL: { new(url: string | URL, base?: string | URL): URL; readonly prototype: URL; canParse(url: string | URL, base?: string | URL): boolean; parse(url: string | URL, base?: string | URL): URL | null };

interface URLSearchParams {
	readonly size: number;
	append(name: string, value: string): void;
	delete(name: string, value?: string): void;
	get(name: string): string | null;
	getAll(name: string): string[];
	has(name: string, value?: string): boolean;
	set(name: string, value: string): void;
	sort(): void;
	toString(): string;
	forEach(callback: (value: string, name: string, parent: URLSearchParams) => void, that?: any): void;
	keys(): IterableIterator<string>;
	values(): IterableIterator<string>;
	entries(): IterableIterator<[string, string]>;
	[Symbol.iterator](): IterableIterator<[string, string]>;
}
declare var URLSearchParams: { new(init?: Iterable<readonly [string, string]> | Record<string, string> | string | URLSearchParams): URLSearchParams; readonly prototype: URLSearchParams };

// ---- base64.js, encoding.js, structured-clone.js, performance.js, crypto.js ----

declare function atob(text: string): string;
declare function btoa(text: string): string;

type BufferSource = ArrayBufferView | ArrayBuffer;
interface TextEncoder {
	readonly encoding: "utf-8";
	encode(text?: string): Uint8Array<ArrayBuffer>;
	encodeInto(text: string, bytes: Uint8Array): { read: number; written: number };
}
declare var TextEncoder: { new(): TextEncoder; readonly prototype: TextEncoder };

interface TextDecoderOptions { fatal?: boolean; ignoreBOM?: boolean }
interface TextDecoder {
	readonly encoding: "utf-8" | "utf-16le" | "utf-16be" | "windows-1252";
	readonly fatal: boolean;
	readonly ignoreBOM: boolean;
	decode(bytes?: BufferSource, options?: { stream?: boolean }): string;
}
declare var TextDecoder: { /** utf-8, utf-16le, utf-16be or windows-1252 (latin1), and their other names */ new(label?: string, options?: TextDecoderOptions): TextDecoder; readonly prototype: TextDecoder };

declare function structuredClone<T>(value: T, options?: { transfer?: Iterable<ArrayBuffer> }): T;

interface Performance {
	readonly timeOrigin: number;
	now(): number;
	toJSON(): { timeOrigin: number };
}
declare var performance: Performance;

interface Crypto {
	getRandomValues<T extends ArrayBufferView>(array: T): T;
	randomUUID(): `${string}-${string}-${string}-${string}-${string}`;
}
declare var crypto: Crypto;

// ---- fetch.js ----

interface Blob {
	readonly size: number;
	readonly type: string;
	slice(start?: number, end?: number, type?: string): Blob;
	text(): Promise<string>;
	bytes(): Promise<Uint8Array<ArrayBuffer>>;
	arrayBuffer(): Promise<ArrayBuffer>;
}
type BlobPart = BufferSource | Blob | string;
interface BlobPropertyBag { type?: string; endings?: "transparent" | "native" }
declare var Blob: { new(parts?: Iterable<BlobPart>, options?: BlobPropertyBag): Blob; readonly prototype: Blob };

interface File extends Blob {
	readonly name: string;
	readonly lastModified: number;
	readonly webkitRelativePath: string;
}
declare var File: { new(parts: Iterable<BlobPart>, name: string, options?: BlobPropertyBag & { lastModified?: number }): File; readonly prototype: File };

type FormDataEntryValue = File | string;
interface FormData {
	append(name: string, value: string): void;
	append(name: string, value: Blob, fileName?: string): void;
	set(name: string, value: string): void;
	set(name: string, value: Blob, fileName?: string): void;
	delete(name: string): void;
	get(name: string): FormDataEntryValue | null;
	getAll(name: string): FormDataEntryValue[];
	has(name: string): boolean;
	forEach(callback: (value: FormDataEntryValue, name: string, parent: FormData) => void, that?: any): void;
	keys(): IterableIterator<string>;
	values(): IterableIterator<FormDataEntryValue>;
	entries(): IterableIterator<[string, FormDataEntryValue]>;
	[Symbol.iterator](): IterableIterator<[string, FormDataEntryValue]>;
}
declare var FormData: { new(): FormData; readonly prototype: FormData };

type HeadersInit = Iterable<readonly [string, string]> | Record<string, string> | Headers;
interface Headers {
	append(name: string, value: string): void;
	delete(name: string): void;
	get(name: string): string | null;
	getSetCookie(): string[];
	has(name: string): boolean;
	set(name: string, value: string): void;
	forEach(callback: (value: string, name: string, parent: Headers) => void, that?: any): void;
	keys(): IterableIterator<string>;
	values(): IterableIterator<string>;
	entries(): IterableIterator<[string, string]>;
	[Symbol.iterator](): IterableIterator<[string, string]>;
}
declare var Headers: { new(init?: HeadersInit): Headers; readonly prototype: Headers };

/** A body comes whole. There is no response.body and no stream. */
interface Body {
	readonly bodyUsed: boolean;
	text(): Promise<string>;
	json(): Promise<any>;
	blob(): Promise<Blob>;
	formData(): Promise<FormData>;
	bytes(): Promise<Uint8Array<ArrayBuffer>>;
	arrayBuffer(): Promise<ArrayBuffer>;
}
type BodyInit = BufferSource | Blob | FormData | URLSearchParams | string;
type RequestInfo = Request | string;
type RequestMode = "cors" | "navigate" | "no-cors" | "same-origin";
type RequestCredentials = "include" | "omit" | "same-origin";
type RequestCache = "default" | "force-cache" | "no-cache" | "no-store" | "only-if-cached" | "reload";
type RequestRedirect = "error" | "follow" | "manual";
/** The game's own code gets the method, the address, the headers, the body, redirect and signal. The rest can only be read again. */
interface RequestInit {
	method?: string;
	headers?: HeadersInit;
	body?: BodyInit | null;
	signal?: AbortSignal | null;
	redirect?: RequestRedirect;
	mode?: RequestMode;
	credentials?: RequestCredentials;
	cache?: RequestCache;
	integrity?: string;
	keepalive?: boolean;
	referrer?: string;
	referrerPolicy?: string;
	duplex?: "half";
	window?: null;
}
interface Request extends Body {
	readonly method: string;
	readonly url: string;
	readonly headers: Headers;
	readonly signal: AbortSignal;
	readonly redirect: RequestRedirect;
	readonly mode: RequestMode;
	readonly credentials: RequestCredentials;
	readonly cache: RequestCache;
	readonly integrity: string;
	readonly keepalive: boolean;
	readonly referrer: string;
	readonly referrerPolicy: string;
	readonly destination: string;
	readonly duplex: "half";
	readonly isReloadNavigation: boolean;
	readonly isHistoryNavigation: boolean;
	clone(): Request;
}
declare var Request: { new(input: RequestInfo | URL, init?: RequestInit): Request; readonly prototype: Request };

interface ResponseInit { status?: number; statusText?: string; headers?: HeadersInit }
type ResponseType = "basic" | "cors" | "default" | "error" | "opaque" | "opaqueredirect";
interface Response extends Body {
	readonly type: ResponseType;
	readonly url: string;
	readonly redirected: boolean;
	readonly status: number;
	readonly ok: boolean;
	readonly statusText: string;
	readonly headers: Headers;
	clone(): Response;
}
declare var Response: { new(body?: BodyInit | null, init?: ResponseInit): Response; readonly prototype: Response; error(): Response; redirect(url: string | URL, status?: number): Response; json(data: any, init?: ResponseInit): Response };

declare function fetch(input: RequestInfo | URL, init?: RequestInit): Promise<Response>;

// ---- websocket.js ----

interface MessageEventInit<T = any> extends EventInit { data?: T; origin?: string; lastEventId?: string }
interface MessageEvent<T = any> extends Event {
	readonly data: T;
	readonly origin: string;
	readonly lastEventId: string;
	readonly source: null;
	readonly ports: readonly never[];
}
declare var MessageEvent: { new <T>(type: string, init?: MessageEventInit<T>): MessageEvent<T>; readonly prototype: MessageEvent };

interface CloseEventInit extends EventInit { wasClean?: boolean; code?: number; reason?: string }
interface CloseEvent extends Event {
	readonly wasClean: boolean;
	readonly code: number;
	readonly reason: string;
}
declare var CloseEvent: { new(type: string, init?: CloseEventInit): CloseEvent; readonly prototype: CloseEvent };

type BinaryType = "arraybuffer" | "blob";
interface WebSocketEventMap { open: Event; message: MessageEvent; error: Event; close: CloseEvent }
interface WebSocket extends EventTarget {
	readonly url: string;
	readonly readyState: number;
	readonly bufferedAmount: number;
	readonly extensions: string;
	readonly protocol: string;
	binaryType: BinaryType;
	onopen: ((this: WebSocket, event: Event) => any) | null;
	onmessage: ((this: WebSocket, event: MessageEvent) => any) | null;
	onerror: ((this: WebSocket, event: Event) => any) | null;
	onclose: ((this: WebSocket, event: CloseEvent) => any) | null;
	send(data: string | BufferSource | Blob): void;
	close(code?: number, reason?: string): void;
	addEventListener<K extends keyof WebSocketEventMap>(type: K, callback: (this: WebSocket, event: WebSocketEventMap[K]) => any, options?: AddEventListenerOptions | boolean): void;
	addEventListener(type: string, callback: EventListenerOrEventListenerObject | null, options?: AddEventListenerOptions | boolean): void;
	readonly CONNECTING: 0;
	readonly OPEN: 1;
	readonly CLOSING: 2;
	readonly CLOSED: 3;
}
declare var WebSocket: { new(url: string | URL, protocols?: string | string[]): WebSocket; readonly prototype: WebSocket; readonly CONNECTING: 0; readonly OPEN: 1; readonly CLOSING: 2; readonly CLOSED: 3 };
