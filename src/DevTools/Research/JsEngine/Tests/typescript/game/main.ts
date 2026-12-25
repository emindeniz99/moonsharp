// A small game over several files. main.ts is the entry; the others are named with and without an ending.
import { World } from './world';
import { Wolf, Hero } from "./enemy";
import { Vec, type Point } from './vec.ts';
import items, { Rarity, type Item } from './items';
import * as rules from './rules.js';
import type { Level } from './levels/level';
import { tag } from './barrel';
import './side';

const start: Point = { x: 0, y: 0 };
const world = new World(Vec.of(start), rules.damage);
const hero = world.add(new Hero('Ann', 30)), wolf = world.add(new Wolf(2));
console.log(world.units.map((u) => u.toString()).join(', '), tag, rules.version);

const loot: Item[] = items.filter((i) => i.rarity >= Rarity.Rare);
console.log(loot, Rarity[loot[0]!.rarity], items.length);

for (const n of [1, 2] as const) {
	const { default: level }: { default: Level } = await import(`./levels/level${n}`);
	console.log(level.name, level.spawn(world).map((u) => u.name));
}

while (hero.alive && world.units.some((u) => u !== hero && u.alive)) world.step();
console.log(world.log.length, world.log.at(-1), hero.hp, wolf.alive);
console.log(import.meta.url.split('/').pop()?.replace(/\.\w+$/, ''));
