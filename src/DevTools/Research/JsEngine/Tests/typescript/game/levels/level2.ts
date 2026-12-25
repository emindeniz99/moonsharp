import { Wolf } from '../enemy.ts';
import { many, type Level } from './level';
export default { name: 'level 2', spawn: (world) => many(world, 2, () => new Wolf(2)) } satisfies Level;
