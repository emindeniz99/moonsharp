// The app of both tests. `library` is what it needs of Preact or React: the names are the same.
import type { Library, Todo } from "./library";

export function makeApp({ useState, useEffect, useMemo, useRef, useContext, createContext, memo, Component }: Library) {
	const Theme = createContext("light");
	const log = (text: string) => console.log("  " + text);

	function Button({ label, onClick, ...rest }: { label: string, onClick(): void, [name: string]: unknown }) {
		const theme = useContext(Theme);
		return <button onClick={onClick} data-theme={theme} {...rest}>{label}</button>;
	}

	function Counter({ start = 0 }: { start?: number }) {
		const [count, setCount] = useState<number>(start);
		const renders = useRef(0);
		renders.current++;

		useEffect(() => {
			log(`effect: ${count}`);
			return () => log(`cleanup: ${count}`);
		}, [count]);

		return (
			<panel title="Counter">
				<label>
					Count: {count} &middot; {count % 2 ? "odd" : "even"}
				</label>
				{/* twice in one event, one render */}
				<Button label="+2" onClick={() => { setCount(c => c + 1); setCount(c => c + 1); }} />
				<Button label="+1" onClick={() => setCount(count + 1)} disabled={count >= 5} />
				{count > 2 && <i>more than two</i>}
				<small>{renders.current} renders</small>
			</panel>
		);
	}

	const Row = memo(function Row({ todo, onDone }: { todo: Todo, onDone(id: number): void }) {
		log(`row ${todo.id}`);
		return <row onClick={() => onDone(todo.id)} done={todo.done}>{todo.text}</row>;
	});

	function List() {
		const [todos, setTodos] = useState<Todo[]>(["sword", "shield", "bow"].map((text, id) => ({ id, text, done: false })));
		const left = useMemo(() => todos.filter(t => !t.done).length, [todos]);
		const done = useRef((id: number) => setTodos(all => all.map(t => t.id === id ? { ...t, done: !t.done } : t)));

		return <>
			<label>{left} left</label>
			{todos.map(t => <Row key={t.id} todo={t} onDone={done.current} />)}
			<Button label="turn" onClick={() => setTodos([...todos].reverse())} />
			<Button label="drop" onClick={() => setTodos(todos.filter(t => !t.done))} />
		</>;
	}

	class Guard extends Component<{ children?: unknown }, { error?: string }> {
		state: { error?: string } = {};
		static getDerivedStateFromError(e: Error) { return { error: e.message }; }
		render() { return this.state.error ? <error>{this.state.error}</error> : this.props.children; }
	}

	function Bomb() {
		const [isLit, light] = useState(false);
		if (isLit) throw new Error("boom");
		return <Button label="light" onClick={() => setTimeout(() => light(true), 100)} />;
	}

	return function App() {
		return (
			<Theme.Provider value="dark">
				<Counter start={1} />
				<List />
				<Guard><Bomb /></Guard>
			</Theme.Provider>
		);
	};
}
