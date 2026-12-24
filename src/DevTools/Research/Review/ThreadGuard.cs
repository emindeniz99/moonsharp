using System;
using System.Threading;
using MoonSharp.Interpreter;
// Two threads call one Script at the same time for a moment (host bug). Afterwards they take turns, one at a time.
static class P {
  static void Main() {
    var X = new Script(CoreModules.Preset_Complete);
    var f = X.DoString("return function(a) return a + 1 end");
    var start = new ManualResetEventSlim(); var raceDone = new CountdownEvent(2); var turn = new SemaphoreSlim(0); var done = new CountdownEvent(2);
    ThreadStart body = () => {
      start.Wait();
      for (int i = 0; i < 300000; i++) { try { X.Call(f, DynValue.NewNumber(i)); } catch (Exception) { } }
      raceDone.Signal(); turn.Wait();
      // one thread at a time from here on
      string r = Inv.Try(() => X.Call(f, DynValue.NewNumber(41)));
      string budget = "";
      if (r == "42") { X.Options.InterruptHandler = n => n >= 100000; int okCalls = 0; try { for (int k = 0; k < 20; k++) { X.DoString("for i = 1, 20000 do end"); okCalls++; } budget = " ; 20 calls of 40k instructions under a 100k budget per call: all ran"; } catch (Exception e) { budget = " ; budget of 100k per call: call " + (okCalls + 1) + " of 40k instructions stopped: " + Inv.Ex(e); } X.Options.InterruptHandler = null; }
      Console.WriteLine("thread " + Thread.CurrentThread.ManagedThreadId + " alone: " + r + budget);
      turn.Release(); done.Signal();
    };
    new Thread(body).Start(); new Thread(body).Start(); start.Set(); raceDone.Wait();
    Console.WriteLine("both threads are out of the script; state: " + Inv.State(X));
    turn.Release(); done.Wait();
    var t3 = new Thread(() => Console.WriteLine("a third thread: " + Inv.Try(() => X.DoString("return 1")))); t3.Start(); t3.Join();
  }
}
