using System; using System.Diagnostics; using MoonSharp.Interpreter;
class P { static void Main() {
  var s = new Script(CoreModules.Preset_SoftSandbox | CoreModules.LoadMethods); s.MemoryLimit = 64 << 20;
  var sw = Stopwatch.StartNew();
  try { var r = s.DoString("local src = 'local function f() end ' .. ('f()'):rep(3e6) return #src, pcall(load, src)"); Console.WriteLine(r.ToString()); foreach (var v in r.Tuple) Console.WriteLine("  " + v.ToString().Substring(0, Math.Min(80, v.ToString().Length))); }
  catch (Exception e) { Console.WriteLine("EXC " + e.GetType().Name + ": " + e.Message); }
  Console.WriteLine("seconds " + sw.Elapsed.TotalSeconds.ToString("F1") + ", peak working set MB " + (Process.GetCurrentProcess().PeakWorkingSet64 >> 20));
} }
