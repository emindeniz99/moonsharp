import { Rarity, type Item } from './item';
export { Rarity, type Item };
const items: readonly Item[] = [{ name: 'stick', rarity: Rarity.Common }, { name: 'crown', rarity: Rarity.Unique, value: 500 }];
export default items;
