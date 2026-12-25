// A battle as a game would write it: types everywhere.
type Id = number & { readonly __brand: unique symbol };
type Element = 'fire' | 'ice' | 'none';
type Stats = { hp: number; attack: number; armor?: number; readonly element: Element };
interface Entity extends Partial<Stats> { readonly id: Id; name: string; tags?: ReadonlyArray<string>; [extra: string]: unknown }
interface Hurtable { hurt(amount: number, from?: Unit): boolean; readonly alive: boolean }
type Handler<E extends keyof Events> = (this: Bus, payload: Events[E]) => void;
interface Events { hurt: { unit: Unit; amount: number }; death: { unit: Unit }; tick: number }

const weak: Readonly<Record<Element, Element | null>> = { fire: 'ice', ice: 'fire', none: null } as const;
let nextId = 0;
const max = (a: number, b: number): number => a > b ? a : b;
const makeId = (): Id => ++nextId as Id;

class Bus {
	private readonly handlers: { [K in keyof Events]?: Handler<K>[] } = {};
	public log: string[] = [];
	on<E extends keyof Events>(event: E, handler: Handler<E>): () => void {
		const list = (this.handlers[event] ??= [] as any[]) as Handler<E>[];
		list.push(handler);
		return (): void => { list.length = 0; void handler; };
	}
	emit<E extends keyof Events>(event: E, payload: Events[E]): this {
		for (const h of (this.handlers[event] ?? []) as Handler<E>[]) h.call(this, payload);
		return this;
	}
}

abstract class Unit implements Hurtable {
	declare cache: Array<string>;
	static count: number = 0;
	protected hp!: number;
	readonly id: Id = makeId();
	#shield = 2;
	target?: Unit | null;
	constructor(protected readonly bus: Bus, public name: string, private _stats: Stats, readonly level: number = 1) {
		this.hp = _stats.hp * level;
		Unit.count++;
	}
	abstract get kind(): string;
	abstract act(turn: number): string;
	get alive(): boolean { return this.hp > 0; }
	get stats(): Readonly<Stats> { return this._stats; }
	set stats(value: Stats) { this._stats = value; }
	hurt(amount: number): boolean;
	hurt(amount: number, from: Unit): boolean;
	hurt(amount: number, from?: Unit): boolean {
		const factor = from !== undefined && weak[from.stats.element] === this._stats.element ? 2 : 1;
		const real = max(1, amount * factor - (this._stats.armor ?? 0) - this.#shield);
		this.#shield = max(0, this.#shield - 1);
		this.hp -= real;
		this.bus.emit('hurt', { unit: this, amount: real });
		if (!this.alive) this.bus.emit('death', { unit: this });
		return !this.alive;
	}
	toString(this: Unit): string { return `${this.kind} ${this.name}#${this.id as number} ${max(0, this.hp)}`; }
}

class Hero extends Unit {
	override get kind(): 'hero' { return 'hero'; }
	private combo = 0;
	act(turn: number): string {
		const t = this.target!;
		this.combo = turn % 3 === 0 ? 0 : this.combo + 1;
		t.hurt(this.stats.attack + this.combo, this);
		return <string>`${this.name} hits ${t!.name}`;
	}
}
class Monster<TDrop = string> extends Unit implements Hurtable, Iterable<TDrop> {
	constructor(bus: Bus, name: string, stats: Stats, public readonly drops: TDrop[] = []) { super(bus, name, stats, 2); }
	get kind() { return 'monster' as const; }
	act(): string { (this.target as Hero).hurt(this.stats.attack, this); return this.name + ' bites'; }
	*[Symbol.iterator](): Iterator<TDrop> { for (const d of this.drops) yield d; }
}

const bus = new Bus();
let total = 0;
const stop = bus.on('hurt', function ({ amount }) { total += amount; this.log.push(`-${amount}`); });
bus.on('death', ({ unit }: { unit: Unit }) => void bus.log.push('dead ' + unit.name));
const hero = new Hero(bus, 'Ada', { hp: 40, attack: 6, element: 'fire' }, 2);
const wolf = new Monster<{ item: string; n: number }>(bus, 'Wolf', { hp: 21, attack: 9, armor: 1, element: 'ice' }, [{ item: 'fur', n: 2 }]);
hero.target = wolf; wolf.target = hero;
for (let turn: number = 1; hero.alive && wolf.alive; turn++) print([hero, wolf].map((u: Unit): string => u.alive ? u.act(turn) : '').join(', '));
stop();
hero.hurt(3);
print(bus.log.join(' ')); print(total); print(String(hero)); print(`${wolf}`); print(Unit.count);
print([...wolf].map(d => d.item + d.n).join()); print(Object.keys(hero).join()); print('cache' in hero);
declare function print(x: unknown): void;
'end'
