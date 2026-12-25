// The files of a game before a bundler: ../game.js is `esbuild src/main.ts --bundle --minify --sourcemap --format=esm --outfile=game.js`.
export interface Place { x: number, y: number }

export class Enemy {
	private life = 10;

	constructor(readonly name: string, public place: Place) { }

	hit(damage: number): number {
		const before = this.life;
		this.life -= damage;

		if (this.life < 0)
			throw new RangeError(`${this.name} had ${before}`);

		return this.life;
	}
}

export const distance = (a: Place, b: Place): number => {
	const x = a.x - b.x, y = a.y - b.y;
	return Math.sqrt(x * x + y * y);
};
