export interface Point { readonly x: number; readonly y: number }
export class Vec implements Point {
	private constructor(readonly x: number, readonly y: number) { }
	static of({ x, y }: Point): Vec { return new Vec(x, y); }
	plus(o: Point): Vec { return new Vec(this.x + o.x, this.y + o.y); }
}
