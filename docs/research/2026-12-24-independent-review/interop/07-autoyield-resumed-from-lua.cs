// What it shows: a coroutine with an AutoYieldCounter that Lua code resumes (coroutine.resume)
// hands the VM-internal forced-yield request to the script as an ordinary value.
//   (1) the script holds a value of type YieldRequest: using it raises "Unexpected LuaType YieldRequest";
//   (2) returning it from a coroutine that the host drives makes THAT coroutine "ForceSuspended"
//       although it has returned; the next Resume throws IndexOutOfRangeException in the host;
//   (3) coroutine.resume(co, arg) on the force-suspended coroutine throws ArgumentException in the
//       host (not catchable by pcall) and leaves the coroutine dead.
// A host reaches this when it sets a budget on a coroutine a script made, or when a script keeps
// the handle of a host-driven coroutine (coroutine.running()) and resumes it itself.
//
// Expected: coroutine.resume from Lua either runs the coroutine to its next real yield or end, or
//           raises a Lua error; no internal value in the script, no CLR exception in the host.
// Actual:
//   (1) ScriptRuntimeException: Unexpected LuaType YieldRequest   (from type(v))
//   (2) first Resume: first | second Resume: type YieldRequest, state ForceSuspended | third Resume: IndexOutOfRangeException
//   (3) host exception ArgumentException: When resuming a force-suspended coroutine, args must be empty.
using System;
using MoonSharp.Interpreter;

public static class Program
{
    const string Inner = "local co = coroutine.create(function(a) local n = 0; for i = 1, 1000 do n = n + i end; return n end) budget(co, 50) ";

    static Script NewScript()
    {
        var s = new Script();
        s.Globals["budget"] = (Action<DynValue, int>)((co, n) => co.Coroutine.AutoYieldCounter = n);
        return s;
    }

    public static void Main()
    {
        try { Console.WriteLine("(1) " + NewScript().DoString(Inner + "local ok, v = coroutine.resume(co) return ok, type(v)").Tuple[1].ToPrintString()); }
        catch (Exception e) { Console.WriteLine("(1) " + e.GetType().Name + ": " + e.Message); }

        var s = NewScript();
        DynValue outer = s.CreateCoroutine(s.DoString("return function() " + Inner + "local ok, v = coroutine.resume(co) coroutine.yield('first') return v end"));
        try
        {
            Console.WriteLine("(2) first Resume: " + outer.Coroutine.Resume().ToPrintString());
            DynValue second = outer.Coroutine.Resume();
            Console.WriteLine("(2) second Resume: type " + second.Type + ", state " + outer.Coroutine.State);
            Console.WriteLine("(2) third Resume: " + outer.Coroutine.Resume().ToPrintString());
        }
        catch (Exception e) { Console.WriteLine("(2) third Resume: " + e.GetType().Name + ": " + e.Message); }

        try { Console.WriteLine("(3) " + NewScript().DoString(Inner + "coroutine.resume(co, 1) return pcall(coroutine.resume, co, 2)").Tuple[0].ToPrintString()); }
        catch (InterpreterException e) { Console.WriteLine("(3) script error: " + e.Message); }
        catch (Exception e) { Console.WriteLine("(3) host exception " + e.GetType().Name + ": " + e.Message); }
    }
}
