/** Moves p towards the goal, as far as step. True if it is there. */
export function moveTowards(p: Vector3, goal: Vector3, step: number): boolean {
    const x = goal.x - p.x, y = goal.y - p.y, z = goal.z - p.z;
    const left = Math.hypot(x, y, z), part = left <= step ? 1 : step / left;
    p.x += x * part;
    p.y += y * part;
    p.z += z * part;
    return part === 1;
}
