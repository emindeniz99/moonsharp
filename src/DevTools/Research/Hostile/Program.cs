using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Loaders;
using MoonSharp.Interpreter.Serialization;

// Runs hostile scripts and says what each did to its host: see README.md. run.py starts it again after a crash.
//   hostile cases  <stackKB> <limitMs> <first> <count> <file>            cases of a file, "--- name" before each
//   hostile monkey <stackKB> <limitMs> <first seed> <count> <monkey.lua> random library calls, one script per seed
//   hostile dump   <stackKB> <limitMs> <first seed> <count> <file.lua>...  dumps of the files with changed bytes
//   hostile source <stackKB> <limitMs> <first seed> <count> <file.lua>...  the files with changed text, compiled only
static class P
{
    class Loader : ScriptLoaderBase
    {
        public readonly Dictionary<string, string> Files = new Dictionary<string, string>();
        public Loader() { ModulePaths = new[] { "?" }; }
        public override bool ScriptFileExists(string name) { return Files.ContainsKey(name); }
        public override object LoadFile(string file, Table globals)
        {
            string text;
            if (Files.TryGetValue(file, out text)) return text;
            throw new FileNotFoundException(file);
        }
    }

    public class Node : List<Node> { }

    // What a host may do with the values a script gives it.
    public class Host
    {
        public static int TakeNode(Node n) { return n.Count; }
        public static int TakeDict(Dictionary<object, object> d) { return d.Count; }
        public static int TakeList(List<object> d) { return d.Count; }
        public static int TakeArr(object[] d) { return d.Length; }
        public static int TakeStr(string d) { return d == null ? 0 : d.Length; }
        public static int TakeObj(object d) { return 1; }
        public static int TakeInt(int d) { return d; }
        public static object CallBack(Closure c) { return c.Call(); }
        public static object CallBackD(Func<object> c) { return c(); }
        public static string Json(Table t) { return MoonSharp.Interpreter.Serialization.Json.JsonTableConverter.TableToJson(t); }
        public static string Ser(Table t) { return t.Serialize(); }
        public static string SerV(DynValue t) { return t.SerializeValue(); }
        public static string Dbg(DynValue t) { return t.ToDebugPrintString(); }
        public static string Prn(DynValue t) { return t.ToPrintString(); }
        public static string TS(DynValue t) { return t.ToString(); }
        public static int[] Arr = new int[3];
        public static int[,] Grid = new int[2, 2];
        public static List<int> Numbers = new List<int> { 1, 2 };
        public static Dictionary<string, int> Map = new Dictionary<string, int> { { "a", 1 } };
        public static AttributeTargets Flags = AttributeTargets.Class;
        public static event Action Ev;
        public static byte Small { get; set; }
        public static DateTime Date = new DateTime(2000, 1, 1);
        public int this[int i] { get { return i; } set { } }
        public static void Fire() { if (Ev != null) Ev(); }
        public static int Params(params object[] a) { return a.Length; }
        public static int Over(int a) { return 1; }
        public static int Over(string a) { return 2; }
        public static int Over(double a, int b = 3) { return 3; }
        public static void Ref(ref int a, out string b) { b = "b"; a++; }
        public static T Generic<T>(T a) { return a; }
        public static object ToObj(DynValue t) { return t.ToObject(); }
    }

    static int s_Limit;

    static Script NewScript(Stopwatch clock)
    {
        var s = new Script(CoreModules.Preset_Complete | CoreModules.Int64);
        s.Options.ScriptLoader = new Loader();
        s.Options.DebugPrint = x => { };
        s.Options.Stdin = new MemoryStream(new byte[] { 49, 10 });
        s.Options.Stdout = s.Options.Stderr = Stream.Null;
        s.Globals["Host"] = typeof(Host);
        s.Globals["arm"] = (Action)clock.Restart; // the time limit counts from here
        s.Options.InterruptHandler = n => clock.ElapsedMilliseconds > s_Limit;
        return s;
    }

    /// <summary>Runs one script and prints name, class, milliseconds and result or message.</summary>
    static void Run(string name, Script s, Stopwatch clock, Func<DynValue> action)
    {
        string kind, detail = "";
        int depth = Depth(new Script());
        clock.Restart();

        try { detail = Show(action()); kind = "OK"; }
        catch (ScriptInterruptedException) { kind = "INTERRUPTED"; }
        catch (InterpreterException ex) { kind = ex is SyntaxErrorException ? "SYNTAX" : "ERROR"; detail = ex.DecoratedMessage ?? ex.Message; }
        catch (Exception ex) { kind = "CLR:" + ex.GetType().Name; detail = ex.Message + " " + ex.StackTrace; }

        long ms = clock.ElapsedMilliseconds;
        if (ms > s_Limit + 1000) kind = "LATE+" + kind;

        // The Script and new ones must still work, and no call may be left in the count of nested calls.
        clock.Restart();
        try
        {
            if (s.DoString("local c = coroutine.wrap(function(a) return (coroutine.yield(a)) end) c(1) return c(select(2, pcall(function() return 3 end)))").Number != 3)
                kind = "WRONG+" + kind;
            if (Math.Abs(Depth(new Script()) - depth) > 20) kind = "NESTING+" + kind;
        }
        catch (Exception ex) { kind = "BROKEN+" + kind; detail += " | afterwards: " + ex.Message; }

        Console.WriteLine("=" + name + "\t" + kind + "\t" + ms + "\t" + Cut(detail));
        Console.Out.Flush();
    }

    static int Depth(Script s)
    {
        return (int)s.DoString("local d = 0 local function f(m) d = d + 1 return (string.gsub(m, '.', f)) end pcall(f, 'a') return d").Number;
    }

    static string Show(DynValue v)
    {
        if (v.Type != DataType.Tuple) return v.Type == DataType.String && v.String.Length > 1000 ? "<string " + v.String.Length + ">" : v.ToPrintString();
        var sb = new StringBuilder();
        for (int i = 0; i < Math.Min(6, v.Tuple.Length); i++) sb.Append(i > 0 ? " | " : "").Append(Show(v.Tuple[i]));
        return sb.ToString();
    }

    static string Cut(string s)
    {
        s = s.Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ').Replace('\0', '0');
        return s.Length > 300 ? s.Substring(0, 200) + "..." + s.Substring(s.Length - 90) : s;
    }

    static void Case(string prelude, string part)
    {
        int end = part.IndexOf('\n');
        string code = prelude + part.Substring(end + 1);
        var clock = new Stopwatch();
        Script s = NewScript(clock);

        // "--@file name" starts the text of a module.
        for (int at; (at = code.LastIndexOf("--@file ", StringComparison.Ordinal)) >= 0; code = code.Substring(0, at))
        {
            int line = code.IndexOf('\n', at);
            ((Loader)s.Options.ScriptLoader).Files[code.Substring(at + 8, line - at - 8).Trim()] = code.Substring(line + 1);
        }

        Run(part.Substring(0, end).Trim(), s, clock, () => s.DoString(code, null, "t"));
    }

    static void Monkey(int seed, string code)
    {
        var clock = new Stopwatch();
        Script s = NewScript(clock);
        s.Globals["SEED"] = seed;
        s.Globals["ROUNDS"] = 3000;
        s.Globals["TRACE"] = Environment.GetEnvironmentVariable("TRACE") != null;
        s.Globals["TRACEF"] = (Action<string>)(x => { Console.WriteLine("  " + Cut(x)); Console.Out.Flush(); });
        Run(seed.ToString(), s, clock, () => s.DoString(code, null, "m"));
    }

    static void Dump(int seed, string code)
    {
        var random = new Random(seed);
        var clock = new Stopwatch();
        Script s = NewScript(clock);
        var ms = new MemoryStream();
        s.Dump(s.LoadString(code), ms, random.Next(2) == 0);
        byte[] dump = ms.ToArray();

        for (int i = random.Next(1, 5); i > 0; i--)
        {
            int at = random.Next(12, dump.Length);
            switch (random.Next(4))
            {
                case 0: dump[at] = (byte)random.Next(256); break;
                case 1: dump[at] ^= (byte)(1 << random.Next(8)); break;
                case 2: dump[at] = new byte[] { 0, 1, 0x7f, 0x7e, 0x80, 0xff }[random.Next(6)]; break;
                default: dump[at] = dump[random.Next(12, dump.Length)]; break;
            }
        }

        s.Globals["D"] = "MoonSharp_dump_b64::" + Convert.ToBase64String(dump);
        Run(seed.ToString(), s, clock, () => s.DoString("local f, e = load(D) if not f then return 'not loaded' end pcall(f) return 'ran'"));
    }

    static readonly string[] s_Pieces = "( ) [ ] { } [[ ]] [==[ ]==] -- --[[ \" ' \\ \\x \\u{ \\u{d800} \\z \\300 \\0 . .. ... , ; : :: = == ~= < <= + - * / % ^ # # ! | ${ 0x 1e 0x1p 1e999 .5 1..2 08 \0 \r \n \u00e9 \ufeff and break do else elseif end false for function goto if in local nil not or repeat return then true until while x x: x. x() 'a' _ENV".Split(' ');

    static void Source(int seed, string code)
    {
        var random = new Random(seed);
        var text = new StringBuilder(code);

        for (int i = random.Next(1, 6); i > 0; i--)
        {
            if (text.Length == 0) text.Append('x');
            int at = random.Next(text.Length), n = Math.Min(random.Next(1, 40), text.Length - at);
            switch (random.Next(5))
            {
                case 0: text.Remove(at, n); break;
                case 1: text.Insert(random.Next(text.Length), text.ToString(at, n)); break;
                case 2: text[at] = (char)random.Next(128); break;
                case 3: text.Length = at + 1; break;
                default: text.Insert(at, " " + s_Pieces[random.Next(s_Pieces.Length)] + " "); break;
            }
        }

        var clock = new Stopwatch();
        Script s = NewScript(clock);
        s.Globals["S"] = text.ToString();
        Run(seed.ToString(), s, clock, () => s.DoString("local f = load(S) if f then f = load(string.dump(f)) end return f and 'loaded' or 'not loaded'"));
    }

    static int Main(string[] args)
    {
        Script.DefaultOptions.BinaryChunks = BinaryChunks.Allowed; // these programs load what string.dump and Script.Dump give
        UserData.RegisterType<Host>();
        UserData.RegisterType<AttributeTargets>();
        UserData.RegisterType<int[]>();
        UserData.RegisterType<int[,]>();
        UserData.RegisterType<List<int>>();
        UserData.RegisterType<Dictionary<string, int>>();
        UserData.RegisterType<DateTime>();
        UserData.RegisterType<EventArgs>();
        int stack = int.Parse(args[1]) * 1024, first = int.Parse(args[3]), count = int.Parse(args[4]);
        s_Limit = int.Parse(args[2]);
        string text = File.ReadAllText(args[5]);
        string[] parts = ("\n" + text).Split(new[] { "\n--- " }, StringSplitOptions.None);

        if (args[0] == "cases")
            count = Math.Min(count, parts.Length - first);

        for (int i = first; i < first + count; i++)
        {
            int k = i;
            Action run = args[0] == "cases" ? () => Case(parts[0].Replace('\n', ' ') + "\n", parts[k])
                : args[0] == "monkey" ? () => Monkey(k, text)
                : args[0] == "source" ? () => Source(k, File.ReadAllText(args[5 + k % (args.Length - 5)]))
                : (Action)(() => Dump(k, File.ReadAllText(args[5 + k % (args.Length - 5)])));
            Console.WriteLine(">" + i + " " + (args[0] == "cases" ? parts[i].Substring(0, parts[i].IndexOf('\n')) : i.ToString()));
            Console.Out.Flush();
            var thread = new Thread(() => run(), stack);
            thread.Start();
            thread.Join();
        }

        Console.WriteLine("DONE");
        return 0;
    }
}
