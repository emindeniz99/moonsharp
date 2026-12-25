import type { World } from './world';
import { Kind } from './kind';

export abstract class Unit {
	world?: World;
	constructor(public readonly name: string, public hp: number, protected readonly kind: Kind = Kind.Beast) { }
	get alive(): boolean { return this.hp > 0; }
	abstract act(world: World): string | undefined;
	toString(): string { return `${this.name}(${Kind[this.kind]} ${this.hp})`; }
}
