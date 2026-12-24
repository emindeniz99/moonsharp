// Every line with "expect" must get exactly that error, and no other line may.

const p = new Player("ann");
p.Damage("5"); // expect: TS2345
p.Damag(5); // expect: TS2551
p.Password; // expect: TS2339
p.Health = "x"; // expect: TS2322
p.Id = int64(1); // expect: TS2540
p.Shield + 1; // expect: TS18048
p.Greet(5); // expect: TS2769
p.Heal(); // expect: TS2554
p.OnTick((dt: string) => { }); // expect: TS2345
p.Hit(new Item()); // expect: TS2345
p.Inventory[0] = new Item(); // expect: TS2542
Player.Damage(5); // expect: TS2339
p.Create("x"); // expect: TS2339
new Player(); // expect: TS2554
p.Team = "Red"; // expect: TS2322
Team.Green; // expect: TS2339
const v = new Vector2(1, 2).__add(1); // expect: TS2345
load2("x"); // expect: TS2552
