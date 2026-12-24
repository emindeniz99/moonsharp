using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

public enum Color { Red, Green, Blue }
[Flags] public enum Fl { A = 1, B = 2, C = 4 }

public class Box<T1, T2, T3>
{
    public int N;
    public int Prop { get; set; }
    public string Name => typeof(T1).Name + typeof(T2).Name + typeof(T3).Name;
    public string F(int a) => "int";
    public string F(string a) => "string";
    public string F(double a, double b) => "dd";
    public string F(bool a) => "bool";
    public string F(Table t) => "table";
    public string F(Box<T1, T2, T3> b) => "box";
    public string F() => "none";
    public string G(params int[] xs) => "p" + xs.Length;
    public string H(int a, int b = 5) => "h" + (a + b);
    public static string S(int a) => "s" + a;
    public static Box<T1, T2, T3> operator +(Box<T1, T2, T3> a, Box<T1, T2, T3> b) => new Box<T1, T2, T3> { N = a.N + b.N };
    public int this[int i] { get { return N + i; } set { N = i * value; } }
    public event EventHandler Ev;
    public void Fire() { Ev?.Invoke(this, EventArgs.Empty); }
    public Color C { get; set; }
    public Fl Flags { get; set; }
    public List<int> L() => new List<int> { 1, 2, 3 };
    public int Sum(List<int> l) => l.Sum();
    public int Cb(Func<int, int> f) => f(20) + 1;
}
public static class Ext
{
    public static string X<T1, T2, T3>(this Box<T1, T2, T3> b, int k) => "x" + k;
    public static string F<T1, T2, T3>(this Box<T1, T2, T3> b, int k, int l, int m) => "ext3";
}

public static class P
{
    static readonly Type[] Pool = { typeof(int), typeof(string), typeof(double), typeof(long), typeof(byte), typeof(char), typeof(bool), typeof(object), typeof(float), typeof(short), typeof(DateTime), typeof(Guid) };
    const string Code = @"
        local o, o2 = ...
        local r = {}
        r[#r+1] = o:F(1); r[#r+1] = o:F('a'); r[#r+1] = o:F(1.5, 2); r[#r+1] = o:F(true); r[#r+1] = o:F({}); r[#r+1] = o:F(o2); r[#r+1] = o:F()
        r[#r+1] = o:G(); r[#r+1] = o:G(1,2,3); r[#r+1] = o:H(1); r[#r+1] = o:H(1, 2); r[#r+1] = o.S(4)
        o.N = 3; o2.N = 4; r[#r+1] = (o + o2).N; r[#r+1] = o[2]; o[5] = 2; r[#r+1] = o.N
        local n = 0; local h = function() n = n + 1 end; o.Ev.add(h); o:Fire(); o:Fire(); o.Ev.remove(h); o:Fire(); r[#r+1] = n
        o.C = Color.Blue; r[#r+1] = tostring(o.C); o.Prop = 9; r[#r+1] = o.Prop
        r[#r+1] = o:X(7); r[#r+1] = o:F(1,2,3); r[#r+1] = o:Sum({1,2,3}); r[#r+1] = o:Cb(function(x) return x * 2 end)
        r[#r+1] = #o:L(); r[#r+1] = o.Name
        for i = 1, #r do r[i] = tostring(r[i]) end
        return table.concat(r, ' ')";
    public static void Main(string[] a)
    {
        int threads = 8, rounds = a.Length > 0 ? int.Parse(a[0]) : 250;
        var mode = a.Length > 1 ? (InteropAccessMode)Enum.Parse(typeof(InteropAccessMode), a[1]) : InteropAccessMode.Default;
        UserData.RegisterType<Color>(); UserData.RegisterType<EventArgs>(); UserData.RegisterExtensionType(typeof(Ext));
        var errors = new ConcurrentDictionary<string, int>(); int ok = 0;
        var combos = (from x in Pool from y in Pool from z in Pool select typeof(Box<,,>).MakeGenericType(x, y, z)).ToArray();
        for (int round = 0; round < rounds; round++)
        {
            Type t = combos[round % combos.Length];
            var barrier = new Barrier(threads);
            var ts = new List<Thread>();
            for (int i = 0; i < threads; i++)
            {
                var th = new Thread(() =>
                {
                    barrier.SignalAndWait();
                    try
                    {
                        UserData.RegisterType(t, mode);
                        var s = new Script();
                        s.Globals["Color"] = UserData.CreateStatic<Color>();
                        var o = Activator.CreateInstance(t); var o2 = Activator.CreateInstance(t);
                        var f = s.LoadString(Code);
                        for (int k = 0; k < 3; k++)
                        {
                            string r = s.Call(f, o, o2).String;
                            string name = t.GetGenericArguments()[0].Name + t.GetGenericArguments()[1].Name + t.GetGenericArguments()[2].Name;
                            string expect = "int string dd bool table box none p0 p3 h6 h3 s4 7 5 10 2 Blue 9 x7 ext3 6 41 3 " + name;
                            if (r != expect) errors.AddOrUpdate("WRONG: " + r.Replace(name, "<name>"), 1, (kk, v) => v + 1); else Interlocked.Increment(ref ok);
                        }
                    }
                    catch (Exception e) { errors.AddOrUpdate(e.GetType().Name + ": " + e.Message + " @ " + (e.StackTrace ?? "").Split('\n').Skip(0).Take(3).Aggregate("", (x, y) => x + y.Trim() + " | "), 1, (kk, v) => v + 1); }
                });
                th.Start(); ts.Add(th);
            }
            foreach (var th in ts) th.Join();
        }
        Console.WriteLine($"mode={mode} ok={ok} errors={errors.Values.Sum()}");
        foreach (var e in errors.OrderByDescending(x => x.Value).Take(12)) Console.WriteLine($"  {e.Value}x {e.Key}");
    }
}
