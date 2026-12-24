// What it shows: a Lua function (or a table with metamethods) of Script A that reaches the code of
// Script B is run by B's VM with A's entry address in B's bytecode. B then runs one of its OWN
// functions, or an address past its code. Script.Call, Table.Set and the Globals setter refuse a
// value of another script ("resources owned by different scripts"); the result of a C# callback,
// a userdata property or a table of A are not checked.
//
// Expected: a ScriptRuntimeException ("Attempt to perform operations with resources owned by
// different scripts") in every case, or the function running in its own script.
// Actual:
//   case 1  A.greet called in B: B.wipe ran            (silently runs another function)
//   case 2  IndexOutOfRangeException from ExecuteInstructions (not an InterpreterException)
//   case 3  in A: A.__index foo; in B: B.f1            (a metamethod of A's table runs B.f1)
using System;
using MoonSharp.Interpreter;

public static class Program
{
    public static void Main()
    {
        {
            var A = new Script(); var B = new Script();
            A.DoString("function greet() return 'hello from A' end");
            B.DoString("function wipe() return 'B.wipe ran' end");
            DynValue greet = A.Globals.Get("greet");
            B.Globals["getGreet"] = (Func<DynValue>)(() => greet);
            Console.WriteLine("case 1  A.greet called in A: " + A.Call(greet).String);
            Console.WriteLine("case 1  A.greet called in B: " + B.DoString("local g = getGreet(); return g()").ToPrintString());
        }
        {
            var A = new Script(); var B = new Script();
            A.DoString("local pad = {1,2,3,4,5,6,7,8,9,10}; for i = 1, 10 do pad[i] = pad[i] * 2 end; function greet() return 'hello from A' end");
            B.DoString("x = 1");
            DynValue greet = A.Globals.Get("greet");
            B.Globals["getGreet"] = (Func<DynValue>)(() => greet);
            try { Console.WriteLine("case 2  " + B.DoString("local g = getGreet(); return g()").ToPrintString()); }
            catch (InterpreterException e) { Console.WriteLine("case 2  script error: " + e.Message); }
            catch (Exception e) { Console.WriteLine("case 2  host exception " + e.GetType().Name + ": " + e.Message); }
        }
        {
            var A = new Script(); var B = new Script();
            A.DoString("ta = setmetatable({}, {__index = function(t, k) return 'A.__index ' .. k end})");
            B.DoString("function f1() return 'B.f1' end");
            DynValue ta = A.Globals.Get("ta");
            B.Globals["getT"] = (Func<DynValue>)(() => ta);
            Console.WriteLine("case 3  in A: " + A.DoString("return ta.foo").ToPrintString() + "; in B: " + B.DoString("return getT().foo").ToPrintString());
        }
    }
}
