// What it shows: a multi-dimensional array that reaches a script (a field, a property, a method
// result, DynValue.FromObject) throws ArgumentException in the host. pcall does not catch it.
// Every array is an IList, so ClrToScriptConversions sends it to ConvertIListToTable, whose
// list[i] only works for one dimension. ScriptToClr refuses such arrays (GetArrayRank() == 1).
//
// Expected: a script error such as "cannot convert clr type System.Int32[,]" (what an unregistered
//           type gives), or a userdata.
// Actual:
//   field read in pcall: host exception ArgumentException: Array was not a one-dimensional array.
//   FromObject        : host exception ArgumentException: Array was not a one-dimensional array.
using System;
using MoonSharp.Interpreter;

public class Grid { public int[,] Cells = new int[2, 2]; public int[][] Jagged = { new[] { 1, 2 }, new[] { 3 } }; }

public static class Program
{
    public static void Main()
    {
        UserData.RegisterType<Grid>();
        var s = new Script(); s.Globals["g"] = new Grid();
        Console.WriteLine("jagged works      : " + s.DoString("return #g.Jagged, g.Jagged[1][2]").Tuple[1].ToPrintString());
        try { Console.WriteLine("field read in pcall: " + s.DoString("return pcall(function() return g.Cells end)").Tuple[0].ToPrintString()); }
        catch (InterpreterException e) { Console.WriteLine("field read in pcall: script error " + e.Message); }
        catch (Exception e) { Console.WriteLine("field read in pcall: host exception " + e.GetType().Name + ": " + e.Message); }
        try { Console.WriteLine("FromObject        : " + DynValue.FromObject(s, new int[2, 2]).Type); }
        catch (InterpreterException e) { Console.WriteLine("FromObject        : script error " + e.Message); }
        catch (Exception e) { Console.WriteLine("FromObject        : host exception " + e.GetType().Name + ": " + e.Message); }
    }
}
