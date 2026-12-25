import { Wolf } from './enemy';
import type { Unit } from './unit';
import type { Vec } from './vec';

export type Damage = (by: Unit, amount: number) => number;
export class World {
	static readonly quiet = 'quiet';
	readonly units: Unit[] = [];
	readonly log: string[] = [];
	constructor(readonly origin: Vec, private readonly damage: Damage) { }
	add<U extends Unit>(unit: U): U { unit.world = this; this.units.push(unit); return unit; }
	hit(by: Unit, on: Unit, amount: number): string {
		on.hp -= this.damage(by, amount);
		return `${by.name} hits ${on.name}${on instanceof Wolf && !on.alive ? ', gone' : ''}`;
	}
	step(): void { for (const u of this.units) if (u.alive) { const what = u.act(this); if (what) this.log.push(what); } }
}
