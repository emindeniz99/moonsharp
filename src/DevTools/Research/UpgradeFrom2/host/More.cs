// The second part of the host: what the first left out.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Interop;
using MoonSharp.Interpreter.Loaders;
using MoonSharp.Interpreter.Platforms;
using MoonSharp.Interpreter.REPL;
using MoonSharp.Interpreter.Serialization;

[MoonSharpModule(Namespace = "game")]
public class GameModule
{
    [MoonSharpModuleMethod]
    public static DynValue clamp(ScriptExecutionContext ctx, CallbackArguments args)
    {
        double v = args.AsType(0, "clamp", DataType.Number).Number, lo = args.AsType(1, "clamp", DataType.Number).Number;
        int hi = args.AsInt(2, "clamp");
        return DynValue.NewNumber(Math.Max(lo, Math.Min(hi, v)));
    }
    [MoonSharpModuleMethod]
    public static DynValue text(ScriptExecutionContext ctx, CallbackArguments args)
    {
        return DynValue.NewString(args.AsStringUsingMeta(ctx, 0, "text") + "/" + args.Count + "/" + (ctx.GetScript() != null) + "/" + args[0].Type);
    }
    [MoonSharpModuleConstant] public const double gravity = 9.81;
    [MoonSharpModuleConstant] public const string title = "Game";
}

public class Unregistered { public int X = 7; public int Twice(int v) { return v * 2; } }
public class Real { public int Hidden = 1; public int Shown { get { return 2; } } }
public class RealProxy { Real r; public RealProxy(Real r) { this.r = r; } public int Shown { get { return r.Shown * 10; } } }

public class Bag : IUserDataType
{
    Dictionary<string, DynValue> d = new Dictionary<string, DynValue>();
    public DynValue Index(Script script, DynValue index, bool isDirectIndexing) { DynValue v; return d.TryGetValue(index.ToPrintString(), out v) ? v : DynValue.NewString("none:" + index.Type + ":" + isDirectIndexing); }
    public bool SetIndex(Script script, DynValue index, DynValue value, bool isDirectIndexing) { d[index.ToPrintString()] = value; return true; }
    public DynValue MetaIndex(Script script, string metaname) { return metaname == "__len" ? DynValue.NewCallback((c, a) => DynValue.NewNumber(d.Count)) : null; }
}

public class Money
{
    public int Cents;
    public Money(int c) { Cents = c; }
    public static Money operator +(Money a, Money b) { return new Money(a.Cents + b.Cents); }
    public static Money operator *(Money a, int k) { return new Money(a.Cents * k); }
    public static Money operator -(Money a) { return new Money(-a.Cents); }
    public static bool operator ==(Money a, Money b) { return a.Cents == b.Cents; }
    public static bool operator !=(Money a, Money b) { return a.Cents != b.Cents; }
    public static bool operator <(Money a, Money b) { return a.Cents < b.Cents; }
    public static bool operator >(Money a, Money b) { return a.Cents > b.Cents; }
    public override bool Equals(object o) { return o is Money && ((Money)o).Cents == Cents; }
    public override int GetHashCode() { return Cents; }
    public override string ToString() { return Cents + "c"; }
    [MoonSharpUserDataMetamethod("__concat")] public static string Concat(Money a, string s) { return a + s; }
    [MoonSharpUserDataMetamethod("__len")] public int Length() { return Cents; }
}

public class Settings { public int Width; public string Name { get; set; } public float Scale { get; set; } public List<int> Sizes { get; set; } }

class Counter : IDebugger
{
    public int Actions, Lines; int last = -1;
    public DebuggerCaps GetDebuggerCaps() { return DebuggerCaps.CanDebugSourceCode; }
    public void SetDebugService(DebugService debugService) { }
    public void SetSourceCode(SourceCode sourceCode) { }
    public void SetByteCode(string[] byteCode) { }
    public bool IsPauseRequested() { return true; }
    public bool SignalRuntimeException(ScriptRuntimeException ex) { Console.WriteLine("debugger saw: " + ex.Message); return false; }
    public DebuggerAction GetAction(int ip, SourceRef sourceref) { Actions++; if (sourceref != null && sourceref.FromLine != last) { last = sourceref.FromLine; Lines++; } return new DebuggerAction() { Action = DebuggerAction.ActionType.StepIn }; }
    public void SignalExecutionEnded() { }
#if NEW
    public void Update(WatchType watchType, IEnumerable<WatchItem> items, int stackFrameIndex) { }
#else
    public void Update(WatchType watchType, IEnumerable<WatchItem> items) { }
#endif
    public List<DynamicExpression> GetWatchItems() { return new List<DynamicExpression>(); }
    public void RefreshBreakpoints(IEnumerable<SourceRef> refs) { }
}

static class More
{
    static void Out(string s) { Console.WriteLine(s); }
    static void Part(string name, Action a)
    {
        Out("== " + name);
        try { a(); }
        catch (InterpreterException e) { Out("!! " + e.GetType().Name + ": " + e.DecoratedMessage); }
        catch (Exception e) { Out("!! " + e.GetType().Name + ": " + e.Message); }
    }
    static void L(Func<string> f)
    {
        try { Out(f()); }
        catch (InterpreterException e) { Out("!! " + e.GetType().Name + ": " + e.DecoratedMessage); }
        catch (Exception e) { Out("!! " + e.GetType().Name + ": " + e.Message); }
    }
    static string Try(Script s, string code)
    {
        try { return s.DoString(code).ToPrintString(); }
        catch (InterpreterException e) { return "ERROR " + e.DecoratedMessage; }
        catch (Exception e) { return "EXCEPTION " + e.GetType().Name + ": " + e.Message; }
    }

    public static void Run()
    {
        Part("static helpers", () =>
        {
            L(() => Script.RunString("return 1 + 1").ToPrintString());
            File.WriteAllText("one.lua", "return ... , 'file'");
            L(() => Script.RunFile("one.lua").ToPrintString());
            Script s = new Script();
            L(() => s.DoFile("one.lua").ToPrintString() + " " + s.LoadFile("one.lua").Type + " " + s.DoStream(new MemoryStream(System.Text.Encoding.UTF8.GetBytes("return 5"))).ToPrintString());
            L(() => Try(s, "return type(io), type(os.exit), type(debug), type(dofile), type(loadfile), type(require), type(package.path), type(load)"));
            L(() => Try(s, "local f = io.open('one.lua') local t = f:read('*a') f:close() return #t, io.write ~= nil, type(io.lines), os.getenv('NO_SUCH_VARIABLE')"));
            L(() => Try(s, "return debug.traceback('x'):sub(1, 1), type(debug.getinfo), type(debug.sethook), type(string.dump)"));
        });
        Part("module", () =>
        {
            Script s = new Script();
            s.Globals.RegisterModuleType<GameModule>();
            L(() => Try(s, "return game.clamp(15, 0, 10), game.clamp(-1, 0, 10), game.gravity, game.title, game.text(5), game.text('a', 2)"));
            L(() => Try(s, "return game.clamp('x', 0, 10)") + " | " + Try(s, "return game.clamp(1, 0)") + " | " + Try(s, "return game.clamp(1, 0, 2.5)"));
        });
        Part("policy and proxy", () =>
        {
            Script s = new Script();
            try { s.Globals["u"] = new Unregistered(); } catch (Exception e) { Out("unregistered object: " + e.GetType().Name + ": " + e.Message); }
            L(() => "unregistered: " + Try(s, "return u.X"));
            UserData.RegistrationPolicy = InteropRegistrationPolicy.Automatic;
            s.Globals["u"] = new Unregistered();
            L(() => "automatic: " + Try(s, "return u.X, u:Twice(4)"));
            UserData.RegistrationPolicy = InteropRegistrationPolicy.Default;
            UserData.RegisterProxyType<RealProxy, Real>(r => new RealProxy(r));
            s.Globals["r"] = new Real();
            L(() => "proxy: " + Try(s, "return r.Shown") + " | " + Try(s, "return r.Hidden"));
            UserData.RegisterType<Bag>(); UserData.RegisterType<Money>();
            s.Globals["bag"] = new Bag(); s.Globals["Money"] = typeof(Money);
            L(() => "bag: " + Try(s, "bag.a = 1 bag[2] = 'two' return bag.a, bag[2], bag.zz, bag[3.0], #bag"));
            L(() => "money: " + Try(s, "local a, b = Money.__new(150), Money.__new(50) return (a + b).Cents, (a * 2).Cents, (-a).Cents, a == b, a ~= b, a < b, a > b, a == Money.__new(150), tostring(a), a .. '!', #a"));
            L(() => "money errors: " + Try(s, "return Money.__new(1) + 1") + " | " + Try(s, "return Money.__new(1) < 1") + " | " + Try(s, "return Money.__new(1.5).Cents"));
            foreach (InteropAccessMode mode in new[] { InteropAccessMode.Reflection, InteropAccessMode.LazyOptimized, InteropAccessMode.Preoptimized, InteropAccessMode.HideMembers })
            {
                UserData.UnregisterType<Unregistered>(); UserData.RegisterType<Unregistered>(mode);
                s.Globals["u"] = new Unregistered();
                L(() => mode + ": " + Try(s, "return u.X, u:Twice(4)"));
            }
        });
        Part("options", () =>
        {
            Script s = new Script(CoreModules.Preset_HardSandbox);
            L(() => "hard sandbox: " + Try(s, "return type(load), type(require), type(os), type(io), type(coroutine), type(string), type(math), type(table), type(json), type(dynamic), type(pcall), type(setmetatable)"));
            s = new Script(CoreModules.Preset_Default);
            s.Options.UseLuaErrorLocations = true;
            L(() => "lua locations: " + Try(s, "local t = nil\nreturn t.x"));
            s.Options.ColonOperatorClrCallbackBehaviour = ColonOperatorBehaviour.TreatAsDotOnUserData;
            s.Options.CheckThreadAccess = true;
            s.Options.TailCallOptimizationThreshold = 100;
            s.PerformanceStats.Enabled = true;
            s.DoString("local function loop(n) if n == 0 then return 'deep' end return loop(n - 1) end r = loop(100000)");
            L(() => "tail calls: " + s.Globals.Get("r").String + ", stats " + (s.PerformanceStats.GetPerformanceLog().Length > 0));
            L(() => "recursion: " + Try(s, "local function f(n) return 1 + f(n + 1) end return f(1)").Substring(0, 40));
            Exception fromThread = null;
            Thread t = new Thread(() => { try { s.DoString("return 1"); } catch (Exception e) { fromThread = e; } });
            t.Start(); t.Join();
            L(() => "other thread: " + (fromThread == null ? "ran" : fromThread.GetType().Name));
            L(() => "platform: " + Script.GlobalOptions.Platform.GetType().Name + " " + Script.GlobalOptions.Platform.GetPlatformName().Split('.')[0] + " aot " + Script.GlobalOptions.Platform.IsRunningOnAOT());
            Script.GlobalOptions.Platform = new LimitedPlatformAccessor();
            L(() => "limited: " + Try(new Script(), "return os.getenv('PATH'), pcall(io.open, 'one.lua')"));
            Script.GlobalOptions.Platform = new StandardPlatformAccessor();
            Script.WarmUp();
        });
        Part("tables from C#", () =>
        {
            Script s = new Script();
            Table t = s.DoString("return {10, 20, 30, name = 'n', [1.5] = 'f', [true] = 'b', nested = {1}}").Table;
            L(() => t.Length + " " + t.Keys.Count() + " " + t.Get(1).Number + " " + t[2] + " " + t["name"] + " " + t.Get(1.5).String + " " + t.Get(DynValue.True).String + " " + t.Get("nested", 1) + " " + t.RawGet("zz") + " " + (t.Get("zz") == DynValue.Nil));
            L(() => string.Join(" ", t.Pairs.Take(3).Select(p => p.Key.ToObject().GetType().Name + "=" + p.Value.ToObject().GetType().Name)));
            t.Set(1, DynValue.Nil); t.Remove(2); t.Append(DynValue.NewNumber(40)); t.CollectDeadKeys();
            L(() => t.Length + " " + t.Values.Count() + " " + (t.OwnerScript == s) + " " + (t.MetaTable == null) + " " + t.Get(4).ToPrintString());
            Settings set = new Settings();
            try { new PropertyTableAssigner<Settings>().AssignObject(set, s.DoString("return {Width = 800, Name = 'win', Scale = 1.5}").Table); } catch (Exception e) { Out("assigner: " + e.GetType().Name + ": " + e.Message); }
            L(() => "assigner: " + set.Width + " " + set.Name + " " + set.Scale);
            L(() => "serialize: " + s.DoString("return {1, 'a', x = {y = true}}").Table.Serialize().Replace("\n", " ").Replace("\t", "").Replace("\r", ""));
            DynValue o = null; try { o = ObjectValueConverter.SerializeObjectToDynValue(s, new Settings { Width = 3, Name = "q", Sizes = new List<int> { 1 } }); } catch (Exception e) { Out("object: " + e.GetType().Name + ": " + e.Message); }
            L(() => "object: " + o.Table.Get("Width").ToPrintString() + " " + o.Table.Get("Name").ToPrintString() + " " + o.Table.Get("Scale").ToPrintString() + " " + o.Table.Get("Sizes").Type);
            DynValue n = DynValue.NewNumber(3);
            L(() => "dynvalue: " + n.ToString() + " " + n.ToDebugPrintString() + " " + n.CastToString() + " " + DynValue.NewNumber(2.5).CastToNumber() + " " + DynValue.NewString("12").CastToNumber() + " " + DynValue.NewString("x").CastToBool() + " " + DynValue.Nil.IsNil() + " " + DynValue.NewNumber(1).Equals(DynValue.NewNumber(1.0)) + " " + DynValue.FromObject(s, 5L).Type + " " + DynValue.FromObject(s, 'c').Type + " " + DynValue.FromObject(s, (object)null).Type + " " + DynValue.FromObject(s, 1.5m).Type);
            L(() => "to object: " + DynValue.NewNumber(3).ToObject<float>() + " " + DynValue.NewNumber(3.7).ToObject<int>() + " " + DynValue.NewString("7").ToObject<string>() + " " + DynValue.NewNumber(300).ToObject<byte>() + " " + DynValue.NewBoolean(true).ToObject<bool>());
        });
        Part("callbacks", () =>
        {
            Script s = new Script();
            s.Globals["later"] = DynValue.NewCallback((c, a) => DynValue.NewTailCallReq(a[0], DynValue.NewNumber(5)));
            s.Globals["pause"] = DynValue.NewCallback((c, a) => DynValue.NewYieldReq(new[] { DynValue.NewString("paused") }));
            s.Globals["callme"] = DynValue.NewCallback((c, a) => c.Call(a[0], DynValue.NewNumber(2)));
            s.Globals["meta"] = DynValue.NewCallback((c, a) => c.GetMetamethod(a[0], "__index") ?? DynValue.NewString("no meta"));
            s.Globals["vararg"] = (Func<object[], int>)(xs => xs.Length);
            s.Globals["objs"] = (Func<object, object, string>)((x, y) => (x == null ? "null" : x.GetType().Name) + "," + (y == null ? "null" : y.GetType().Name));
            s.Globals["tbl"] = (Func<Table, int>)(x => x.Length);
            s.Globals["dict"] = (Func<Dictionary<string, object>, string>)(x => string.Join(",", x.OrderBy(p => p.Key).Select(p => p.Key + ":" + p.Value.GetType().Name)));
            s.Globals["list"] = (Func<List<object>, string>)(x => string.Join(",", x.Select(v => v.GetType().Name)));
            s.Globals["arr"] = (Func<int[], int>)(x => x.Sum());
            s.Globals["floats"] = (Func<float, double, decimal, string>)((f, d, m) => f + " " + d + " " + m);
            s.Globals["ints"] = (Func<byte, short, long, uint, string>)((b, sh, l, u) => b + " " + sh + " " + l + " " + u);
            s.Globals["str"] = (Func<string, string>)(x => x == null ? "null" : "'" + x + "'");
            s.Globals["chr"] = (Func<char, string>)(x => "char " + x);
            s.Globals["flag"] = (Func<bool, string>)(x => "bool " + x);
            foreach (string code in new[] { "return later(function(x) return x + 1 end)", "return coroutine.wrap(function() return pause() end)()", "return callme(function(x) return x * 3 end)", "return meta({})",
                "return vararg(1, 2, 3)", "return objs(1, 1.5)", "return objs('s', {})", "return objs(nil, function() end)", "return tbl({1, 2})", "return dict({a = 1, b = 'x', c = 1.5, d = {1}})", "return list({1, 'a', true, 2.5})",
                "return arr({1, 2, 3})", "return arr({1.5, 2})", "return floats(1, 2, 3)", "return floats(1.5, 2.5, 3.5)", "return ints(1, 2, 3, 4)", "return ints(300, 2, 3, 4)", "return ints(1, 2, 3, -1)", "return ints(1.7, 2, 3, 4)",
                "return str(5)", "return str(nil)", "return str(true)", "return chr('abc')", "return chr(65)", "return flag(nil)", "return flag(0)", "return flag('x')", "return tbl(5)", "return str({})" })
                L(() => code.Substring(7) + " -> " + Try(s, code));
        });
        Part("debugger interface", () =>
        {
            Script s = new Script();
            Counter c = new Counter();
            s.AttachDebugger(c);
            s.DebuggerEnabled = true;
            s.DoString("local x = 0\nfor i = 1, 10 do\n  x = x + i\nend\nreturn x");
            L(() => "one action for each instruction: " + (c.Actions > 40) + ", lines seen: " + c.Lines);
            L(() => Try(s, "error('seen')"));
        });
        Part("repl", () =>
        {
            ReplInterpreter repl = new ReplInterpreter(new Script()) { HandleDynamicExprs = true, HandleClassicExprsSyntax = true };
            L(() => repl.Evaluate("x = 5") + "|" + repl.Evaluate("=x * 2").ToPrintString() + "|" + repl.Evaluate("?x + 1").ToPrintString() + "|" + repl.ClassicPrompt);
        });
    }
}
