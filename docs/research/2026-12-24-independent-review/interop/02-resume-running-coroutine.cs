// What it shows: resuming a coroutine that is not suspended (the running one, the main one, or a
// "normal" one that resumed the current one) fails as it must, but also marks that coroutine DEAD
// while it keeps running. coroutine.status and coroutine.running then lie, the host sees
// Coroutine.State == Dead for a coroutine that still runs, and Script.RecycleCoroutine accepts it.
// The Lua part needs no C#; see 02-resume-running-coroutine.lua for the comparison with Lua 5.2.4.
//
// Expected (Lua 5.2.4 for the Lua part):
//   main: true running / false cannot resume non-suspended coroutine / true running
//   C#:   "cannot resume non-suspended coroutine; state now Running; RecycleCoroutine refused: ..." 2 3 1 2
// Actual:
//   main: true running / false cannot resume non-suspended coroutine / false dead
//   C#:   IndexOutOfRangeException: Index was outside the bounds of the array.
//         (the failed Resume left State == Dead, so RecycleCoroutine took the stacks of the
//         running coroutine and cleared them; the VM then ran on with an empty stack)
using System;
using MoonSharp.Interpreter;

public static class Program
{
    public static void Main()
    {
        var s = new Script();
        Console.WriteLine("main: " + string.Join(" / ", new[] {
            Show(s.DoString("local co, main = coroutine.running(); return main, coroutine.status(co)")),
            Show(s.DoString("return coroutine.resume((coroutine.running()))")),
            Show(s.DoString("local co, main = coroutine.running(); return main, coroutine.status(co)")) }));

        var s2 = new Script();
        DynValue co = null;
        s2.Globals["again"] = (Func<string>)(() =>
        {
            string r;
            try { co.Coroutine.Resume(); r = "resumed"; } catch (ScriptRuntimeException e) { r = e.Message; }
            r += "; state now " + co.Coroutine.State;
            try { s2.RecycleCoroutine(co.Coroutine, s2.DoString("return function() return 'recycled' end")); r += "; RecycleCoroutine accepted a running coroutine"; }
            catch (Exception e) { r += "; RecycleCoroutine refused: " + e.Message; }
            return r;
        });
        co = s2.CreateCoroutine(s2.DoString("return function(a, b) local x, y = a + 1, b + 1; local r = again(); return r, x, y, a, b end"));
        try { Console.WriteLine("C#:   " + Show(co.Coroutine.Resume(DynValue.NewNumber(1), DynValue.NewNumber(2)))); }
        catch (Exception e) { Console.WriteLine("C#:   " + e.GetType().Name + ": " + e.Message); }
    }

    static string Show(DynValue v)
    {
        if (v.Type != DataType.Tuple) return v.ToPrintString();
        var parts = new string[v.Tuple.Length];
        for (int i = 0; i < parts.Length; i++) parts[i] = v.Tuple[i].ToPrintString();
        return string.Join(" ", parts);
    }
}
