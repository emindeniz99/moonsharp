using System; using MoonSharp.Interpreter;
public class Ix { public string log = ""; public int this[int i] { get { return i * 10; } set { log += i + "=" + value + ";"; } } public string this[int i, int j] { get { return i + ":" + j; } set { log += i + ":" + j + "=" + value + ";"; } } }
class P { static void Main(){ UserData.RegisterType<Ix>(); var s=new Script(); var o = new Ix(); s.Globals["o"]=o;
 foreach (var c in new[]{ "local function f() return 1, 2 end; return o[f()]", "local function f() return 1, 2 end; local i = f(); return o[i]", "local function f() return 1, 2 end; o[f()] = 5", "local function f(...) return o[...] end; return f(1, 2)", "local function f(...) o[...] = 7 end; f(1, 2)", "local function f() return 1, 2 end; return o[(f())]", "local t = setmetatable({}, {__index = function(_, k) return o[k] end}); local function f() return 1, 2 end; return t[f()]" })
   Console.WriteLine(c + "  => " + H.Run(() => H.S(s.DoString(c))) + "  log=" + o.log); } }
