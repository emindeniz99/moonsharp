using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter;

/// <summary>
/// structs SEED ROUNDS: structs of C# as keys of tables, stored, read, changed and removed by a script and by C#, against a
/// dictionary. The key is the value at the time of the store; the script goes on with its own object. A third of the rounds
/// have a memory limit: a store that is refused changes nothing. Environment: LUA_VERSION, REGISTER_VM.
/// </summary>
static class Structs
{
	public struct Plain { public float X, Y; public Plain(float x, float y) { X = x; Y = y; } }
	public struct Named { public string Name; public Plain At; public int N; public Named(string name, Plain at, int n) { Name = name; At = at; N = n; } }
	public struct Own : IEquatable<Own>
	{
		public int A, Note; // Note does not count
		public Own(int a, int note) { A = a; Note = note; }
		public bool Equals(Own o) { return A == o.A; }
		public override bool Equals(object o) { return o is Own && Equals((Own)o); }
		public override int GetHashCode() { return A * 31; }
	}
	public struct Same { public long V; public Same(long v) { V = v; } public override bool Equals(object o) { return o is Same && ((Same)o).V == V; } public override int GetHashCode() { return 7; } }
	public struct Pair<T> { public T First, Second; public Pair(T a, T b) { First = a; Second = b; } }

	static string Text(object o)
	{
		if (o is Plain) return "P" + ((Plain)o).X + "," + ((Plain)o).Y;
		if (o is Named) return "N" + ((Named)o).Name + "," + Text(((Named)o).At) + "," + ((Named)o).N;
		if (o is Own) return "O" + ((Own)o).A;
		if (o is Same) return "S" + ((Same)o).V;
		if (o is Pair<int>) return "I" + ((Pair<int>)o).First + "," + ((Pair<int>)o).Second;
		if (o is Pair<double>) return "D" + ((Pair<double>)o).First + "," + ((Pair<double>)o).Second;
		return Convert.ToString(o);
	}

	static object Make(Random r, int range)
	{
		int a = r.Next(range), b = r.Next(3);
		switch (r.Next(8))
		{
			case 0: case 1: return new Plain(a, b / 2f);
			case 2: return new Named(r.Next(4) == 0 ? null : "n" + b, new Plain(a, 1), b);
			case 3: return new Own(a, r.Next(100));
			case 4: return new Same(a);
			case 5: return new Pair<int>(a, b);
			case 6: return new Pair<double>(a, b);
			default: return r.Next(2) == 0 ? (object)(double)a : "s" + a;
		}
	}

	const string Library = @"
		return {
			set = function(t, k, v) t[k] = v end, raw = function(t, k, v) rawset(t, k, v) end, get = function(t, k) return t[k] end, rawget = function(t, k) return rawget(t, k) end,
			count = function(t) local n = 0 for k, v in pairs(t) do n = n + 1 end return n end,
			-- each key that pairs gives finds its value, and next goes on from it
			walk = function(t) local n, k, v = 0, next(t) while k ~= nil do assert(t[k] == v) n = n + v k, v = next(t, k) end return n end,
			-- the script's own object changes, the key does not
			change = function(t, k, v) t[k] = v if type(k) == 'userdata' then CHANGE(k) end return t[k] end,
			clear = function(t) for k in pairs(t) do t[k] = nil end end,
			local_ = function(t, k, v) local x <close> = nil local a = k t[a], t[a] = v, v return t[a] end,
			nested = function(t, k, v) t[k] = v local u = { [k] = v, v } return u[k], u[1] end,
		}";

	static int Main(string[] args)
	{
		int seed = int.Parse(args[0]), rounds = int.Parse(args[1]), found = 0;
		long steps = 0, refused = 0;
		Script.DefaultOptions.LanguageVersion = Environment.GetEnvironmentVariable("LUA_VERSION") == "5.2" ? LuaVersion.Lua52 : LuaVersion.Lua55;
		Script.DefaultOptions.RegisterVm = Environment.GetEnvironmentVariable("REGISTER_VM") != "0";
		foreach (Type t in new[] { typeof(Plain), typeof(Named), typeof(Own), typeof(Same), typeof(Pair<int>), typeof(Pair<double>) })
			UserData.RegisterType(t);

		for (int round = 0; round < rounds && found < 5; round++)
		{
			var r = new Random(seed * 100003 + round);
			var log = new List<string>();

			try
			{
				var script = new Script(CoreModules.Preset_Complete);
				script.Globals["CHANGE"] = DynValue.NewCallback((c, a) => { Change(script, a[0]); return DynValue.Void; });
				Table f = script.DoString(Script.DefaultOptions.LanguageVersion == LuaVersion.Lua52 ? Library.Replace("local x <close> = nil ", "") : Library).Table;
				var table = new Table(script);
				var model = new Dictionary<string, int>();
				int range = 1 << r.Next(1, 9), count = r.Next(20, 400);
				bool limits = r.Next(3) == 0;

				for (int step = 0; step < count; step++)
				{
					steps++;
					object key = Make(r, range);
					string text = Text(key);
					int value = r.Next(1, 1000), old;
					bool has = model.TryGetValue(text, out old);
					DynValue k = DynValue.FromObject(script, Again(key)), v = r.Next(4) == 0 ? DynValue.Nil : DynValue.NewNumber(value), t = DynValue.NewTable(table);
					string how = new[] { "set", "raw", "change", "local_", "nested", "Set", "Set(object)", "Remove", "get", "clear" }[r.Next(r.Next(12) == 0 ? 10 : 9)];
					log.Add(how + " " + text + " " + v);
					bool stores = true;

					if (limits)
						script.MemoryLimit = r.Next(3) == 0 ? script.MeasureMemory() + r.Next(200) : 0;

					try
					{
						DynValue got = null;

						if (how == "Set") table.Set(k, v);
						else if (how == "Set(object)") table.Set(key, v);
						else if (how == "Remove") { stores = false; Equal("Remove", has, r.Next(2) == 0 ? table.Remove(key) : table.Remove(k)); model.Remove(text); }
						else if (how == "get") stores = false;
						else if (how == "clear") { stores = false; script.Call(f.Get("clear"), t); model.Clear(); }
						else got = script.Call(f.Get(how), t, k, v);

						if (how == "local_") Equal(how, v.IsNil() ? 0 : value, Number(got));
						if (how == "nested") { Equal(how, v.IsNil() ? 0 : value, Number(got.Tuple[0])); Equal(how, v.IsNil() ? 0 : value, Number(got.Tuple[1])); }

						if (stores && v.IsNil()) model.Remove(text);
						else if (stores) model[text] = value;
					}
					catch (ScriptRuntimeException e) when (limits && e.Message.Contains("not enough memory"))
					{
						refused++;
						script.MemoryLimit = 0;

						// What came after the store can be what was refused.
						int now = Number(table.Get(DynValue.FromObject(script, Again(key))));
						if (now != (has ? old : 0) && now != (v.IsNil() ? 0 : value) && how != "clear") throw new Exception("refused store left " + now);
						if (how == "clear") foreach (string gone in model.Keys.ToList()) model.Remove(gone);
						if (how == "clear") script.Call(f.Get("clear"), t);
						if (now == 0) model.Remove(text); else if (how != "clear") model[text] = now;
					}

					script.MemoryLimit = 0;
					model.TryGetValue(text, out old);
					Equal("get", old, Number(script.Call(f.Get(r.Next(2) == 0 ? "get" : "rawget"), t, DynValue.FromObject(script, Again(key)))));
					Equal("Get(object)", old, Number(table.Get(Again(key))));

					if (step % 8 == 0)
					{
						Equal("count", model.Count, Number(script.Call(f.Get("count"), t)));
						Equal("walk", model.Values.Sum(), Number(script.Call(f.Get("walk"), t)));
						Equal("keys", string.Join(" ", model.Keys.OrderBy(x => x, StringComparer.Ordinal)), string.Join(" ", table.Pairs.Where(p => !p.Value.IsNil()).Select(p => Text(p.Key.ToObject())).OrderBy(x => x, StringComparer.Ordinal)));
					}
				}
			}
			catch (Exception e)
			{
				found++;
				Console.WriteLine("--- round " + round + ": " + e.Message + (e.GetType() == typeof(Exception) ? "" : "\n" + e));
				Console.WriteLine("    " + string.Join("\n    ", log.Skip(Math.Max(0, log.Count - 6))));
			}
		}

		Console.WriteLine("{0} rounds, {1} steps, {2} refused for memory, {3} findings", rounds, steps, refused, found);
		return found == 0 ? 0 : 1;
	}

	static object Again(object key) // another box with the same value, and another note
	{
		return key is Own ? new Own(((Own)key).A, -1) : System.Runtime.CompilerServices.RuntimeHelpers.GetObjectValue(key);
	}

	static void Change(Script script, DynValue k)
	{
		object o = k.UserData.Object;
		string field = o is Plain ? "X" : o is Named ? "N" : o is Own ? "A" : o is Same ? "V" : "First";
		script.DoString("return function(k) k." + field + " = k." + field + " + 100000 end").Function.Call(k);
	}

	static int Number(DynValue v) { return v == null || v.Type != DataType.Number ? 0 : (int)v.Number; }

	static void Equal(string what, object model, object table)
	{
		if (!Equals(model, table))
			throw new Exception(what + ": " + model + " in the model, " + table + " in the table");
	}
}
