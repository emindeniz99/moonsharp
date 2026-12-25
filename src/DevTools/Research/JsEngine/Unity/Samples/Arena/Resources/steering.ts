export interface Point { x: number; y: number; z: number }

/** The next point on the way, and whether it is the last one. */
export function towards(from: Point, to: Point, step: number): [Point, boolean] {
    const x = to.x - from.x, y = to.y - from.y, z = to.z - from.z;
    const left = Math.hypot(x, y, z);

    if (left <= step)
        return [to, true];

    const part = step / left;
    return [{ x: from.x + x * part, y: from.y + y * part, z: from.z + z * part }, false];
}
