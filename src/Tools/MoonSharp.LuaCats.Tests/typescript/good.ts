// Uses every kind of declaration once. The tests compile it and run the Lua on the sample script (Sample.cs).

const p = new Player("ann", 50);
p.Damage(5);
assert(p.Heal(10, true) && p.Heal(0));
assert(p.Health == 55, "property");
p.Health += 1;
assert(p.Shield == undefined, "nullable");
p.Shield = 3;
p.Shield = undefined;
assert(p.Shield == undefined);

// Enums: a global one, one with flags, one in a class, one that is not registered.
p.Team = Team.Blue;
function nameOf(team: Team) {
	switch (team) {
		case Team.Red: return "red";
		case Team.Blue: return "blue";
	}
}
assert(nameOf(p.Team) == "blue" && nameOf(Team.Red) == "red", "enum");
p.Abilities = Abilities.flagsOr(Abilities.Jump, Abilities.Swim);
assert(Abilities.hasAll(p.Abilities, Abilities.Jump) && !Abilities.hasAny(p.Abilities, Abilities.Fly), "flags");
assert(!pcall(() => Abilities.Jump | Abilities.Swim)[0], "docs/typescript.md says that | is an error");
assert(p.Current == Player.State.Running, "enum in a class");
p.Current = Player.State.Idle;
assert(p.Current != Player.State.Running);
p.SetMood(1);
assert(p.Mood == 1);

// Overloads, extension methods, variable arguments, any.
assert(p.Greet("bob") == "hello bob" && p.Greet(hero) == "hello hero", "overloads");
assert(p.IsAlive(), "extension method");
assert(p.Format("{0}-{1}", 1, "a") == "1-a" && p.CountArgs(1, 2, 3) == 3, "variable arguments");
assert(p.Echo("x") == "x");

// Constructors, an indexer by number, an iterator, out and ref.
const item = new Item();
item.Name = "key";
item.Quantity = 2;
p.Inventory.Add(item);
assert(p.Inventory.Count == 1 && p.Inventory[0].Name == "key", "indexer by number");
let seen = 0;
for (const i of p.Inventory.All()) seen += i.Quantity;
assert(seen == 2, "iterator");
const [found, got] = p.TryGetItem("key");
assert(found && got.Quantity == 2, "out");
const [, clamped] = p.Clamp(150);
assert(clamped == 100, "ref");

// Lists are arrays from 0, dictionaries are LuaTable or a plain object.
p.SetTags(["a", "b"]);
assert(p.Tags[0] == "a" && p.Tags.length == 2 && p.Tags.map(t => t + "!").join() == "a!,b!", "list");
p.AddStats({ hp: 1.5 });
const more = new LuaTable<string, number>();
more.set("mp", 2);
p.AddStats(more);
assert(p.Stats.get("hp") == 1.5 && p.Stats.get("mp") == 2, "dictionary");

// Indexers by name are calls; by number they are brackets, from C#'s first index.
const settings = new game.Settings();
settings.set_Item("name", "value");
settings[0] = 7;
settings[3] = 8;
assert(settings.get_Item("name") == "value" && settings[0] == 7 && settings[3] == 8, "indexers");

// Functions both ways, and events.
assert(p.Scaler(2) == 4, "a delegate is a function");
p.Scaler = x => x * 3;
assert(p.Scaler(2) == 6);
let ticks = 0;
p.OnTick(dt => { ticks += dt; });
assert(ticks == 0.5, "a function is a delegate");
let hits = 0;
const onHit = (_sender: any, e: DamageEventArgs) => { hits += e.Amount; };
p.Damaged.add(onHit);
p.Damage(2);
p.Damaged.remove(onHit);
p.Damage(2);
assert(hits == 2, "event");
p.Hit(hero);

// Statics, nested and generic types, a type with the name of one of TypeScript's.
assert(Player.Create("cat").Name == "cat" && Player.Created >= 1 && Player.MaxLevel == 99, "statics");
const badge = new Player.Badge();
badge.Title = "first";
assert(badge.Title == "first");
const pool = new ItemPool();
pool.Return(item);
assert(pool.Free == 1 && pool.Take().Name == "key", "generic type");
assert(p.Map.Title == "map" && new Map([[1, 2]]).get(1) == 2);

// Operators are methods in TypeScript and operators in Lua.
const v = new Vector2(3, 4);
assert(v.Magnitude == 5 && v.__add(v).X == 6 && v.__mul(2).Y == 8 && v.__mul(v) == 25 && v.__unm().X == -3, "operators");
assert(new Vector2().X == 0);

// 64-bit integers.
p.AddScore(int64("9007199254740993"));
p.AddScore(1);
assert(int64.tostring(p.Score) == "9007199254740994" && int64.is(p.Id) && p.Score.__sub(1) < p.Score, "int64");

// Globals.
game.log(`done ${game.version}`);
const data = json.parse('{"a": 1}');
assert(data.a == 1 && json.serialize([1, 2]) == "[1,2]", "json");

// The two traps of docs/typescript.md, and the way around each. When one of the first two asserts fails, the page is old.
const all: (() => number)[] = [];
const own: (() => number)[] = [];
for (let i = 0; i < 3; i++) {
	all.push(() => i);
	const mine = i;
	own.push(() => mine);
}
assert(all[0]() == 3 && own[0]() == 0, "a function made in a loop");
const list: any = p.Echo([10, 20]);
assert(list[1] == 10 && (list as number[])[1] == 20, "an array of type any");
