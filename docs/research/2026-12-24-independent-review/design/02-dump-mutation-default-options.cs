// Design review probe 2: a script with the default options (Preset_Default, BinaryChunks.Allowed) loads a
// dump whose text was changed in one or two places, through its own load(), inside pcall.
// Expected: every damaged dump gives nil plus a message, or a Lua error that pcall catches.
// Actual (4000 mutations, seed 1): 89 CLR exceptions reach the host past pcall
//   (72 IndexOutOfRangeException, 13 NullReferenceException, 2 InvalidCastException, 2 NotImplementedException)
//   and 16 InternalErrorException.
// Build as probe 1.
using System; using System.Collections.Generic; using System.IO; using System.Linq; using MoonSharp.Interpreter;
static class P { static void Main() {
  var s0 = new Script(); var fn = s0.DoString("return function(a) local t = {1,2,3} local s = 0 for i=1,#t do s = s + t[i] * a end if s > 3 then return tostring(s) .. 'x' end return s end");
  s0.Globals["fn"]=fn; string od = s0.DoString("return string.dump(fn)").String; Console.WriteLine("dump chars " + od.Length + " head " + od.Substring(0,24)); char[] orig = od.ToCharArray();
  var rnd = new Random(1); var counts = new SortedDictionary<string,int>(); string firstBad = null;
  for (int n = 0; n < 4000; n++) {
    char[] b = (char[])orig.Clone(); int k = 1 + rnd.Next(2); for (int j = 0; j < k; j++) b[rnd.Next(b.Length)] = orig[rnd.Next(orig.Length)];
    var s = new Script(); s.Options.InterruptHandler = c => c > 200000; 
    // through the script's own load, as a downloaded script would do it
    s.Globals["raw"] = DynValue.NewString(new string(b));
    string key;
    try { var r = s.DoString("local f, e = load(raw) if not f then return 'loaderr' end local ok, v = pcall(f, 2) return ok and 'ran' or 'luaerr'"); key = r.String; }
    catch (InterpreterException e) { key = "Interp:" + e.GetType().Name; }
    catch (Exception e) { key = "ESCAPED " + e.GetType().Name; if (firstBad == null) firstBad = e.ToString().Split('\n').Take(4).Aggregate((a, c) => a + "\n" + c); }
    counts[key] = counts.TryGetValue(key, out int v0) ? v0 + 1 : 1;
  }
  foreach (var kv in counts) Console.WriteLine(kv.Value + "\t" + kv.Key); Console.WriteLine(firstBad);
} }
