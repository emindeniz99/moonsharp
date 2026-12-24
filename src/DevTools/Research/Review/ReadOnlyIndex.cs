using System; using MoonSharp.Interpreter;
public class Ix { public int this[int i] { get { return i * 10; } set { } } }
class P { static void Main() {
  UserData.RegisterType<Ix>(); UserData.RegisterType<int[]>(); var s = new Script(); var o = new Ix(); var d = UserData.GetDescriptorForObject(o);
  foreach (var n in new[] { 1.0, 30.0, 1e6 }) { var v = d.Index(s, o, DynValue.NewNumber(n), false); Console.Write("Index(" + n + ") = " + v.Number + " ReadOnly=" + v.ReadOnly + ";  "); try { v.Assign(DynValue.NewNumber(5)); Console.WriteLine("Assign ok"); } catch (Exception e) { Console.WriteLine("Assign: " + e.GetType().Name + ": " + e.Message); } }
  var arr = new[] { 7 }; var ad = UserData.GetDescriptorForObject(arr); var e0 = ad.Index(s, arr, DynValue.NewNumber(0), false); Console.WriteLine("array element ReadOnly=" + e0.ReadOnly);
} }
