// What changes without an error: small cases in Lua (cases.lua) and in C#, one line for each. A number prints as its value and its
// C# type and not as the script's text of it, so a line that differs has another result.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;
using MoonSharp.Interpreter.Serialization.Json;

public struct Point { public int X, Y; public Point(int x, int y) { X = x; Y = y; } public void Move(int d) { X += d; } }
public enum Color { Red, Green, Blue }

public class Item
{
    public int Count; public byte Small; public uint Unsigned; public char Letter; public float Ratio; public string Name = "sword"; public Color Color; public Point At = new Point(1, 2); public object Any;
    public Point Where { get; set; }
    public int this[int x] { set { Name = "[" + x + "]=" + value + " "; } }
    public int this[int x, int y] { set { Name = "[" + x + "," + y + "]=" + value + " "; } }
    public string Over(int n) { return "int " + n; }
    public string Over(float n) { return "float " + n; }
    public string Pick(int n) { return "int " + n; }
    public string Pick(string s) { return "string " + s; }
    public string What(object o) { return o == null ? "null" : o.GetType().Name + " " + Convert.ToString(o, CultureInfo.InvariantCulture); }
    public System.Random Unknown() { return new System.Random(1); }
    public string Default(int a, int b = 5, string s = "d") { return a + " " + b + " " + s; }
    public string Text(string s) { return s == null ? "null" : "'" + s + "'"; }
    public string Paint(Color c) { return c.ToString(); }
    public string Colors(params object[] a) { return a.Length.ToString(); }
    public List<int> List() { return new List<int> { 5, 6 }; }
    public Dictionary<string, double> Map() { return new Dictionary<string, double> { { "a", 1 }, { "b", 1.5 } }; }
    public int[] Array() { return new[] { 7, 8 }; }
    public double Double() { return 5; }
    public float Float() { return 0.1f; }
    public decimal Decimal() { return 1.50m; }
    public long Long() { return 9007199254740993; }
    public char Char() { return 'c'; }
    public DateTime Date() { return new DateTime(2020, 1, 2, 3, 4, 5); }
    public Color Best() { return Color.Blue; }
    public override string ToString() { return "item"; }
}

// Equality and order as a class of 2016 wrote them, for a number of the script.
public class Score : IComparable
{
    public double Value = 5;
    public override bool Equals(object o) { return o is double ? (double)o == Value : ReferenceEquals(this, o); }
    public override int GetHashCode() { return 1; }
    public int CompareTo(object o) { return o is double ? Value.CompareTo((double)o) : 1; }
}

static class Program
{
    static string Show(DynValue v)
    {
        switch (v.Type)
        {
            case DataType.Tuple: return string.Join(", ", v.Tuple.Select(Show));
            case DataType.Number: return v.Number.ToString("R", CultureInfo.InvariantCulture);
            case DataType.String: return "'" + v.String.Replace("\n", "\\n") + "'";
            case DataType.Boolean: return v.Boolean ? "true" : "false";
            case DataType.Nil: return "nil";
            case DataType.Void: return "nothing";
            default: return v.Type.ToString();
        }
    }

    static void Case(string name, Func<string> f)
    {
        string s;
        try { s = f(); }
        catch (InterpreterException e) { s = "ERROR " + e.DecoratedMessage; }
        catch (Exception e) { s = "ERROR " + e.GetType().Name + ": " + e.Message; }
        Console.WriteLine(name + " | " + s.Replace("\n", "\\n"));
    }

    static Script New()
    {
        Script s = new Script();
        s.Globals["item"] = new Item();
        s.Globals["Color"] = UserData.CreateStatic<Color>();
        s.Globals["Point"] = typeof(Point);
        s.Globals["score"] = new Score();
        s.Globals["log"] = (Func<object, string>)(o => o == null ? "null" : o.GetType().Name);
        return s;
    }

    static void InLua(string name, string code) { Case("C# " + name, () => Show(New().DoString(code))); }

    static int Main()
    {
#if NEW
        if (Environment.GetEnvironmentVariable("LUA52") == "1") Script.DefaultOptions.LanguageVersion = LuaVersion.Lua52;
#endif
        Console.OutputEncoding = new UTF8Encoding(false);
        UserData.RegisterType<Item>(); UserData.RegisterType<Point>(); UserData.RegisterType<Color>(); UserData.RegisterType<Score>(); UserData.RegisterType<DateTime>();

        string pending = null;
        foreach (string line in File.ReadAllLines("cases.lua").Concat(new[] { "end|" }))
        {
            int bar = line.IndexOf('|');
            bool starts = bar > 0 && !line.StartsWith("--") && line.IndexOfAny("([]=\"'".ToCharArray()) != 0 && line.Substring(0, bar).All(c => char.IsLetterOrDigit(c) || " %.".IndexOf(c) >= 0 || c == ',');
            if (!starts) { if (pending != null) pending += "\n" + line; continue; }
            if (pending != null) { string p = pending; int b = p.IndexOf('|'); Case(p.Substring(0, b), () => Show(new Script().DoString(p.Substring(b + 1)))); }
            pending = line;
        }

        // Values into C#.
        InLua("fraction to an int field", "item.Count = 99.9 local a = item.Count item.Count = 2.5 return a, item.Count, item.Count * 2");
        InLua("fraction to an int argument", "return item:Default(3.7)");
        InLua("number too large for a byte", "item.Small = 300 return item.Small");
        InLua("number for a char", "item.Letter = 65 return item.Letter");
        InLua("text for a char", "item.Letter = 'abc' return item.Letter");
        Case("C# number for a char, ToObject", () => DynValue.NewNumber(65).ToObject<char>().ToString());
        Case("C# type that is not registered", () => { Script s = New(); s.Globals["x"] = new System.Random(1); return "set"; });
        InLua("result of a type that is not registered", "return item:Unknown()");
        Case("C# exception of an error object", () => { try { New().DoString("error({ code = 1 })"); return "none"; } catch (ScriptRuntimeException e) { return e.Message + " / " + e.DecoratedMessage; } });
        Case("C# exception of an error object with __tostring", () => { try { New().DoString("error(setmetatable({}, { __tostring = function() return 'mine' end }))"); return "none"; } catch (ScriptRuntimeException e) { return e.Message; } });
        InLua("negative number to a uint", "item.Unsigned = -1 return item.Unsigned");
        InLua("overload for a fraction", "return item:Over(1.5), item:Over(2), item:Over(10 / 2)");
        InLua("overload for a number or a text", "return item:Pick(5), item:Pick('5'), item:Pick('x')");
        InLua("object argument", "return item:What(5), item:What(5.5), item:What(10 / 2), item:What('s'), item:What(true), item:What(nil)");
        InLua("object field", "item.Any = 5 return log(item.Any), log(item.Any + 0.5)");
        InLua("default arguments", "return item:Default(1), item:Default(1, 2), item:Default(1, nil, 'x')");
        InLua("string argument", "return item:Text(5), item:Text(10 / 2), item:Text(nil), item:Text(true)");
        InLua("string argument of a fraction", "return item:Text(1 / 3), item:Text(100 * 1.1)");
        InLua("enum argument", "return item:Paint(Color.Green), item:Paint(1)");
        InLua("params", "return item:Colors(), item:Colors(1, 2), item:Colors(nil), item:Colors({ 1, 2, 3 })");
        InLua("== of an object with a number", "return score == 5, score == 6");
        InLua("< of an object with a number", "return score < 10, score > 10");

        // Values from C#.
        InLua("double that is whole, as text", "return tostring(item:Double()), item:Double() .. ''");
        InLua("float", "return item:Float(), tostring(item:Float())");
        InLua("decimal and long", "return item:Decimal(), item:Long(), tostring(item:Long())");
        InLua("char, date and enum", "return type(item:Char()), type(item:Date()), type(item:Best()), item:Best() == Color.Blue, tostring(item:Best())");
        InLua("list", "local l = item:List() return type(l), #l, l[1]");
        InLua("array", "local l = item:Array() return type(l), #l, l[1]");
        InLua("dictionary", "local m = item:Map() return type(m), m.a, m.b");
        InLua("struct field", "item.At.X = 9 return item.At.X");
        InLua("struct property", "item.Where.X = 9 return item.Where.X");
        InLua("struct method", "local p = Point.__new(1, 2) p:Move(5) return p.X");
        InLua("struct as a key", "local t, p = {}, Point.__new(1, 2) t[p] = 'x' return t[p], t[Point.__new(1, 2)]");
        InLua("struct as a key, changed", "local t, p = {}, Point.__new(1, 2) t[p] = 'x' p.X = 5 return t[p], t[Point.__new(5, 2)], t[Point.__new(1, 2)]");
        InLua("indexer with two arguments", "local function at() return 1, 2 end local a, b, v = 1, 2, 5 item[1, 2] = v local r = item.Name item[at()] = v r = r .. item.Name item[at()] = v + 1 r = r .. item.Name item[a, b] = v + 1 return r .. item.Name");
        InLua("structs that are equal", "return Point.__new(1, 2) == Point.__new(1, 2)");
        InLua("method twice", "return item.List == item.List, item == item");
        InLua("object as text", "return tostring(item), 'x' .. tostring(item)");
        InLua("member in another case", "return item.name, item.count");

        // C# code.
        Case("C# ToObject", () => string.Join(" ", New().DoString("return 5, 5.5, 10 / 2, 'x', true, nil").Tuple.Select(v => v.ToObject() == null ? "null" : v.ToObject().GetType().Name)));
        Case("C# cast of ToObject to double", () => ((double)New().DoString("return 5").ToObject()).ToString());
        Case("C# table[key] is double", () => { Script s = New(); s.DoString("hp = 5"); return (s.Globals["hp"] is double).ToString(); });
        Case("C# Convert.ToInt32 of ToObject", () => Convert.ToInt32(New().DoString("return 5").ToObject()).ToString());
        Case("C# ToString of ToObject", () => string.Join(" ", New().DoString("return 5, 10 / 2, 0.5").Tuple.Select(v => Convert.ToString(v.ToObject(), CultureInfo.InvariantCulture))));
        Case("C# ToPrintString", () => string.Join(" ", New().DoString("return 5, 10 / 2, 1 / 3, 1e20, 'x', true").Tuple.Select(v => v.ToPrintString())));
        Case("C# ToString", () => string.Join(" ", New().DoString("return 5, 10 / 2, 0.5, 'x', true").Tuple.Select(v => v.ToString())));
        Case("C# CastToString", () => string.Join(" ", New().DoString("return 5, 10 / 2, 1 / 3").Tuple.Select(v => v.CastToString())));
        Case("C# CastToNumber", () => string.Join(" ", new[] { "12", " 12 ", "0x10", "1,000", "x", "" }.Select(v => DynValue.NewString(v).CastToNumber() == null ? "null" : DynValue.NewString(v).CastToNumber().ToString())));
        Case("C# CastToBool", () => string.Join(" ", new[] { DynValue.NewNumber(0), DynValue.NewString(""), DynValue.Nil, DynValue.Void }.Select(v => v.CastToBool().ToString())));
        Case("C# ToObject<int> of a fraction", () => DynValue.NewNumber(3.7).ToObject<int>() + " " + DynValue.NewNumber(2.5).ToObject<int>() + " " + DynValue.NewNumber(-3.7).ToObject<int>());
        Case("C# ToObject<byte> of 300", () => DynValue.NewNumber(300).ToObject<byte>().ToString());
        Case("C# list of ToObject", () => string.Join(" ", New().DoString("return { 1, 2.7, 3 }").Table.OwnerScript.Globals.OwnerScript == null ? new[] { "" } : New().DoString("return { 1, 2.7, 3 }").ToObject<List<int>>().Select(i => i.ToString()).ToArray()));
        Case("C# dictionary of a table", () => string.Join(" ", New().DoString("return { a = 1, b = 'x', c = 1.5 }").ToObject<Dictionary<string, object>>().OrderBy(p => p.Key).Select(p => p.Key + ":" + p.Value.GetType().Name)));
        Case("C# argument of script.Call", () => { Script s = New(); DynValue f = s.DoString("return function(x) return tostring(x) end"); return s.Call(f, 5).String + " " + s.Call(f, 5.0).String + " " + s.Call(f, 5f).String + " " + s.Call(f, 0.1).String; });
        Case("C# global that is a double", () => { Script s = New(); s.Globals["speed"] = 5.0; return s.DoString("return 'speed ' .. speed").String; });
        Case("C# function that returns a double", () => { Script s = New(); s.Globals["hp"] = (Func<double>)(() => 100); return s.DoString("return 'hp ' .. hp()").String; });
        Case("C# NewNumber as text", () => { Script s = New(); s.Globals["n"] = DynValue.NewNumber(7); return s.DoString("return n .. ''").String; });
        Case("C# Pairs after a key was set to nil", () => { Table t = New().DoString("local t = { a = 1, b = 2, c = 3 } t.b = nil return t").Table; return t.Pairs.Count() + " " + t.Keys.Count() + " " + t.Values.Count(); });
        Case("C# Table.Remove of a key set to nil", () => { Table t = New().DoString("local t = { a = 1 } t.a = nil return t").Table; return t.Remove("a") + " " + t.Remove("zz"); });
        Case("C# Table.Set(0)", () => { Script s = New(); Table t = new Table(s); t.Set(0, DynValue.NewNumber(9)); s.Globals["t"] = t; return Show(s.DoString("return t[0], #t")); });
        Case("C# Table.Length with a hole", () => New().DoString("return { 1, 2, nil, 4 }").Table.Length.ToString());
        Case("C# Table with a null value", () => { Script s = New(); s.Globals["x"] = null; return Show(s.DoString("return x")); });
        Case("C# TableToJson", () => JsonTableConverter.TableToJson(New().DoString("return { a = 1, b = 10 / 2, c = { 1, 2 }, d = 0.1 }").Table));
        Case("C# JsonToTable", () => { Table t = JsonTableConverter.JsonToTable("{\"a\":5,\"b\":5.0,\"c\":[1,2]}"); return Show(t.Get("a")) + " " + Show(t.Get("b")) + " " + t.Get("c").Table.Length + " " + t.Get("a").ToObject().GetType().Name; });
        Case("C# CallbackArguments kept for later", () => { Script s = New(); List<CallbackArguments> kept = new List<CallbackArguments>(); s.Globals["keep"] = DynValue.NewCallback((c, a) => { kept.Add(a); return DynValue.Nil; }); s.DoString("keep('first') keep('second', 2)"); return kept[0].Count + " " + kept[0][0].String + " " + kept[1][0].String; });
        Case("C# DynValue kept for later", () => { Script s = New(); List<DynValue> kept = new List<DynValue>(); s.Globals["keep"] = DynValue.NewCallback((c, a) => { kept.Add(a[0]); return DynValue.Nil; }); s.DoString("for i = 1, 3 do keep(i) end"); return string.Join(" ", kept.Select(Show)); });
        Case("C# ReferenceID differs", () => { Table a = new Table(new Script()), b = new Table(new Script()); return (a.ReferenceID != b.ReferenceID).ToString(); });
        Case("C# ReferenceID as a key for two scripts", () => { HashSet<int> ids = new HashSet<int>(); for (int i = 0; i < 3; i++) ids.Add(new Script().DoString("return {}").Table.ReferenceID); return ids.Count.ToString(); });
        Case("C# DynValue equality", () => DynValue.NewNumber(1).Equals(DynValue.NewNumber(1.0)) + " " + DynValue.NewString("a").Equals(DynValue.NewString("a")) + " " + DynValue.Nil.Equals(DynValue.Void) + " " + (DynValue.NewNumber(1) == DynValue.NewNumber(1)));
        Case("C# DynValue as a dictionary key", () => { Dictionary<DynValue, int> d = new Dictionary<DynValue, int>(); d[DynValue.NewNumber(1)] = 1; d[DynValue.NewNumber(1)] = 2; d[DynValue.NewString("1")] = 3; return d.Count.ToString(); });
        Case("C# Assign to a value of a table", () => { Script s = New(); Table t = s.DoString("t = { a = 1 } return t").Table; try { t.Get("a").Assign(DynValue.NewNumber(5)); } catch (Exception e) { return "ERROR " + e.GetType().Name; } return Show(s.DoString("return t.a")); });
        Case("C# calls in an exception", () => { try { New().DoString("local function f(n) if n == 0 then error('x') end return 1 + f(n - 1) end f(1000)"); return "none"; } catch (ScriptRuntimeException e) { return (e.CallStack.Count > 1000).ToString(); } });
        Case("C# Message and DecoratedMessage", () => { try { New().DoString("error('boom')", null, "file"); return "none"; } catch (ScriptRuntimeException e) { return e.Message + " / " + e.DecoratedMessage; } });
        Case("C# exception through pcall", () => { Script s = New(); s.Globals["fail"] = (Action)(() => { throw new InvalidOperationException("no"); }); return Show(s.DoString("return pcall(fail)")); });
        Case("C# script exception through pcall", () => { Script s = New(); s.Globals["fail"] = (Action)(() => { throw new ScriptRuntimeException("no"); }); return Show(s.DoString("return pcall(fail)")); });
        Case("C# coroutine with AutoYieldCounter", () => { Script s = New(); DynValue co = s.CreateCoroutine(s.DoString("return function() local x = 0 for i = 1, 300 do x = x + i end return x end")); co.Coroutine.AutoYieldCounter = 100; int n = 0; DynValue r; do { r = co.Coroutine.Resume(); n++; } while (co.Coroutine.State == CoroutineState.ForceSuspended); return (n > 1) + " " + Show(r); });
        Case("C# resumes with AutoYieldCounter 100", () => { Script s = New(); DynValue co = s.CreateCoroutine(s.DoString("return function() local x = 0 for i = 1, 3000 do x = x + i end return x end")); co.Coroutine.AutoYieldCounter = 100; int n = 0; do { co.Coroutine.Resume(); n++; } while (co.Coroutine.State == CoroutineState.ForceSuspended); return n > 100 ? "more than 100" : "up to 100"; });
        Case("C# coroutine state", () => { Script s = New(); DynValue co = s.CreateCoroutine(s.DoString("return function() coroutine.yield(1) end")); string a = co.Coroutine.State.ToString(); co.Coroutine.Resume(); string b = co.Coroutine.State.ToString(); co.Coroutine.Resume(); return a + " " + b + " " + co.Coroutine.State; });
        Case("C# result of a chunk without return", () => New().DoString("x = 1").Type.ToString());
        Case("C# print", () => { Script s = New(); string p = ""; s.Options.DebugPrint = t => p += t; s.DoString("print(1, nil, 'x', 10 / 2)"); return p.Replace("\t", "_"); });
        Case("C# GetDelegate", () => { Func<double> f = New().DoString("return function() return 5 end").Function.GetDelegate<double>().Invoke() == 5 ? (Func<double>)(() => 1) : null; return (f != null).ToString(); });
        Case("C# require", () => { Directory.CreateDirectory("mods"); File.WriteAllText("mods/m.lua", "n = (n or 0) + 1 return { name = ... }"); Script s = New(); ((MoonSharp.Interpreter.Loaders.ScriptLoaderBase)s.Options.ScriptLoader).ModulePaths = new[] { "mods/?.lua" }; return Show(s.DoString("local a, b = require 'm', require 'm' return a == b, a.name, n")); });
        Case("C# require of a module without a result", () => { File.WriteAllText("mods/v.lua", "v = (v or 0) + 1"); Script s = New(); ((MoonSharp.Interpreter.Loaders.ScriptLoaderBase)s.Options.ScriptLoader).ModulePaths = new[] { "mods/?.lua" }; return Show(s.DoString("local a, b = require 'v', require 'v' return a, b, v")); });
        return 0;
    }
}
