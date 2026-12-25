using System;
using System.IO;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Loaders;

static class P
{
    // How many functions got register code, and why the others did not.
    static void RegisterStats()
    {
        const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
        Type type = typeof(Script).Assembly.GetType("MoonSharp.Interpreter.Tree.RegisterCompiler");
        Console.Error.WriteLine("register code: " + type.GetField("s_Compiled", any).GetValue(null));
        foreach (var f in (System.Collections.Generic.Dictionary<string, int>)type.GetField("s_Fallbacks", any).GetValue(null))
            Console.Error.WriteLine("stack code: " + f.Value + " " + f.Key);
    }

    static int Main(string[] args)
    {
        if (args.Length < 1)
        {
            Console.Error.WriteLine("usage: msrun <file.lua> [args...]");
            return 64;
        }
        // Modules next to the script's working directory, as the stock lua finds them ("./?.lua").
        Script.DefaultOptions.ScriptLoader = new FileSystemScriptLoader { ModulePaths = new[] { "?.lua", "?" } };
        // LUA_VERSION=5.5 runs the file as Lua 5.5 (ScriptOptions.LanguageVersion).
        var s = new Script(CoreModules.Preset_Complete,
            Environment.GetEnvironmentVariable("LUA_VERSION") == "5.5" ? LuaVersion.Lua55 : LuaVersion.Lua52);
        s.Options.UseLuaErrorLocations = Environment.GetEnvironmentVariable("LUA_LOCATIONS") == "1";
        // MS_DUMPS=1 lets load take what string.dump gave, as the stock lua does.
        if (Environment.GetEnvironmentVariable("MS_DUMPS") == "1") s.Options.BinaryChunks = BinaryChunks.Allowed;
        int tailCalls;
        if (int.TryParse(Environment.GetEnvironmentVariable("TAIL_CALLS"), out tailCalls))
            s.Options.TailCallOptimizationThreshold = tailCalls;
        s.Options.RegisterVm = Environment.GetEnvironmentVariable("REGISTER_VM") != "0";
        if (Environment.GetEnvironmentVariable("LUAU") == "1") s.Options.LuauFeatures = LuauFeatures.All;
        var argt = new Table(s);
        argt[0] = args[0];
        for (int i = 1; i < args.Length; i++) argt[i] = args[i];
        s.Globals["arg"] = argt;
        if (Environment.GetEnvironmentVariable("REGISTER_STATS") == "1") AppDomain.CurrentDomain.ProcessExit += (o, e) => RegisterStats();
        try
        {
            // MS_BYTES=1 reads the file as bytes, one in each char, as the stock lua holds a source: the
            // official test suite has literals that are no UTF-8.
            if (Environment.GetEnvironmentVariable("MS_BYTES") == "1")
                s.DoString(File.ReadAllText(args[0], System.Text.Encoding.GetEncoding("iso-8859-1")), null, args[0]);
            else
                s.DoFile(args[0]);
            Console.Out.Flush();
            return 0;
        }
        catch (InterpreterException ex)
        {
            Console.Out.Flush();
            Console.Error.WriteLine("MSERR " + ex.GetType().Name + ": " + (ex.DecoratedMessage ?? ex.Message));

            // MS_STACK=1 lists the calls that led there: a failed assert inside a helper names only the helper.
            if (Environment.GetEnvironmentVariable("MS_STACK") == "1" && ex.CallStack != null)
                foreach (var frame in ex.CallStack)
                    Console.Error.WriteLine("  at " + frame.Name + " " + (frame.Location != null ? frame.Location.FormatLocation(s) : "[clr]"));
            return 1;
        }
        catch (Exception ex)
        {
            Console.Out.Flush();
            Console.Error.WriteLine("MSCRASH " + ex.GetType().FullName + ": " + ex.Message);
            Console.Error.WriteLine(ex.StackTrace);
            return 2;
        }
    }
}
