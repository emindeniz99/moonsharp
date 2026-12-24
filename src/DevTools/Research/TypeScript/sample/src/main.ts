let time = 0;

export function update(dt: number) {
	time += dt;
	if (time < 1) return;
	time -= 1;
	player.Gold += 5;
	player.Say(`gold: ${player.Gold}`);
}
