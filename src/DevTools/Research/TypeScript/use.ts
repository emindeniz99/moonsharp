const p = new Player("Ann");
print("ctor", p.Name, p.Hp); print("method", p.Hit(3), p.Hp); p.Hp += 10; print("property", p.Hp); print("optional", p.Say(), p.Say("x"));
print("static", Player.Count(2, 3), Player.Max); print("list", p.Items().map(x => x * 2).join(",")); const [ok, n] = p.Find("abc"); print("out", ok, n);
print("callback", p.Each(x => x + 1)); print("table", p.Scores().get("a")); print("enum", p.Mood === Mood.Calm); p.Mood = Mood.Angry; print("enum", p.Mood === Mood.Angry);
const v = new Vec3(1, 2, 2); print("struct", v.Length, v.__add(new Vec3(1, 0, 0)).X); p.Position = v; print("position", p.Position.X); print("host function", roll(6));
let died = 0; const h = (s: Player) => { died += s.Hp; }; p.Died.add(h); p.Hit(1000); p.Died.remove(h); p.Hit(1); print("event", died); p.Later(() => print("closure", p.Name)); print("nil", p.Friend === undefined, p.Friend?.Name);
print("instanceof", (p as unknown) instanceof Player);
