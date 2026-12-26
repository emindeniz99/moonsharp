// What app.tsx uses of Preact or React. A game takes the types of the package.
export type Todo = { id: number, text: string, done: boolean };
export interface Library {
	useState<T>(first: T): [T, (next: T | ((before: T) => T)) => void];
	useEffect(f: () => void | (() => void), of?: unknown[]): void;
	useMemo<T>(f: () => T, of: unknown[]): T;
	useRef<T>(first: T): { current: T };
	useContext<T>(context: { of: T }): T;
	createContext<T>(first: T): { of: T, Provider: any };
	memo<T>(f: T): T & ((props: any) => any);
	Component: new <P, S>(props: P) => { props: P, state: S };
}
declare global {
	namespace JSX { interface IntrinsicElements { [name: string]: any } }
	const screen: Box;
	class Box { constructor(type: string); type: string; text: string; readonly parent: Box; readonly firstChild: Box; readonly nextSibling: Box; insert(child: Box, before: Box | null): void; remove(child: Box): void; set(name: string, value: unknown): void; listen(type: string, f: unknown): void }
}
