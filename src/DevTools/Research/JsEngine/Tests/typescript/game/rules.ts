import type { Damage } from './world';
export const damage: Damage = (by, amount) => by.name.startsWith('wolf') ? amount : amount + 1;
export let version = 1;
export function raise(): void { version++; }
