// A host as a user of MoonSharp 2.0.0 writes it: types, events, coroutines, a loader, debuggers, JSON, bytecode.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;
using MoonSharp.Interpreter.Loaders;
using MoonSharp.Interpreter.Serialization.Json;
using MoonSharp.VsCodeDebugger;
#if !NEW
using MoonSharp.RemoteDebugger;    // gone from this library
#endif

public enum Element { Fire, Water, Earth }

public struct Vec { public float X, Y; public Vec(float x, float y) { X = x; Y = y; } public override string ToString() { return "(" + X + "," + Y + ")"; } }

[MoonSharpUserData]
public class Hero
{
    public string Name { get; set; }
    public int Health = 100;
    public Element Element { get; set; }
    public Vec Position;
    public event EventHandler<EventArgs> Died;
    public event Action<int> Hurt;
    public Action<string> OnSay;
    List<string> items = new List<string>();

    public Hero() { Name = "nobody"; }
    public Hero(string name) { Name = name; }

    public void Hit(int damage) { Health -= damage; if (Hurt != null) Hurt(damage); if (Health <= 0 && Died != null) Died(this, EventArgs.Empty); }
    public string Describe(object what) { return what == null ? "null" : what.GetType().Name + ":" + what; }
    public string Over(int n) { return "int " + n; }
    public string Over(double n) { return "double " + n; }
    public string Over(string s) { return "string " + s; }
    public string Over(int a, int b = 5) { return "two " + a + " " + b; }
    public string Sum(params int[] values) { return "sum " + values.Sum(); }
    public bool TryTake(string item, out int count) { items.Add(item); count = items.Count; return true; }
    public IEnumerable<string> Items() { return items; }
    public List<int> Numbers() { return new List<int> { 3, 1, 2 }; }
    public Dictionary<string, int> Scores() { return new Dictionary<string, int> { { "a", 1 } }; }
    public void Each(Table t, Closure f) { foreach (TablePair p in t.Pairs.OrderBy(p => p.Key.ToString())) f.Call(p.Key, p.Value); }
    public string Kind(DynValue v) { return v.Type + " " + v.ToPrintString(); }
    public void Move(Vec to) { Position = to; }
    public void Use(Element e) { Element = e; }
    public long Big() { return 9007199254740993L; }
    public float Half() { return 0.5f; }
    public int? Maybe(int? x) { return x; }
    public string Say(Func<int, int> f) { return "f(4)=" + f(4); }
    public string this[int i] { get { return "item" + i; } set { items.Add(value + i); } }
    public static Hero Create(string name) { return new Hero(name); }
    [MoonSharpHidden] public void Secret() { }
    public void Fail() { throw new InvalidOperationException("the hero failed"); }
    public void FailLua() { throw new ScriptRuntimeException("a script error from C#"); }
}

public static class HeroExtensions { public static string Shout(this Hero h) { return h.Name.ToUpper() + "!"; } }

static class Program
{
    static List<string> log = new List<string>();
    static void Out(string s) { Console.WriteLine(s); }

    static void Part(string name, Action a)
    {
        Out("== " + name);
        try { a(); }
        catch (InterpreterException e) { Out("!! " + e.GetType().Name + ": " + e.DecoratedMessage); }
        catch (Exception e) { Out("!! " + e.GetType().Name + ": " + e.Message); }
    }

    static Script NewScript()
    {
        Script script = new Script(CoreModules.Preset_SoftSandbox | CoreModules.LoadMethods | CoreModules.Json);
        script.Options.DebugPrint = s => Out(s);
        Dictionary<string, string> resources = new Dictionary<string, string> {
            { "util", "local util = {} function util.twice(x) return x * 2 end return util" },
            { "game", File.ReadAllText("game.lua") } };
        script.Options.ScriptLoader = new UnityAssetsScriptLoader(resources);
        ((ScriptLoaderBase)script.Options.ScriptLoader).ModulePaths = new string[] { "?", "?.lua" };
        return script;
    }

    static int Main(string[] args)
    {
#if NEW
        if (Environment.GetEnvironmentVariable("LUA52") == "1") Script.DefaultOptions.LanguageVersion = LuaVersion.Lua52;
#endif
        Part("register", () =>
        {
            UserData.RegisterAssembly();
            UserData.RegisterType<Element>();
            UserData.RegisterType<EventArgs>();
            UserData.RegisterExtensionType(typeof(HeroExtensions));
            Script.GlobalOptions.CustomConverters.SetScriptToClrCustomConversion(DataType.Table, typeof(Vec),
                v => new Vec((float)v.Table.Get("x").Number, (float)v.Table.Get("y").Number));
            Script.GlobalOptions.CustomConverters.SetClrToScriptCustomConversion<Vec>(v => DynValue.NewString(v.ToString()));
            Out("registered " + UserData.IsTypeRegistered<Hero>() + " " + Script.VERSION + " " + Script.LUA_VERSION);
        });

        Script script = NewScript();
        Hero hero = new Hero("Ada");
        Part("globals", () =>
        {
            script.Globals["hero"] = hero;
            script.Globals["Hero"] = typeof(Hero);
            script.Globals["Element"] = UserData.CreateStatic<Element>();
            script.Globals["add"] = (Func<int, int, int>)((a, b) => a + b);
            script.Globals["log"] = (Action<string>)(s => log.Add(s));
            script.Globals["pack2"] = DynValue.NewCallback((ctx, a) => DynValue.NewTuple(a[0], DynValue.NewNumber(a.Count), DynValue.NewString(a.AsType(0, "pack2", DataType.Number).Number.ToString())));
            script.Globals["config"] = new Dictionary<string, object> { { "speed", 3 }, { "name", "x" }, { "list", new int[] { 1, 2 } } };
            hero.Died += (o, e) => Out("C# saw Died");
            Out(script.DoString("return add(2, 3), pack2(7, 8)").ToPrintString());
        });

        Part("game.lua", () => script.DoString("require 'game'"));
        Part("values", () =>
        {
            DynValue r = script.DoString("return 3, 2.5, 'x', {1, 2, 3}, {a = 1, b = 2.5}, 10 / 2, math.floor(7 / 2), 2^53");
            foreach (DynValue v in r.Tuple) { object o = v.ToObject(); Out(v.Type + " " + v.ToPrintString() + " -> " + (o == null ? "null" : o.GetType().Name)); }
            Out("int " + r.Tuple[0].ToObject<int>() + ", list " + string.Join(",", r.Tuple[3].ToObject<List<int>>()) + ", number " + r.Tuple[5].Number + " " + r.Tuple[5].CastToString());
            Dictionary<string, object> d = r.Tuple[4].ToObject<Dictionary<string, object>>();
            Out(string.Join(", ", d.OrderBy(p => p.Key).Select(p => p.Key + "=" + p.Value.GetType().Name)));
            Table t = new Table(script); t[1] = "one"; t["k"] = 5; t.Append(DynValue.NewNumber(2));
            Out("table " + t.Length + " " + t.Get("k").Number + " " + t.Get(2).ToPrintString() + " " + DynValue.FromObject(script, new[] { 1.5, 2 }).Table.Length);
            Out("json " + JsonTableConverter.TableToJson(JsonTableConverter.JsonToTable("{\"a\":[1,2.5,null],\"b\":{\"c\":true}}", script)));
        });

        Part("call", () =>
        {
            script.DoString("function scale(x, k) return x * (k or 2) end function many() return 1, 'two', nil end");
            Out(script.Call(script.Globals["scale"], 21).Number + " " + script.Call(script.Globals.Get("scale"), DynValue.NewNumber(2), DynValue.NewNumber(5)).ToPrintString());
            Out(script.Globals.Get("many").Function.Call().ToPrintString() + " " + script.Globals.Get("scale").Function.GetDelegate<double>()(4));
            Out(script.Call(script.Globals["missing"]).ToPrintString());
        });

        Part("coroutines", () =>
        {
            DynValue f = script.DoString("return function(n) for i = 1, n do coroutine.yield(i * i) end return 'done' end");
            DynValue co = script.CreateCoroutine(f);
            Out(co.Coroutine.Resume(3).ToPrintString() + " " + co.Coroutine.State + " " + co.Coroutine.Resume().ToPrintString());
            f = script.DoString("return function() for i = 1, 5 do coroutine.yield(i * i) end return 'done' end");
            Out(string.Join(",", script.CreateCoroutine(f).Coroutine.AsTypedEnumerable().Take(3).Select(v => v.ToPrintString())));
            DynValue busy = script.CreateCoroutine(script.DoString("return function() local x = 0 for i = 1, 3000 do x = x + i end return x end"));
            busy.Coroutine.AutoYieldCounter = 1000;
            int resumes = 0; DynValue last = null;
            do { last = busy.Coroutine.Resume(); resumes++; } while (busy.Coroutine.State == CoroutineState.ForceSuspended);
            Out("auto-yield: more than one resume " + (resumes > 1) + ", result " + last.ToPrintString());
            co.Coroutine.Resume(); co.Coroutine.Resume(); co.Coroutine.Resume();
        });

        Part("errors", () =>
        {
            string[] codes = { "hero:Fail()", "hero:FailLua()", "local t = nil; return t.x", "return 1 +", "error({code = 7})", "error('plain')", "hero:Hit('hard')", "hero:Missing()", "return #5", "return {} < {}", "hero.Health = 'full'", "return ('x'):rep(1e9):len()" };
            foreach (string code in codes)
                try { Out("ok " + script.DoString(code, null, "errors").ToPrintString()); }
                catch (ScriptRuntimeException e) { Out("runtime: " + e.DecoratedMessage + (e.InnerException != null ? " [" + e.InnerException.GetType().Name + "]" : "")); }
                catch (SyntaxErrorException e) { Out("syntax: " + e.DecoratedMessage); }
                catch (Exception e) { Out("other " + e.GetType().Name + ": " + e.Message); }
        });

        Part("bytecode", () =>
        {
            MemoryStream ms = new MemoryStream();
            script.Dump(script.LoadString("return 6 * 7"), ms);
            ms.Position = 0;
            Out("dump " + (ms.Length > 0) + " " + script.Call(script.LoadStream(ms)).Number);
            if (!File.Exists("../dump-2.0.0.bin") && Script.VERSION.StartsWith("2.")) File.WriteAllBytes("../dump-2.0.0.bin", ms.ToArray());
            Out("bytecode of 2.0.0: " + script.Call(script.LoadStream(new MemoryStream(File.ReadAllBytes("../dump-2.0.0.bin")))).Number);
        });

        Part("hardwire", () =>
        {
            UserData.RegisterType(new Wired.StatsDescriptor());
            script.Globals["stats"] = new Stats();
            Out(script.DoString("stats.Level = stats.Level + 1 return stats:Add(2, 3), stats.Level").ToPrintString());
        });

        Part("debuggers", () =>
        {
            MoonSharpVsCodeDebugServer server = new MoonSharpVsCodeDebugServer(41912);
            server.Start();
            server.AttachToScript(script, "game");
#if !NEW
            server.Current = script;
#endif
            Out("vscode attached " + server.GetAttachedDebuggersByIdAndName().Count() + " enabled " + script.DebuggerEnabled);
            Out(script.DoString("return scale(4)").ToPrintString());
            server.Detach(script);
            server.Dispose();
#if !NEW
            RemoteDebuggerService remote = new RemoteDebuggerService();
            remote.Attach(script, "game", false);
            Out("remote " + remote.HttpUrlStringLocalHost.StartsWith("http://127.0.0.1"));
            remote.Dispose();
#endif
        });
        Out("log: " + string.Join("|", log));
        More.Run();
        return 0;
    }
}

public class Stats { public int Level { get; set; } public int Add(int a, int b) { return a + b; } }
