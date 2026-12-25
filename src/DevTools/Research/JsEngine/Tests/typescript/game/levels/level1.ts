import { Wolf } from '../enemy.ts';
import { many, type Level } from './level';
export default { name: 'level 1', spawn: (world) => many(world, 1, () => new Wolf(1)) } satisfies Level;
