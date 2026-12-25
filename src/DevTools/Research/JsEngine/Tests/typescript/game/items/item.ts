export const enum Slot { Hand, Head }
export enum Rarity { Common, Rare, Unique = Rare << 2 }
export interface Item { name: string; rarity: Rarity; value?: number; slot?: Slot }
