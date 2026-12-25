import { Unit } from './unit.ts';
import { Kind } from './kind.js';
import { World } from './world'; // world.ts imports this file too

export class Wolf extends Unit {
	static made = 0;
	constructor(private bite: number) { super(`wolf${++Wolf.made}`, 12); }
	act(world: World): string | undefined {
		const prey = world.units.find((u): u is Hero => u instanceof Hero);
		return prey && world.hit(this, prey, this.bite);
	}
}

export class Hero extends Unit {
	constructor(name: string, hp: number) { super(name, hp, Kind.Person); }
	act(world: World): string | undefined {
		const foe = world.units.find((u) => u !== this && u.alive);
		if (!foe) return World.quiet;
		return world.hit(this, foe, 7);
	}
}
