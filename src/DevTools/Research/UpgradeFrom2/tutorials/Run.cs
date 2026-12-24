using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Tutorials;

static class Run
{
    static int Main(string[] args)
    {
        string[] skip = { "DebuggerDemo", "CoroutinesFromCSharp" };
        Console.SetIn(new StringReader(""));
#if NEW
        if (Environment.GetEnvironmentVariable("LUA52") == "1")
            MoonSharp.Interpreter.Script.DefaultOptions.LanguageVersion = MoonSharp.Interpreter.LuaVersion.Lua52;
#endif
        foreach (Type t in typeof(TutorialAttribute).Assembly.GetTypes().Where(t => t.GetCustomAttributes(typeof(TutorialAttribute), false).Any()).OrderBy(t => t.Name, StringComparer.Ordinal))
            foreach (MethodInfo m in t.GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public).Where(m => m.GetCustomAttributes(typeof(TutorialAttribute), false).Any()).OrderBy(m => m.Name, StringComparer.Ordinal))
            {
                if (args.Length > 0 && !(t.Name + "." + m.Name).Contains(args[0])) continue;
                Console.WriteLine("=== " + t.Name + "." + m.Name);
                if (skip.Contains(m.Name)) { Console.WriteLine("(skipped)"); continue; }
                try
                {
                    object o = m.Invoke(null, new object[0]);
                    if (m.ReturnType != typeof(void)) Console.WriteLine("-> " + o);
                }
                catch (TargetInvocationException e)
                {
                    Console.WriteLine("!! " + e.InnerException.GetType().Name + ": " + e.InnerException.Message);
                }
            }
        return 0;
    }
}
