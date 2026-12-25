// A made-up game as somebody wrote it for MoonSharp 2.0.0: items, a fight, a dialogue, a saved game, tooltips, mods. ../run.sh runs it.
using System; using System.Collections.Generic; using System.Globalization; using System.IO; using System.Linq; using System.Text;
using MoonSharp.Interpreter; using MoonSharp.Interpreter.Interop; using MoonSharp.Interpreter.Loaders;

[MoonSharpUserData] public class Unit {
  public string Name { get; set; } public int Hp { get; set; } public int MaxHp; public double Speed = 1.5; public float Crit = 0.25f;
  public Dictionary<string,int> Buffs = new Dictionary<string,int>(); public List<string> Items = new List<string>();
  [MoonSharpHidden] public int Secret = 7; public event EventHandler<EventArgs> Died;
  public void Damage(int amount) { Hp -= amount; if (Hp <= 0 && Died != null) Died(this, EventArgs.Empty); }
  public void Heal(float amount) { Hp = Math.Min(MaxHp, Hp + (int)amount); }
  public static Unit Create(string name, int hp) { return new Unit { Name = name, Hp = hp, MaxHp = hp }; }
  public Unit Target; public Element Weak = Element.Fire; public override string ToString() { return "Unit:" + Name; } }
public enum Element { None, Fire, Ice }
public class Vec { public double X, Y; public Vec(double x, double y) { X = x; Y = y; } public static Vec operator +(Vec a, Vec b) { return new Vec(a.X + b.X, a.Y + b.Y); } public static Vec operator *(Vec a, double b) { return new Vec(a.X * b, a.Y * b); } public double Length { get { return Math.Sqrt(X * X + Y * Y); } } public override bool Equals(object o) { var v = o as Vec; return v != null && v.X == X && v.Y == Y; } public override int GetHashCode() { return X.GetHashCode(); } }
public class Loader : ScriptLoaderBase { public Loader() { ModulePaths = new[] { "scripts/?.lua", "mods/?.lua" }; } public override bool ScriptFileExists(string n) { return File.Exists(n); } public override object LoadFile(string f, Table g) { return File.ReadAllText(f); } }
static class Game {
  static Script S; static StringBuilder ui = new StringBuilder();
  static void Main() {
    CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
#if NEW
    if (Environment.GetEnvironmentVariable("LUA52") == "1") Script.DefaultOptions.LanguageVersion = LuaVersion.Lua52;
#endif
    Script.DefaultOptions.DebugPrint = s => Console.WriteLine("[lua] " + s);
    Script.DefaultOptions.ScriptLoader = new Loader();
    UserData.RegisterAssembly(); UserData.RegisterType<Vec>(); UserData.RegisterType<EventArgs>(); UserData.RegisterType<Element>();
    S = new Script(CoreModules.Preset_SoftSandbox | CoreModules.LoadMethods);
    S.Globals["Unit"] = typeof(Unit); S.Globals["Element"] = UserData.CreateStatic<Element>(); S.Globals["vec"] = (Func<double, double, Vec>)((x, y) => new Vec(x, y));
    S.Globals["ui"] = (Action<string, object>)((k, v) => Console.WriteLine("ui " + k + " = " + v + " (" + (v == null ? "null" : v.GetType().Name) + ")"));
    S.Globals["say"] = DynValue.NewCallback((c, a) => DynValue.NewYieldReq(new[] { a[0], a[1] }));
    S.Globals["rnd"] = (Func<int, int, int>)((a, b) => (a + b) / 2);
    Run("load", () => S.DoFile("scripts/main.lua"));
    // the item database is read once into C#
    Run("items", () => { foreach (TablePair p in S.Globals.Get("items").Table.Pairs) { Table t = p.Value.Table; Console.WriteLine(p.Key.String + ": " + t.Get("price").Number + " " + t["name"] + " " + t.Get("weight").CastToNumber() + " tags=" + t.Get("tags").Table.Length + " stack=" + (t.Get("stack").IsNil() ? "-" : t.Get("stack").ToPrintString())); } });
    Run("price as double", () => Console.WriteLine((double)S.Globals.Get("items").Table["potion", "price"]));
    Run("price as int", () => Console.WriteLine(S.Globals.Get("items").Table.Get("potion").Table.Get("price").ToObject<int>()));
    Run("to list", () => Console.WriteLine(string.Join(",", S.Globals.Get("levels").ToObject<List<int>>())));
    Run("to object", () => { foreach (object o in S.Globals.Get("levels").ToObject<List<object>>()) Console.Write(o.GetType().Name + " " + o + ";"); Console.WriteLine(); });
    // a fight
    Unit hero = Unit.Create("Ann", 40), orc = Unit.Create("Orc", 30);
    Run("fight", () => { S.Globals["hero"] = hero; DynValue r = S.Call(S.Globals["fight"], hero, orc); Console.WriteLine(r.Type + " " + r.ToPrintString() + " hero " + hero.Hp + " orc " + orc.Hp); });
    Run("heal", () => { S.Call(S.Globals["rest"], hero); Console.WriteLine(hero.Hp); });
    // dialogue: a coroutine that yields what the screen shows
    Run("talk", () => { Coroutine c = S.CreateCoroutine(S.Globals.Get("talk")).Coroutine; DynValue r = c.Resume(hero); int n = 0; while (c.State != CoroutineState.Dead) { Console.WriteLine("  " + r.Tuple[0].String + ": " + r.Tuple[1].ToPrintString()); r = c.Resume(++n); } Console.WriteLine("  end " + r.ToPrintString()); });
    // saves
    string save = null;
    Run("save", () => { save = S.Call(S.Globals["save"]).String; Console.WriteLine(save); });
    Run("load save", () => Console.WriteLine(S.Call(S.Globals["load_save"], save).ToPrintString()));
    // tooltips are Lua expressions in the data
    Run("tooltip", () => { var e = S.CreateDynamicExpression("items.potion.price * 2"); Console.WriteLine(e.Evaluate().Number); });
    Run("damage formula", () => { DynValue f = S.LoadString("local a, d = ... return a * a / (a + d)"); Console.WriteLine(S.Call(f, 10, 5).ToPrintString() + " " + Math.Round(S.Call(f, 10, 5).Number, 3)); });
    // mods: an environment each
    Run("mod", () => { Table env = new Table(S); env["items"] = S.Globals["items"]; env["print"] = S.Globals["print"]; env["pairs"] = S.Globals["pairs"]; S.DoFile("mods/more.lua", env); Console.WriteLine(((Table)S.Globals["items"]).Pairs.Count()); });
    Run("bad mod", () => S.DoString("local t = nil\nreturn t.x", null, "bad.lua"));
    Run("syntax", () => S.DoString("if x = 1 then end", null, "bad2.lua"));
    Run("missing", () => S.Call(S.Globals["nothing"]));
    Run("event", () => { S.DoString("dead = 0 hero.Died.add(function(sender, e) dead = dead + 1 end)"); hero.Damage(1000); Console.WriteLine(S.Globals["dead"] + " " + S.Globals.Get("dead").ToObject().GetType().Name); });
    Run("hidden", () => Console.WriteLine(S.DoString("return hero.Secret").ToPrintString()));
    Run("compare", () => Console.WriteLine(S.DoString("return vec(1,2) + vec(2,2) == vec(3,4), (vec(3,4) * 2).Length, hero.Target == nil, hero.Weak == Element.Fire, tostring(hero), type(hero)").ToPrintString()));
    Run("collections", () => Console.WriteLine(S.DoString("hero.Items.Add('sword') hero.Buffs['haste'] = 3 return hero.Items.Count, hero.Buffs['haste']").ToPrintString()));
    Run("closure", () => { Closure c = S.DoString("local n = 0 return function(step) n = n + step return n end").Function; c.Call(2); Console.WriteLine(c.Call(3.5).Number + " " + c.GetUpvaluesCount()); var d = c.GetDelegate<double>(); Console.WriteLine(d(1)); });
    Run("switch on type", () => { foreach (DynValue v in S.DoString("return 1, 1.5, 'x', true, nil, {}, print, function() end, hero").Tuple) Console.Write(v.Type + " "); Console.WriteLine(); });
    Run("callback", () => { S.Globals["sum"] = (Func<ScriptExecutionContext, CallbackArguments, DynValue>)((c, a) => { double t = 0; for (int i = 0; i < a.Count; i++) t += a.AsType(i, "sum", DataType.Number).Number; return DynValue.NewNumber(t); }); Console.WriteLine(S.DoString("return sum(1, 2, 3.5), sum(2, 2)").ToPrintString()); });
  }
  static void Run(string what, Action a) { Console.WriteLine("== " + what); try { a(); } catch (InterpreterException e) { Console.WriteLine(e.GetType().Name + ": " + e.DecoratedMessage); } catch (Exception e) { Console.WriteLine(e.GetType().Name + ": " + e.Message); } }
}
