using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using MoonSharp.Interpreter;

public static class P
{
    static readonly (string name, string setup, string loop)[] Cases = {
        ("index by long string", "s = string.rep('a', 2e7) t = {}", "while true do local x = t[s] end"),
        ("store by long string", "s = string.rep('a', 2e7) t = {}", "while true do t[s] = 1 t[s] = nil end"),
        ("long string ==", "s1 = string.rep('a', 2e7) s2 = string.rep('a', 2e7)", "while true do local x = s1 == s2 end"),
        ("long string <", "s1 = string.rep('a', 2e7) s2 = string.rep('a', 2e7)", "while true do local x = s1 < s2 end"),
        ("collectgarbage", "big = {} for i = 1, 2e6 do big[i] = {i} end", "while true do collectgarbage() end"),
        ("collectgarbage count", "big = {} for i = 1, 2e6 do big[i] = {i} end", "while true do collectgarbage('count') end"),
        ("plain find n*m", "s = string.rep('a', 2e6) p = string.rep('a', 1e6) .. 'b'", "while true do s:find(p, 1, true) end"),
        ("plain find n*m once", "s = string.rep('a', 2e7) p = string.rep('a', 1e7) .. 'b'", "return s:find(p, 1, true)"),
        ("load big chunk", "src = string.rep('x = 1 ', 3e6)", "while true do load(src) end"),
        ("load big chunk once", "src = string.rep('local a = {1, 2, f(3)} ', 4e6)", "return load(src)"),
        ("tonumber long", "s = string.rep('1', 1e7)", "while true do tonumber(s) end"),
        ("arith coercion long", "s = string.rep('1', 1e7)", "while true do local x = s + 0 end"),
        ("json.parse big", "s = '[' .. string.rep('1,', 5e6) .. '1]'", "while true do json.parse(s) end"),
        ("json.serialize big", "t = {} for i = 1, 3e6 do t[i] = i end", "while true do json.serialize(t) end"),
        ("table.insert front", "t = {} for i = 1, 3e6 do t[i] = i end", "while true do table.insert(t, 1, 0) table.remove(t, 1) end"),
        ("unpack big", "t = {} for i = 1, 1e5 do t[i] = i end", "while true do select('#', table.unpack(t)) end"),
        ("string.format %s long", "s = string.rep('a', 2e7)", "while true do local x = string.format('%s', s) end"),
        ("string.format %q long", "s = string.rep('\\n', 5e6)", "while true do local x = string.format('%q', s) end"),
        ("concat long", "s = string.rep('a', 2e7)", "while true do local x = s .. 'b' end"),
        ("os.date long format", "f = string.rep('%c', 2e5)", "while true do os.date(f) end"),
        ("string.dump big fn", "f = load('return ' .. string.rep('1 + ', 2e5) .. '1 + x')", "while true do string.dump(f) end"),
        ("next over emptied table", "t = {} for i = 1, 2e6 do t['k' .. i] = i end for i = 1, 2e6 - 1 do t['k' .. i] = nil end", "while true do next(t) end"),
        ("pairs over emptied table", "t = {} for i = 1, 2e6 do t[i + 0.5] = i end for i = 1, 2e6 do t[i + 0.5] = nil end", "while true do for k in pairs(t) do end end"),
        ("# of holey table", "t = {} for i = 1, 4e6, 2 do t[i] = i end", "while true do local n = #t end"),
        ("tostring huge table key order", "t = setmetatable({}, {__index = function(t, k) return k end})", "while true do local x = t.a end"),
        ("sort no cmp", "t = {} for i = 1, 3e6 do t[i] = (i * 7919) % 1000003 end", "table.sort(t)"),
        ("sort strings", "t = {} local p = string.rep('a', 1e5) for i = 1, 2e4 do t[i] = p .. ((i * 7919) % 1000003) end", "while true do table.sort(t) end"),
        ("gsub anchored", "s = string.rep('a', 2e7)", "while true do s:gsub('^b', '') end"),
        ("rep empty", "", "while true do string.rep('', 1e9) end"),
        ("rep sep empty", "", "while true do string.rep('', 1e9, '') end"),
        ("string.byte many", "s = string.rep('a', 1e5)", "while true do select('#', s:byte(1, -1)) end"),
        ("string.char many", "t = {} for i = 1, 1e5 do t[i] = 65 end", "while true do string.char(table.unpack(t)) end"),
        ("math.max many", "t = {} for i = 1, 1e5 do t[i] = i end", "while true do math.max(table.unpack(t)) end"),
        ("select negative", "t = {} for i = 1, 1e5 do t[i] = i end", "while true do select(-1, table.unpack(t)) end"),
        ("table.pack", "t = {} for i = 1, 1e5 do t[i] = i end", "while true do table.pack(table.unpack(t)) end"),
        ("debug.traceback deep", "function deep(n) if n == 0 then while true do debug.traceback() end end return deep(n - 1) + 1 end", "deep(60000)"),
        ("error deep pcall", "function deep(n) if n == 0 then while true do pcall(error, 'x') end end return deep(n - 1) + 1 end", "deep(60000)"),
        ("print long", "s = string.rep('a', 2e7)", "while true do print(s) end"),
        ("tostring userdata", "", "while true do local x = tostring(io.stdout) end"),
        ("string.len/upper", "s = string.rep('a', 2e7)", "while true do s:upper() end"),
        ("string.rep big", "", "while true do string.rep('ab', 2e7) end"),
        ("setmetatable gc", "", "while true do setmetatable({}, {__gc = function() end}) end"),
        ("coroutine churn", "", "while true do coroutine.wrap(function() coroutine.yield() end)() end"),
        ("xpcall handler loop", "", "xpcall(error, function() while true do end end)"),
        ("pcall swallow", "", "while true do pcall(function() while true do end end) end"),
        ("coroutine swallow", "", "while true do coroutine.resume(coroutine.create(function() while true do end end)) end"),
        ("wrap swallow", "", "while true do pcall(coroutine.wrap(function() while true do end end)) end"),
        ("__gc/__close", "", "local t = setmetatable({}, {__index = function(t, k) return t[k] end}) return t.x"),
        ("goto loop", "", "::a:: goto a"),
        ("tail loop", "", "local function f() return f() end return f()"),
        ("fused for", "", "for i = 1, math.huge do end"),
        ("repeat", "", "local i = 0 repeat i = i + 1 until false"),
    };

    public static int Main(string[] a)
    {
        if (a.Length == 0) { Console.WriteLine(Cases.Length); return 0; }
        var c = Cases[int.Parse(a[0])];
        var s = new Script(CoreModules.Preset_Complete);
        s.Options.DebugPrint = _ => { };
        s.DoString(c.setup);
        var sw = new Stopwatch(); long calls = 0;
        s.Options.InterruptHandler = n => { calls++; return sw.ElapsedMilliseconds > 300; };
        sw.Start(); string outcome;
        try { var r = s.DoString(c.loop); outcome = "returned " + r.ToPrintString(); }
        catch (ScriptInterruptedException) { outcome = "interrupted"; }
        catch (InterpreterException e) { outcome = "ERR " + e.Message; }
        catch (Exception e) { outcome = "!!HOST " + e.GetType().Name + ": " + e.Message; }
        long ms = sw.ElapsedMilliseconds;
        s.Options.InterruptHandler = null;
        string after;
        try { after = s.DoString("local function f(...) return select('#', ...) end return f(1, 2, 3) + #{pcall(error, 'x')}").ToPrintString(); } catch (Exception e) { after = "AFTER-FAIL " + e.GetType().Name + " " + e.Message; }
        Console.WriteLine($"{(ms > 1500 ? "LATE " : "     ")}{a[0],2} {c.name,-28} {ms,6} ms  handler calls {calls,6}  {outcome.Substring(0, Math.Min(60, outcome.Length))}  after={after}");
        return 0;
    }
}
