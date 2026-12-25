import type { Unit } from '../unit';
import type { World } from '../world';
export interface Level { name: string; spawn(world: World): Unit[] }
export function many(world: World, count: number, make: () => Unit): Unit[] { return Array.from({ length: count }, () => world.add(make())); }
