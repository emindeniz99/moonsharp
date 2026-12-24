using System; using MoonSharp.Interpreter;
class P { static void Main() {
  UserData.RegisterType<int[]>(); UserData.RegisterType<int[,]>();
  var a = new[] { 10, 20, 30 }; var g = new int[2, 2] { { 1, 2 }, { 3, 4 } }; var s = new Script(); s.Globals["a"] = a; s.Globals["g"] = g;
  Console.WriteLine(Environment.Version + " " + System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture);
  Console.WriteLine("a[0/0]      -> " + H.Run(() => H.S(s.DoString("return a[0/0]"))));
  Console.WriteLine("a[0/0] = 99 -> " + H.Run(() => H.S(s.DoString("a[0/0] = 99"))) + "   a[0] is now " + a[0]);
  Console.WriteLine("g[0/0, 1]   -> " + H.Run(() => H.S(s.DoString("return g[0/0, 1]"))));
  Console.WriteLine("a[1e300]    -> " + H.Run(() => H.S(s.DoString("return a[1e300]"))));
  Console.WriteLine("a['nan'+0]  -> " + H.Run(() => H.S(s.DoString("return a[tonumber('nan')]"))));
} }
