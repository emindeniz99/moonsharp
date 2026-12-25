// A game as a game would have it: an event bus with typed events, an entity store, an inventory with generics, a state machine, a save format, quests as async functions.
declare function print(x: unknown): void;
const show = (...parts: readonly unknown[]): void => print(parts.map(String).join(" "));
type Id<K extends string> = number & { readonly __kind?: K };
type EntityId = Id<'entity'>;
type DeepReadonly<T> = T extends (...a: any[]) => unknown ? T : { readonly [K in keyof T]: DeepReadonly<T[K]> };
type Listener<E, K extends keyof E = keyof E> = (event: E[K], name: K) => void;
type Handlers<E> = { [K in keyof E]?: Array<Listener<E, K>> };
type EventName<T extends string> = `on${Capitalize<T>}`;

interface Events {
	spawned: { id: EntityId; at: Vec };
	died: { id: EntityId; by?: EntityId };
	looted: { item: ItemName; count: number };
	[custom: `custom:${string}`]: unknown;
}

class Bus<E extends object> {
	#handlers: Handlers<E> = {};
	static readonly none: unique symbol = Symbol('none') as any;

	on<K extends keyof E>(name: K, listener: Listener<E, K>): () => void {
		(this.#handlers[name] ??= []).push(listener);
		return () => void (this.#handlers[name] = this.#handlers[name]!.filter((l) => l !== listener));
	}

	emit<K extends keyof E>(name: K, event: E[K]): number {
		let n = 0;
		for (const l of this.#handlers[name] ?? []) { l(event, name); n++; }
		return n;
	}
}

class Vec {
	static readonly Zero = new Vec(0, 0);
	constructor(public readonly x: number = 0, public readonly y: number = 0) { }
	add(this: Vec, o: Readonly<Pick<Vec, 'x' | 'y'>>): Vec { return new Vec(this.x + o.x, this.y + o.y); }
	get length(): number { return Math.hypot(this.x, this.y); }
	toJSON(): [number, number] { return [this.x, this.y]; }
	static from([x, y]: readonly [x: number, y: number, ...rest: never[]]): Vec { return new Vec(x, y); }
}

const items = {
	wood: { stack: 20, value: 1 },
	sword: { stack: 1, value: 120, damage: [4, 9] as [min: number, max: number] },
	potion: { stack: 5, value: 25, heal: 30 },
} as const satisfies Record<string, { stack: number; value: number; damage?: readonly [number, number]; heal?: number }>;
type ItemName = keyof typeof items;
const isItem = (name: string): name is ItemName => Object.prototype.hasOwnProperty.call(items, name);

enum Layer { None = 0, Ground = 1 << 0, Water = 1 << 1, Air = 1 << 2, Walkable = Ground | Air, All = ~(~0 << 3) }
const enum Dir { N, E, S, W, Count }
enum State { Idle = 'idle', Hunting = 'hunting', Dead = 'dead' }

abstract class Component<T extends object = {}> {
	protected constructor(protected readonly owner: Entity, public data: T) { }
	abstract readonly name: string;
	abstract update?(dt: number): void;
	declare debug?: boolean;
	static create<C extends Component<any>, A extends unknown[]>(this: new (...a: A) => C, ...a: A): C { return new this(...a); }
}

class Health extends Component<{ hp: number; max: number }> {
	override readonly name = 'health' as const;
	update: undefined;
	constructor(owner: Entity, max: number) { super(owner, { hp: max, max }); }
	hurt(amount: number, by?: EntityId): boolean {
		this.data.hp = Math.max(0, this.data.hp - amount);
		if (this.data.hp > 0) return false;
		this.owner.world.bus.emit('died', { id: this.owner.id, by });
		return true;
	}
}

class Bag extends Component<{ slots: Map<ItemName, number> }> {
	readonly name = 'bag';
	update: undefined;
	constructor(owner: Entity) { super(owner, { slots: new Map<ItemName, number>() }); }
	add(item: ItemName, count?: number): number;
	add(item: string, count: number): number;
	add(item: string, count = 1): number {
		if (!isItem(item)) throw new TypeError(`no item ${item}`);
		const had = this.data.slots.get(item) ?? 0, now = Math.min(items[item].stack, had + count);
		this.data.slots.set(item, now);
		this.owner.world.bus.emit('looted', { item, count: now - had });
		return had + count - now;
	}
	get value(): number { return [...this.data.slots].reduce<number>((sum, [item, n]) => sum + items[item].value * n, 0); }
}

type Brain<S extends State = State> = { [K in S]: (self: Entity, dt: number) => K | Exclude<S, K> };
class Mind extends Component<{ state: State }> {
	readonly name = 'mind';
	private static readonly brain: Brain = {
		[State.Idle]: (self) => self.world.nearest(self) ? State.Hunting : State.Idle,
		[State.Hunting](self, dt) {
			const prey = self.world.nearest(self);
			if (!prey) return State.Idle;
			const dx = Math.sign(prey.at.x - self.at.x), dy = Math.sign(prey.at.y - self.at.y);
			self.at = self.at.add({ x: dx * dt, y: dy * dt });
			if (self.at.add({ x: -prey.at.x, y: -prey.at.y }).length < 1.5) prey.get(Health)!.hurt(self.world.roll(4, 9), self.id);
			return State.Hunting;
		},
		[State.Dead]: () => State.Dead,
	};
	constructor(owner: Entity) { super(owner, { state: State.Idle }); }
	update(dt: number): void { this.data.state = Mind.brain[this.data.state](this.owner, dt); }
}

type Ctor<T, A extends any[] = any[]> = abstract new (...args: A) => T;
class Entity {
	private readonly parts = new Map<Function, Component<any>>();
	constructor(readonly world: World, readonly id: EntityId, public at: Vec, readonly layer: Layer = Layer.Ground) { }
	with<C extends Component<any>>(part: C): this { this.parts.set(part.constructor, part); return this; }
	get<C extends Component<any>>(kind: Ctor<C>): C | undefined { return this.parts.get(kind) as C | undefined; }
	update(dt: number): void { for (const p of this.parts.values()) p.update?.(dt); }
}

class World {
	readonly bus = new Bus<Events>();
	private next: EntityId = 1;
	private seed: number;
	entities: Entity[] = [];
	constructor(private readonly options: DeepReadonly<{ seed: number; size: { w: number; h: number } }>) {
		this.seed = options.seed;
		this.bus.on('died', ({ id }) => { this.entities = this.entities.filter((e) => e.id !== id); });
	}
	roll(min: number, max: number): number {
		this.seed = (Math.imul(this.seed, 1103515245) + 12345) >>> 0;
		return min + (this.seed >>> 16) % (max - min + 1);
	}
	spawn(at: Vec, layer?: Layer): Entity {
		const e = new Entity(this, this.next++, at, layer);
		this.entities.push(e);
		this.bus.emit('spawned', { id: e.id, at });
		return e;
	}
	nearest(from: Entity): Entity | null {
		let best: Entity | null = null, far = Infinity;
		for (const e of this.entities) {
			if (e === from || !e.get(Health) || e.get(Mind)) continue;
			const d = e.at.add({ x: -from.at.x, y: -from.at.y }).length;
			if (d < far) [best, far] = [e, d];
		}
		return best;
	}
	get area(): number { return this.options.size.w * this.options.size.h; }
}

namespace Save {
	export const version = 3;
	export interface File { v: typeof version; entities: Array<{ id: number; at: [number, number]; hp?: number; bag?: Record<string, number> }> }
	export function write(world: World): string {
		const file: File = {
			v: version,
			entities: world.entities.map((e) => ({
				id: e.id, at: e.at.toJSON(), hp: e.get(Health)?.data.hp,
				...(e.get(Bag) && { bag: Object.fromEntries(e.get(Bag)!.data.slots) }),
			})),
		};
		return JSON.stringify(file);
	}
	export function read(text: string): File {
		const file = JSON.parse(text) as Partial<File>;
		assertFile(file);
		return file;
	}
	function assertFile(file: Partial<File>): asserts file is File {
		if (file?.v !== version) throw new RangeError(`version ${file?.v} is not ${version}`);
	}
}

const log: string[] = [];
const world = new World({ seed: 42, size: { w: 64, h: 32 } });
const off = world.bus.on('spawned', ({ id, at: { x, y } }, name) => { log.push(`${name} ${id} at ${x},${y}`); });
world.bus.on('died', (e) => log.push(`died ${e.id} by ${e.by ?? 'nobody'}`));
world.bus.on('looted', <T extends Events['looted']>({ item, count }: T): void => { if (count) log.push(`+${count} ${item}`); });

const hero = world.spawn(Vec.Zero, Layer.Walkable), wolf = world.spawn(Vec.from([6, 4]));
hero.with(new Health(hero, 30)).with(Bag.create(hero));
wolf.with(new Mind(wolf));
off();
world.spawn(new Vec(-3)).with(new Health(world.entities[2]!, 5));
const bag = hero.get(Bag)!;
show(bag.add('wood', 25), bag.add('sword'), bag.add('potion', 2), bag.value);
try { bag.add('gold' as string, 1); } catch (e: unknown) { show((e as Error).name, (<Error>e).message); }
const text = Save.write(world);
show(text);
for (let tick = 0; tick < 40 && world.entities.length > 1; tick++) for (const e of [...world.entities]) e.update(1);
show(log.join('; '));
show(wolf.get(Mind)?.data.state, wolf.at.x, wolf.at.y, world.area);
show(Save.read(text).entities.map(({ id, hp = -1 }) => `${id}:${hp}`).join());
try { Save.read('{"v":2}'); } catch (e) { if (e instanceof RangeError) show(e.message); }
show(Layer.All, Layer[Layer.Walkable], Layer.Walkable & hero.layer, Object.keys(Layer).length, Dir.Count, Object.values(State).join('|'));

const wait = <T,>(value: T, turns: number = 1): Promise<T> => new Promise<T>((done) => { const step = (n: number): void => { n > 0 ? void Promise.resolve().then(() => step(n - 1)) : done(value); }; step(turns); });
type Quest = { title: string; steps: ReadonlyArray<() => Promise<number>> };
const quest: Quest = { title: 'wood', steps: [async () => await wait(1), async () => (await wait<number>(2, 3)) * 2, () => wait(3)] };
(async function run({ title, steps }: Quest): Promise<void> {
	let sum = 0;
	for (const step of steps) sum += await step();
	const all = await Promise.all(steps.map(async (s, k): Promise<[number, number]> => [k, await s()]));
	show(title, sum, JSON.stringify(all), ('on' + title[0]!.toUpperCase() + title.slice(1)) as EventName<'wood'>);
})(quest);
function* route(from: Vec, ...dirs: Dir[]): Generator<Vec, string, void> {
	const by: Record<Exclude<Dir, Dir.Count>, readonly [number, number]> = { [Dir.N]: [0, -1], [Dir.E]: [1, 0], [Dir.S]: [0, 1], [Dir.W]: [-1, 0] };
	for (const d of dirs) yield from = from.add(Vec.from(by[d as Exclude<Dir, Dir.Count>]));
	return 'there';
}
show(JSON.stringify([...route(Vec.Zero, Dir.E, Dir.E, Dir.S, Dir.W)]));
