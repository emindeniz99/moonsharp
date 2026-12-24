using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using MoonSharp.Interpreter;

// What a Script keeps of the chunks it compiled, per chunk and by part, and what loading costs as it grows.
static class P
{
    const BindingFlags All = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    static object Get(object o, string name) { return o.GetType().GetField(name, All).GetValue(o); }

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
                Measure(functions, mode, functions == 40 ? count / 10 : count);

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

    static void Measure(int functions, string mode, int count)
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

        object code = Get(Get(s, "m_ByteCode"), "Code");
        int instructions = ((IList)code).Count;
        s.DoString("input = 1");
        long start = Heap();
        double firstMs = 0, lastMs = 0;
        var sw = new Stopwatch();
        for (int i = 0; i < count; i++)
        {
            sw.Restart();
            // A copy of the text: the array above must not stand for what the Script keeps.
            DynValue f = mode == "source" ? s.LoadString(new string(((string)chunks[i]).ToCharArray()), null, "c" + i)
                : s.LoadStream(new MemoryStream((byte[])chunks[i]), null, "c" + i);
            s.Call(f);
            double ms = sw.Elapsed.TotalMilliseconds;
            if (i < count / 10) firstMs += ms; else if (i >= count - count / 10) lastMs += ms;
        }
        instructions = ((IList)code).Count - instructions;
        long full = Heap();
        sw.Restart(); GC.Collect(); double gc = sw.Elapsed.TotalMilliseconds;

        // Take the parts away one by one.
        var sources = (IList)Get(s, "m_Sources");
        foreach (object src in sources)
        {
            foreach (string field in new[] { "<Code>k__BackingField", "<Lines>k__BackingField" })
                src.GetType().GetField(field, All).SetValue(src, null);
        }
        long noText = Heap();
        foreach (object src in sources) ((IList)Get(src, "<Refs>k__BackingField")).Clear();
        FieldInfo location = ((IList)code)[0].GetType().GetField("SourceCodeRef", All);
        foreach (object instruction in (IList)code) location.SetValue(instruction, null);
        long noLocations = Heap();
        FieldInfo cache = ((IList)code)[0].GetType().GetField("Cache", All);
        foreach (object instruction in (IList)code) cache.SetValue(instruction, null);
        long noCaches = Heap();

        double n = count;
        Console.WriteLine("{0,2} functions, {1,-22}: {2,6:0} characters, {3,5:0} instructions; kept {4,7:0} bytes = text {5,6:0} + locations {6,6:0} + caches {7,5:0} + code {8,6:0}; load and run {9:0.000} ms first, {10:0.000} last; full GC {11:0.0} ms",
            functions, mode, text / n, instructions / n, (full - start) / n, (full - noText) / n, (noText - noLocations) / n, (noLocations - noCaches) / n, (noCaches - start) / n,
            firstMs / (count / 10), lastMs / (count / 10), gc);
        GC.KeepAlive(s); GC.KeepAlive(chunks);
    }
}
