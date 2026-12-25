import { Enemy, distance, type Place } from "./enemy";

declare const console: { log(...all: unknown[]): void };

const home: Place = { x: 0, y: 0 };

function attack(enemy: Enemy, times: number): number {
	let total = 0;

	for (let k = 0; k < times; k++) {
		const far = distance(home, enemy.place);
		total += enemy.hit(far);
	}

	return total;
}

const enemies = [new Enemy("rat", { x: 0, y: 1 }), new Enemy("wolf", { x: 3, y: 4 })];

export function run(): void {
	for (const enemy of enemies)
		console.log(enemy.name, attack(enemy, 3));
}

run();
