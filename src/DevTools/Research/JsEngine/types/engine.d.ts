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

// In place of "ES2020.BigInt", which brings Intl. Only there if the host calls Library.BigInts.Install, and the arrays with Library.Buffers.Install too.
interface BigInt {
	toString(radix?: number): string;
	toLocaleString(): string;
	valueOf(): bigint;
	readonly [Symbol.toStringTag]: "BigInt";
}
interface BigIntConstructor {
	(value: bigint | boolean | number | string): bigint;
	readonly prototype: BigInt;
	asIntN(bits: number, value: bigint): bigint;
	asUintN(bits: number, value: bigint): bigint;
}
declare var BigInt: BigIntConstructor;
// at, findLast, findLastIndex, toReversed, toSorted and with are in "ES2022.Array" and "ES2023.Array".
interface BigInt64Array<TArrayBuffer extends ArrayBufferLike = ArrayBufferLike> {
	readonly BYTES_PER_ELEMENT: number;
	readonly buffer: TArrayBuffer;
	readonly byteLength: number;
	readonly byteOffset: number;
	readonly length: number;
	readonly [Symbol.toStringTag]: "BigInt64Array";
	[index: number]: bigint;
	[Symbol.iterator](): ArrayIterator<bigint>;
	copyWithin(target: number, start: number, end?: number): this;
	entries(): ArrayIterator<[number, bigint]>;
	every(predicate: (value: bigint, index: number, array: BigInt64Array<TArrayBuffer>) => boolean, thisArg?: any): boolean;
	fill(value: bigint, start?: number, end?: number): this;
	filter(predicate: (value: bigint, index: number, array: BigInt64Array<TArrayBuffer>) => any, thisArg?: any): BigInt64Array<ArrayBuffer>;
	find(predicate: (value: bigint, index: number, array: BigInt64Array<TArrayBuffer>) => boolean, thisArg?: any): bigint | undefined;
	findIndex(predicate: (value: bigint, index: number, array: BigInt64Array<TArrayBuffer>) => boolean, thisArg?: any): number;
	forEach(callback: (value: bigint, index: number, array: BigInt64Array<TArrayBuffer>) => void, thisArg?: any): void;
	includes(searchElement: bigint, fromIndex?: number): boolean;
	indexOf(searchElement: bigint, fromIndex?: number): number;
	join(separator?: string): string;
	keys(): ArrayIterator<number>;
	lastIndexOf(searchElement: bigint, fromIndex?: number): number;
	map(callback: (value: bigint, index: number, array: BigInt64Array<TArrayBuffer>) => bigint, thisArg?: any): BigInt64Array<ArrayBuffer>;
	reduce(callback: (previous: bigint, value: bigint, index: number, array: BigInt64Array<TArrayBuffer>) => bigint): bigint;
	reduce<U>(callback: (previous: U, value: bigint, index: number, array: BigInt64Array<TArrayBuffer>) => U, initial: U): U;
	reduceRight(callback: (previous: bigint, value: bigint, index: number, array: BigInt64Array<TArrayBuffer>) => bigint): bigint;
	reduceRight<U>(callback: (previous: U, value: bigint, index: number, array: BigInt64Array<TArrayBuffer>) => U, initial: U): U;
	reverse(): this;
	set(array: ArrayLike<bigint>, offset?: number): void;
	slice(start?: number, end?: number): BigInt64Array<ArrayBuffer>;
	some(predicate: (value: bigint, index: number, array: BigInt64Array<TArrayBuffer>) => boolean, thisArg?: any): boolean;
	sort(compare?: (a: bigint, b: bigint) => number | bigint): this;
	subarray(begin?: number, end?: number): BigInt64Array<TArrayBuffer>;
	toLocaleString(): string;
	toString(): string;
	valueOf(): BigInt64Array<TArrayBuffer>;
	values(): ArrayIterator<bigint>;
}
interface BigInt64ArrayConstructor {
	readonly prototype: BigInt64Array;
	readonly BYTES_PER_ELEMENT: number;
	new (length?: number): BigInt64Array<ArrayBuffer>;
	new (array: ArrayLike<bigint> | Iterable<bigint>): BigInt64Array<ArrayBuffer>;
	new <TArrayBuffer extends ArrayBufferLike = ArrayBuffer>(buffer: TArrayBuffer, byteOffset?: number, length?: number): BigInt64Array<TArrayBuffer>;
	of(...items: bigint[]): BigInt64Array<ArrayBuffer>;
	from(source: ArrayLike<bigint> | Iterable<bigint>): BigInt64Array<ArrayBuffer>;
	from<T>(source: ArrayLike<T> | Iterable<T>, map: (value: T, index: number) => bigint, thisArg?: any): BigInt64Array<ArrayBuffer>;
}
declare var BigInt64Array: BigInt64ArrayConstructor;
interface BigUint64Array<TArrayBuffer extends ArrayBufferLike = ArrayBufferLike> {
	readonly BYTES_PER_ELEMENT: number;
	readonly buffer: TArrayBuffer;
	readonly byteLength: number;
	readonly byteOffset: number;
	readonly length: number;
	readonly [Symbol.toStringTag]: "BigUint64Array";
	[index: number]: bigint;
	[Symbol.iterator](): ArrayIterator<bigint>;
	copyWithin(target: number, start: number, end?: number): this;
	entries(): ArrayIterator<[number, bigint]>;
	every(predicate: (value: bigint, index: number, array: BigUint64Array<TArrayBuffer>) => boolean, thisArg?: any): boolean;
	fill(value: bigint, start?: number, end?: number): this;
	filter(predicate: (value: bigint, index: number, array: BigUint64Array<TArrayBuffer>) => any, thisArg?: any): BigUint64Array<ArrayBuffer>;
	find(predicate: (value: bigint, index: number, array: BigUint64Array<TArrayBuffer>) => boolean, thisArg?: any): bigint | undefined;
	findIndex(predicate: (value: bigint, index: number, array: BigUint64Array<TArrayBuffer>) => boolean, thisArg?: any): number;
	forEach(callback: (value: bigint, index: number, array: BigUint64Array<TArrayBuffer>) => void, thisArg?: any): void;
	includes(searchElement: bigint, fromIndex?: number): boolean;
	indexOf(searchElement: bigint, fromIndex?: number): number;
	join(separator?: string): string;
	keys(): ArrayIterator<number>;
	lastIndexOf(searchElement: bigint, fromIndex?: number): number;
	map(callback: (value: bigint, index: number, array: BigUint64Array<TArrayBuffer>) => bigint, thisArg?: any): BigUint64Array<ArrayBuffer>;
	reduce(callback: (previous: bigint, value: bigint, index: number, array: BigUint64Array<TArrayBuffer>) => bigint): bigint;
	reduce<U>(callback: (previous: U, value: bigint, index: number, array: BigUint64Array<TArrayBuffer>) => U, initial: U): U;
	reduceRight(callback: (previous: bigint, value: bigint, index: number, array: BigUint64Array<TArrayBuffer>) => bigint): bigint;
	reduceRight<U>(callback: (previous: U, value: bigint, index: number, array: BigUint64Array<TArrayBuffer>) => U, initial: U): U;
	reverse(): this;
	set(array: ArrayLike<bigint>, offset?: number): void;
	slice(start?: number, end?: number): BigUint64Array<ArrayBuffer>;
	some(predicate: (value: bigint, index: number, array: BigUint64Array<TArrayBuffer>) => boolean, thisArg?: any): boolean;
	sort(compare?: (a: bigint, b: bigint) => number | bigint): this;
	subarray(begin?: number, end?: number): BigUint64Array<TArrayBuffer>;
	toLocaleString(): string;
	toString(): string;
	valueOf(): BigUint64Array<TArrayBuffer>;
	values(): ArrayIterator<bigint>;
}
interface BigUint64ArrayConstructor {
	readonly prototype: BigUint64Array;
	readonly BYTES_PER_ELEMENT: number;
	new (length?: number): BigUint64Array<ArrayBuffer>;
	new (array: ArrayLike<bigint> | Iterable<bigint>): BigUint64Array<ArrayBuffer>;
	new <TArrayBuffer extends ArrayBufferLike = ArrayBuffer>(buffer: TArrayBuffer, byteOffset?: number, length?: number): BigUint64Array<TArrayBuffer>;
	of(...items: bigint[]): BigUint64Array<ArrayBuffer>;
	from(source: ArrayLike<bigint> | Iterable<bigint>): BigUint64Array<ArrayBuffer>;
	from<T>(source: ArrayLike<T> | Iterable<T>, map: (value: T, index: number) => bigint, thisArg?: any): BigUint64Array<ArrayBuffer>;
}
declare var BigUint64Array: BigUint64ArrayConstructor;
interface DataView {
	getBigInt64(byteOffset: number, littleEndian?: boolean): bigint;
	getBigUint64(byteOffset: number, littleEndian?: boolean): bigint;
	setBigInt64(byteOffset: number, value: bigint, littleEndian?: boolean): void;
	setBigUint64(byteOffset: number, value: bigint, littleEndian?: boolean): void;
}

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
