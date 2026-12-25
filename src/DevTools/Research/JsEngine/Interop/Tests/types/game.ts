// Checked by tsc against the types that the generator writes for ../Game.cs. Each line after @ts-expect-error has to be a mistake.
declare const e: Enemy, bag: Bag, loader: Loader;
export {};

class Captain extends Enemy {
	constructor(readonly rank: number) { super("captain"); }
	override speak(): string { return this.name + this.rank + super.speak(); }
}

const c = new Captain(3);
c.position = { x: 1, y: 2, z: 3 };
const x: number = c.position.x + c.getPosition(new Vector3()).y;
c.target = c;
c.target = null;
c.mood = Mood.Angry;
const off: () => void = c.onDied(damage => damage.toFixed());
const words: string = c.say("a") + c.say("a", 2, true) + c.which({ x, y: 0, z: 0 });
bag.numbers = [...bag.numbers, 1];
bag.maybe = null;
const [found, value] = loader.tryGet("a");
const text: boolean = found && value > 1;
const half: number = loader.half(1);
loader.load("one").then(level => level.toUpperCase());
const places: Promise<Vector3[]> = loader.places();
Vector3.add(c.position, { x: 1, y: 1, z: 1 }, new Vector3());
const all: number = bag.total(l => { l.push(1); return l; });

// @ts-expect-error a copy
bag.numbers.push(1);
// @ts-expect-error it can only be read
c.readOnly = 1;
// @ts-expect-error a text is no number
c.add("1", 2);
// @ts-expect-error hidden
c.secret();
// @ts-expect-error a unit is no enemy
c.target = new Unit();
// @ts-expect-error z is missing
c.position = { x: 1, y: 2 };
// @ts-expect-error a script cannot make it a number
const wrong: number = loader.load("one");
