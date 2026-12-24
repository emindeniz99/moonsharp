// What it shows: two defects of the guard against one Script used from two threads
// (Processor.EnterProcessor / LeaveProcessor).
//
// (a) The guard is switched off by any nested call. While thread 1 is inside the script, a C#
//     callback that calls back into Lua (script.Call), a coroutine.resume or coroutine.wrap call
//     returns through LeaveProcessor, which forgets the owning thread. A second thread then enters
//     the same Script while thread 1 is still in it: no exception, two threads on one value stack.
// (b) Every refused entry leaks one level of the per-thread native nesting count (EnterNative runs
//     before the check and nothing undoes it). After 200 refusals that thread gets "C stack
//     overflow" from EVERY Script, also from new ones, for the rest of its life.
//
// Expected: (a) InvalidOperationException "Cannot enter the same MoonSharp processor from two
//               different threads" in both runs.
//           (b) 250 refusals, then a new Script on the same thread returns "fine".
// Actual:   (a) plain call: refused.   after a nested call: second thread ran 'b ran'
//           (b) refused 199 times, then "C stack overflow"; new Script on this thread: C stack overflow
using System;
using System.Threading;
using MoonSharp.Interpreter;

public static class Program
{
    public static void Main()
    {
        foreach (bool nested in new[] { false, true })
        {
            var s = new Script();
            var inside = new ManualResetEventSlim(); var release = new ManualResetEventSlim();
            s.Globals["block"] = (Action)(() => { inside.Set(); release.Wait(); });
            s.Globals["nest"] = (Func<DynValue, DynValue>)(f => s.Call(f));
            s.DoString("function a(nested) if nested then nest(function() return 1 end) end block() return 'a done' end function b() return 'b ran' end");
            var t = new Thread(() => s.Call(s.Globals.Get("a"), DynValue.NewBoolean(nested)));
            t.Start(); inside.Wait();
            string r;
            try { r = "second thread ran '" + s.Call(s.Globals.Get("b")).String + "'"; }
            catch (InvalidOperationException e) { r = "refused: " + e.Message; }
            Console.WriteLine("(a) " + (nested ? "after a nested call: " : "plain call: ") + r);
            release.Set(); t.Join();
        }
        {
            var s = new Script();
            var inside = new ManualResetEventSlim(); var release = new ManualResetEventSlim();
            s.Globals["block"] = (Action)(() => { inside.Set(); release.Wait(); });
            s.DoString("function a() block() end function b() return 'b ran' end");
            var t = new Thread(() => s.Call(s.Globals.Get("a")));
            t.Start(); inside.Wait();
            int refused = 0; string end = "";
            for (int i = 0; i < 250 && end == ""; i++)
            {
                try { s.Call(s.Globals.Get("b")); }
                catch (InvalidOperationException) { refused++; }
                catch (ScriptRuntimeException e) { end = ", then \"" + e.Message + "\""; }
            }
            release.Set(); t.Join();
            Console.WriteLine("(b) refused " + refused + " times" + end);
            try { Console.WriteLine("(b) new Script on this thread: " + new Script().DoString("return 'fine'").String); }
            catch (Exception e) { Console.WriteLine("(b) new Script on this thread: " + e.Message); }
        }
    }
}
