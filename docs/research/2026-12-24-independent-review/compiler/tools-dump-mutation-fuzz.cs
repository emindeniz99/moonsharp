// Support tool, not a repro: dumps 8 small programs with Script.Dump, changes 1 to 3 bytes or cuts the dump,
// loads it with Script.LoadStream in a new Script, runs it on a thread with a 3 s limit, and then checks that the
// Script still runs a small program. Counts the outcomes by exception type. Args: <first seed> <last seed>.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using MoonSharp.Interpreter;

class P {
  static string[] Seeds = {
    "local s = 0 for i = 1, 10 do if i % 2 == 0 then goto c end s = s + i ::c:: end return s",
    "local t = {} for i = 1, 3 do t[i] = function() i = i + 1 return i end end return t[1]() + t[2]()",
    "local function fib(n) if n < 2 then return n end return fib(n-1) + fib(n-2) end return fib(10)",
    "local t = setmetatable({}, {__index = function(_, k) return k .. '!' end}) return t.x .. t[1]",
    "local a = {x = {y = {z = 1}}} a.x.y.z = a.x.y.z + 1 local s = '' for k, v in pairs({10, 20, 30}) do s = s .. k .. '=' .. v end return s .. a.x.y.z",
    "local function f(...) local a, b = ... return select('#', ...), a, b, ... end local t = {f(1, 2, 3)} return #t, table.concat(t, ','), string.format('%5.2f', 3.14159), ('abc'):upper()",
    "local co = coroutine.wrap(function(a) local b = coroutine.yield(a + 1) return b * 2 end) local x = co(1) local y = co(10) return x + y, pcall(error, 'e')",
    "local s = 0 local i = 0 while i < 5 do i = i + 1 s = s + i end repeat i = i - 1 until i < 2 for j = 10, 1, -3 do s = s + j end return s, i, 1 < 2, 'a' .. 1, -s, not s, #'abc', s == 1, s ~= 1, s <= 2 and 1 or 2",
  };
  static int Main(string[] args) {
    int seedFrom = int.Parse(args[0]), seedTo = int.Parse(args[1]);
    var counts = new SortedDictionary<string, int>();
    var examples = new Dictionary<string, string>();
    Action<string, string> note = (k, ex) => { counts[k] = counts.TryGetValue(k, out var c) ? c + 1 : 1; if (!examples.ContainsKey(k)) examples[k] = ex; };
    var dumps = new List<byte[]>();
    foreach (var src in Seeds) { var s = new Script(); var f = s.LoadString(src); var ms = new MemoryStream(); s.Dump(f, ms); dumps.Add(ms.ToArray()); }
    for (int seed = seedFrom; seed < seedTo; seed++) {
      var rnd = new Random(seed);
      int which = rnd.Next(dumps.Count);
      byte[] d = (byte[])dumps[which].Clone();
      string desc;
      int mode = rnd.Next(10);
      if (mode == 0) { int cut = rnd.Next(8, d.Length); d = d.Take(cut).ToArray(); desc = $"seed {seed} prog {which} cut {cut}"; }
      else { int n = rnd.Next(1, 4); desc = $"seed {seed} prog {which}"; for (int i = 0; i < n; i++) { int p = rnd.Next(13, d.Length); byte b = (byte)(mode < 5 ? rnd.Next(256) : (d[p] ^ (1 << rnd.Next(8)))); desc += $" [{p}]={b}"; d[p] = b; } }
      Console.Error.WriteLine(desc); Console.Error.Flush();
      string result = null; Exception err = null;
      var script = new Script();
      string phase = "load";
      var th = new Thread(() => {
        try {
          DynValue f;
          try { f = script.LoadStream(new MemoryStream(d)); }
          catch (InterpreterException e) { result = "load: clean " + e.GetType().Name; return; }
          catch (Exception e) { result = "load: " + e.GetType().Name; err = e; return; }
          phase = "run"; try { script.Call(f); result = "run: ok"; }
          catch (InterpreterException e) { result = "run: clean " + e.GetType().Name; }
          catch (Exception e) { result = "run: " + e.GetType().Name; err = e; }
          // Is the script still usable?
          try { var v = script.DoString("local t = {} for i = 1, 10 do t[i] = i end return #t + (function(a) return a end)(5)"); if (v.Number != 15) result += " | script broken: wrong result"; }
          catch (Exception e) { result += " | script broken: " + e.GetType().Name; if (err == null) err = e; }
        } catch (Exception e) { result = "outer " + e.GetType().Name; err = e; }
      }, 16 * 1024 * 1024);
      th.IsBackground = true; th.Start();
      if (!th.Join(3000)) { note("HANG or long loop (3 s) in " + phase, desc); continue; }
      note(result, desc + (err != null ? " :: " + err.Message.Split('\n')[0] + " @ " + (err.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim() : ""));
    }
    foreach (var kv in counts) Console.WriteLine($"{kv.Value,6}  {kv.Key}\n          e.g. {examples[kv.Key]}");
    return 0;
  }
}
