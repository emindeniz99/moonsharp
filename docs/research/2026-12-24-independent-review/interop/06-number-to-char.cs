// What it shows: a number given for a char parameter, field or property becomes the first
// character of its decimal text: 65 arrives as '6', -1 as '-', 0.5 as '0'. No error, wrong data.
// (ScriptToClrConversions: a number for a "string subtype" is formatted, then ConvertString
// takes str[0].) A two-character string also loses its tail silently ('AB' -> 'A').
//
// Expected: an error ("cannot convert a number to a clr type System.Char"), as for bool, or the
//           character with that code (65 -> 'A').
// Actual:   C(65) = '6' (54) | C(-1) = '-' (45) | C(0.5) = '0' (48) | field = 6
using System;
using MoonSharp.Interpreter;

public class Chars { public char Field; public string C(char c) { return "'" + c + "' (" + (int)c + ")"; } }

public static class Program
{
    public static void Main()
    {
        UserData.RegisterType<Chars>();
        var s = new Script(); s.Globals["o"] = new Chars();
        Console.WriteLine("C(65) = " + s.DoString("return o:C(65)").String + " | C(-1) = " + s.DoString("return o:C(-1)").String
            + " | C(0.5) = " + s.DoString("return o:C(0.5)").String + " | field = " + s.DoString("o.Field = 65; return o.Field").ToPrintString());
    }
}
