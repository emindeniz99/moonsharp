// What it shows: an extension method registered after an overloaded method was first called wins
// exactly once, then the stale cache entry of the old choice wins again, in every Script.
// OverloadedMethodMemberDescriptor.Resolve skips its cache for the call that notices the new
// extension version, but keeps the old entries and adds the new one behind them.
//
// Expected: after RegisterExtensionType every o:F(1) calls the extension F(int), as it does when
//           the extension type is registered before the first call ("registered first" line).
// Actual:
//   registered first : ext F(int) | ext F(int) | ext F(int)
//   before           : F(string) | F(string)
//   after            : ext F(int) | F(string) | F(string)
//   after, new script: F(string) | F(string)
using System;
using MoonSharp.Interpreter;

public class C1 { public string F(string s) { return "F(string)"; } public string F(bool b) { return "F(bool)"; } }
public static class Ext1 { public static string F(this C1 c, int i) { return "ext F(int)"; } }
public class C2 { public string F(string s) { return "F(string)"; } public string F(bool b) { return "F(bool)"; } }
public static class Ext2 { public static string F(this C2 c, int i) { return "ext F(int)"; } }

public static class Program
{
    static string R(Script s) { return s.DoString("return o:F(1)").String; }

    public static void Main()
    {
        UserData.RegisterType<C1>(); UserData.RegisterType<C2>();

        UserData.RegisterExtensionType(typeof(Ext2));
        var s0 = new Script(); s0.Globals["o"] = new C2();
        Console.WriteLine("registered first : " + R(s0) + " | " + R(s0) + " | " + R(s0));

        var s = new Script(); s.Globals["o"] = new C1();
        Console.WriteLine("before           : " + R(s) + " | " + R(s));
        UserData.RegisterExtensionType(typeof(Ext1));
        Console.WriteLine("after            : " + R(s) + " | " + R(s) + " | " + R(s));
        var s2 = new Script(); s2.Globals["o"] = new C1();
        Console.WriteLine("after, new script: " + R(s2) + " | " + R(s2));
    }
}
