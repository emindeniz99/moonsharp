let time = 0;

player.Paid.add(who => who.Say(`${who.Name} has ${who.Gold} gold`));

export function update(dt: number) {
	time += dt;
	if (time < 1) return;
	time -= 1;
	player.Pay(player.Mood == Mood.Happy ? 10 : 5);
}
