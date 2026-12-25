// Types are gone when it runs, and the places are still those of this file.
interface Point { x: number; y: number }
enum Kind { Slow = 1, Fast }

class Enemy<T extends Point> {
  constructor(private at: T, readonly kind: Kind = Kind.Fast) { }
  target?: { at: Point };
  aim(): number { return (this.target as { at: Point }).at.x; }
}

function update(all: Enemy<Point>[], dt: number): void {
  for (const e of all) e.aim();
}

const step = (dt: number): void => update([new Enemy<Point>({ x: 1, y: 2 })], dt);
[1].forEach((n: number) => step(n as number));
