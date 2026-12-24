using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using MoonSharp.Interpreter;

// What a Script keeps of the chunks it loaded, those that are held and those that are not, and what loading costs as it grows.
static class P
{
    static long Heap()
    {
        for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
        return GC.GetTotalMemory(true);
    }

    // A rule module as a backend delivers it: tables, conditions, calls. The number makes every chunk different.
    static string Module(int id, int functions)
    {
        var sb = new StringBuilder("local M = {}\n");
        for (int f = 0; f < functions; f++)
            sb.Append("function M.rule").Append(f).Append("(player, offers)\n")
              .Append("  local best, score = nil, ").Append(id).Append("\n")
              .Append("  for i = 1, #offers do\n    local o = offers[i]\n")
              .Append("    if o.enabled and player.level >= (o.min_level or 1) then\n")
              .Append("      local s = o.weight * 2 + player.level - i\n")
              .Append("      if s > score then best, score = o.id .. '_").Append(id).Append("', s end\n")
              .Append("    end\n  end\n  return { offer = best, score = score }\nend\n");
        return sb.Append("return M").ToString();
    }

    static int Main(string[] args)
    {
        int count = args.Length > 0 ? int.Parse(args[0]) : 2000;
        Script warm = new Script(CoreModules.Preset_SoftSandbox);
        for (int i = 0; i < 300; i++) warm.DoString(Module(i, 4));

        Console.WriteLine("{0} chunks each, {1}", count, Type.GetType("Mono.Runtime") != null ? "Mono" : ".NET " + Environment.Version);

        foreach (int functions in new[] { 0, 1, 4, 40 })
            foreach (string mode in new[] { "source", "dump", "dump without locations" })
                foreach (bool hold in new[] { true, false })
                    Measure(functions, mode, functions == 40 ? count / 10 : count, hold);

        // The other way: a Script for each chunk.
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < 300; i++) new Script(CoreModules.Preset_SoftSandbox).DoString(Module(i, 4));
        double each = sw.Elapsed.TotalMilliseconds / 300;
        sw.Restart();
        for (int i = 0; i < 300; i++) warm.DoString(Module(i, 4));
        Console.WriteLine("a new Script per chunk (4 functions): {0:0.000} ms, one Script: {1:0.000} ms", each, sw.Elapsed.TotalMilliseconds / 300);
        long before = Heap();
        var scripts = new Script[200];
        for (int i = 0; i < scripts.Length; i++) scripts[i] = new Script(CoreModules.Preset_SoftSandbox);
        Console.WriteLine("an empty Script: {0} bytes", (Heap() - before) / scripts.Length);
        GC.KeepAlive(scripts);
        return 0;
    }

    static void Measure(int functions, string mode, int count, bool hold)
    {
        Script s = new Script(CoreModules.Preset_SoftSandbox);
        var chunks = new object[count];
        long text = 0;
        for (int i = 0; i < count; i++)
        {
            string source = functions == 0 ? "return " + i + " + input" : Module(i, functions);
            text += source.Length;
            if (mode == "source") { chunks[i] = source; continue; }
            var compiler = new Script(CoreModules.Preset_SoftSandbox);
            var ms = new MemoryStream();
            compiler.Dump(compiler.LoadString(source), ms, mode == "dump");
            chunks[i] = ms.ToArray();
        }

        s.DoString("input = 1");
        var held = new DynValue[count];
        long start = Heap(), counted = s.MeasureMemory();
        double firstMs = 0, lastMs = 0;
        var sw = new Stopwatch();
        for (int i = 0; i < count; i++)
        {
            sw.Restart();
            // A copy of the text: the array above must not stand for what the Script keeps.
            DynValue f = mode == "source" ? s.LoadString(new string(((string)chunks[i]).ToCharArray()), null, "c" + i)
                : s.LoadStream(new MemoryStream((byte[])chunks[i]), null, "c" + i);
            s.Call(f);
            if (hold) s.Globals[i] = held[i] = f;
            double ms = sw.Elapsed.TotalMilliseconds;
            if (i < count / 10) firstMs += ms; else if (i >= count - count / 10) lastMs += ms;
        }
        long full = Heap();
        counted = s.MeasureMemory() - counted;
        sw.Restart(); GC.Collect(); double gc = sw.Elapsed.TotalMilliseconds;

        double n = count;
        Console.WriteLine("{0,2} functions, {1,-22} {2,-7}: {3,6:0} characters; kept {4,7:0} bytes, counted {5,7:0}; load and run {6:0.000} ms first, {7:0.000} last; full GC {8:0.0} ms",
            functions, mode, hold ? "held" : "dropped", text / n, (full - start) / n, counted / n, firstMs / (count / 10), lastMs / (count / 10), gc);
        GC.KeepAlive(s); GC.KeepAlive(chunks); GC.KeepAlive(held);
    }
}
