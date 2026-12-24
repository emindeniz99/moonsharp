// Support tool, not a repro: replays random Set/nil/Remove/Append/CollectDeadKeys/NextKey calls on Table through
// the public C# API and checks every step against a small model (values, insertion order with dead keys,
// Length is a border). Console project, net8.0, referencing MoonSharp.Interpreter.dll. Args: <seeds> <ops per seed>.
// Result on this branch: 3000 seeds x 400 operations, no difference.
using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter;

class P {
  class Slot { public object Key; public double? Val; }
  static string KS(object k) => k is double d ? "n:" + d.ToString("R") : "s:" + k;
  static DynValue DK(object k) => k is double d ? DynValue.NewNumber(d) : DynValue.NewString((string)k);
  static int Main(string[] args) {
    int seeds = int.Parse(args[0]); int ops = int.Parse(args[1]);
    for (int seed = 0; seed < seeds; seed++) {
      var rnd = new Random(seed);
      var s = new Script(CoreModules.None);
      var t = new Table(s);
      var order = new List<Slot>();
      var log = new List<string>();
      int range = new[]{6, 12, 40, 300, 6000}[rnd.Next(5)];
      Func<object> rk = () => {
        int c = rnd.Next(20);
        if (c < 12) return (double)rnd.Next(1, range);
        if (c < 14) return (double)rnd.Next(-3, 3);
        if (c < 17) return "k" + rnd.Next(8);
        if (c < 18) return rnd.Next(4) + 0.5;
        if (c < 19) return (double)(range + rnd.Next(5000));
        return Math.Pow(2, 31 + rnd.Next(3)) * (rnd.Next(2) == 0 ? 1 : -1);
      };
      Action purge = () => order.RemoveAll(x => x.Val == null);
      Action<object, double?> set = (k, v) => {
        var sl = order.FirstOrDefault(x => KS(x.Key) == KS(k));
        if (v == null) { if (sl != null) sl.Val = null; return; }
        if (sl == null) { order.Add(new Slot { Key = k, Val = v }); purge(); }
        else { bool dead = sl.Val == null; sl.Val = v; if (dead) purge(); }
      };
      try {
      for (int op = 0; op < ops; op++) {
        int c = rnd.Next(100);
        if (c < 50) { var k = rk(); double v = rnd.Next(1000); log.Add($"set {KS(k)} {v}"); t.Set(DK(k), DynValue.NewNumber(v)); set(k, v); }
        else if (c < 70) { var k = rk(); log.Add($"nil {KS(k)}"); t.Set(DK(k), DynValue.Nil); set(k, null); }
        else if (c < 78) { var k = rk(); log.Add($"rem {KS(k)}"); bool r = t.Remove(DK(k)); var sl = order.FirstOrDefault(x => KS(x.Key) == KS(k)); bool exp = sl != null && sl.Val != null; if (sl != null) order.Remove(sl); if (r != exp) throw new Exception("Remove returned " + r); }
        else if (c < 80) { log.Add("collect"); t.CollectDeadKeys(); purge(); }
        else if (c < 86) { double v = rnd.Next(1000); int len = t.Length; log.Add($"append {v} at {len+1}"); t.Append(DynValue.NewNumber(v)); set((double)(len + 1), v); }
        else if (c < 90) { // traversal with clearing through NextKey
          log.Add("trav-clear");
          var expect = order.Where(x => x.Val != null).Select(x => KS(x.Key)).ToList();
          var got = new List<string>(); DynValue k = DynValue.Nil; int guard = 0;
          while (true) { var p = t.NextKey(k); if (p == null) throw new Exception("NextKey null (invalid key) after " + got.Count); if (p.Value.Key.IsNil()) break; k = p.Value.Key; got.Add(k.Type == DataType.Number ? "n:" + k.Number.ToString("R") : "s:" + k.String);
            if (rnd.Next(2) == 0) { t.Set(k, DynValue.Nil); order.First(x => KS(x.Key) == got[got.Count-1]).Val = null; }
            if (++guard > 100000) throw new Exception("NextKey loop"); }
          if (!expect.SequenceEqual(got)) throw new Exception("traversal: expect " + string.Join(",", expect) + " got " + string.Join(",", got));
        }
        else if (c < 92) { var k = (double)rnd.Next(1, range); if (order.Any(x => KS(x.Key) == KS(k) && x.Val != null)) { double v = rnd.Next(1000); log.Add($"upd {KS(k)}"); t.Set((int)k, DynValue.NewNumber(v)); set(k, v);} }
        // check
        var exp2 = order.Where(x => x.Val != null).ToList();
        var pairs = t.Pairs.ToList();
        var gk = pairs.Select(p => p.Key.Type == DataType.Number ? "n:" + p.Key.Number.ToString("R") : "s:" + p.Key.String).ToList();
        if (!exp2.Select(x => KS(x.Key)).SequenceEqual(gk)) throw new Exception("order: expect " + string.Join(",", exp2.Select(x => KS(x.Key))) + " got " + string.Join(",", gk));
        for (int i = 0; i < exp2.Count; i++) if (pairs[i].Value.Number != exp2[i].Val) throw new Exception("value of " + gk[i]);
        foreach (var x in order) { var g = t.Get(DK(x.Key)); if (x.Val == null ? !g.IsNil() : g.Number != x.Val) throw new Exception("get " + KS(x.Key)); }
        int L = t.Length;
        if (L < 0 || (L > 0 && t.Get(L).IsNil()) || !t.Get(L + 1).IsNil()) throw new Exception("length " + L + " is not a border");
        if (L > 0 && t.Get(1).IsNil()) throw new Exception("len>0 but t[1] nil");
      }
      } catch (Exception e) {
        Console.WriteLine($"SEED {seed} range {range}: {e.GetType().Name}: {e.Message}");
        Console.WriteLine(string.Join("\n", log.Skip(Math.Max(0, log.Count - 40))));
        if (args.Length > 2) Console.WriteLine(e.StackTrace);
        return 1;
      }
    }
    Console.WriteLine("ok");
    return 0;
  }
}
