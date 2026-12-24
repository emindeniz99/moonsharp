using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using MoonSharp.Interpreter;

/// <summary>
/// Random work on a few tables, by a script and by C#, against a plain list of keys and values. The model has the rules
/// that the remarks of Table give: the order of the keys is the one of insertion, a key that lost its value keeps its
/// place until the next new key, and the length is the first border, or Lua's for a constructor that lists a nil.
/// With a memory limit, a store that is refused changes nothing.
/// </summary>
static class Tables
{
	// Keys and values are texts: a number as Lua's %.17g gives it, a string in quotes, true and false.
	sealed class Model
	{
		public readonly List<string> Keys = new List<string>();
		public readonly Dictionary<string, string> Values = new Dictionary<string, string>(); // dead keys: null
		public int Length;

		public string Get(string key)
		{
			string v;
			return Values.TryGetValue(key, out v) ? v : null;
		}

		string At(int n)
		{
			return Get(n.ToString(CultureInfo.InvariantCulture));
		}

		void Cut(string key)
		{
			int n;

			if (int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n >= 1 && n <= Length)
			{
				Length = n - 1;

				while (Length > 0 && At(Length) == null)
					Length--;
			}
		}

		public void Set(string key, string value)
		{
			string before = Get(key);

			if (value == null)
			{
				if (before != null)
				{
					Values[key] = null;
					Cut(key);
				}

				return;
			}

			if (!Values.ContainsKey(key))
				Keys.Add(key);

			Values[key] = value;

			if (before == null)
			{
				Forget();
				Extend();
			}
		}

		public void Extend()
		{
			while (At(Length + 1) != null)
				Length++;
		}

		public void Forget()
		{
			Keys.RemoveAll(k => Values[k] == null && Values.Remove(k));
		}

		public bool Remove(string key)
		{
			string before = Get(key);

			if (Values.Remove(key))
				Keys.Remove(key);

			if (before != null)
				Cut(key);

			return before != null;
		}

		public void Clear()
		{
			Keys.Clear();
			Values.Clear();
			Length = 0;
		}

		public void EndConstructor(int listed)
		{
			if (Length >= listed)
				return;

			if (At(listed) != null)
			{
				Length = listed;
				Extend();
				return;
			}

			int i = 0, j = listed;

			while (j - i > 1)
			{
				int m = (i + j) / 2;

				if (At(m) == null)
					j = m;
				else
					i = m;
			}

			Length = i;
		}

		public string Live()
		{
			return string.Join(" ", Keys.Where(k => Values[k] != null).Select(k => k + "=" + Values[k]));
		}
	}

	const string Library = @"
		local F = {}
		function F.set(t, k, v) t[k] = v end
		function F.raw(t, k, v) rawset(t, k, v) end
		function F.a(t, _, v) t.a = v end
		function F.b(t, _, v) t.b = v end
		function F.one(t, _, v) t[1] = v end
		function F.two(t, _, v) t[2] = v end
		function F.multi(t, k, v) local x x, t[k] = 1, v end
		function F.results(t, k, v) t[k] = (select(2, k, v)) end
		function F.append(t, v) t[#t + 1] = v end
		function F.insert(t, v) table.insert(t, v) end
		function F.insertAt(t, p, v) table.insert(t, p, v) end
		function F.remove(t) return table.remove(t) end
		function F.removeAt(t, p) return table.remove(t, p) end
		function F.pop(t) local n = #t local v = t[n] t[n] = nil return v end
		function F.length(t) return #t end
		function F.fill(t, a, b, v) for i = a, b do t[i] = v end end
		function F.fillDown(t, a, b, v) for i = b, a, -1 do t[i] = v end end
		function F.flip(t, k, v, n) for i = 1, n do t[k] = nil t[k] = v end end
		function F.queue(t, a, n) for i = a, a + n do t[i] = i t[i - 3] = nil end end
		function F.get(t, k) return t[k] end
		function F.ab(t) return t.a, t.b end
		function F.ipairs(t) local n = 0 for i, v in ipairs(t) do n = i end return n end
		function F.walk(t) local out = {} for k, v in pairs(t) do out[#out + 1] = SHOW(k) .. '=' .. SHOW(v) end return table.concat(out, ' ') end
		function F.nexts(t) local out, k, v = {}, next(t) while k ~= nil do out[#out + 1] = SHOW(k) .. '=' .. SHOW(v) k, v = next(t, k) end return table.concat(out, ' ') end
		-- What a loop over pairs may do: change and clear, the current key or any other that is there.
		function F.change(t, m, r, v)
			local out, keys = {}, {}
			for k in pairs(t) do keys[#keys + 1] = k end
			local i = 0
			for k in pairs(t) do
				i = i + 1 out[#out + 1] = SHOW(k)
				if i % m == r then t[k] = nil elseif i % m == 1 then t[k] = v end
				local other = keys[(i * 7) % #keys + 1]
				if i % 5 == 4 then t[other] = nil elseif i % 5 == 3 and t[other] ~= nil then t[other] = v end
			end
			return table.concat(out, ' ')
		end
		function F.drain(t) local n = 0 while true do local k = next(t) if k == nil then return n end t[k] = nil n = n + 1 end end
		return F";

	static readonly string[] Setters = { "set", "raw", "multi", "results" };
	static readonly string[] OddKeys = { "'a'", "'b'", "'c'", "'d'", "'1'", "'x1'", "'x2'", "true", "false", "0", "-1", "-5", "0.5", "1.5", "2147483648", "1E+300", "4503599627370496", "-2147483648" };

	static string Show(DynValue v)
	{
		switch (v.Type)
		{
			case DataType.Nil: return null;
			case DataType.Boolean: return v.Boolean ? "true" : "false";
			case DataType.String: return "'" + v.String + "'";
			case DataType.Number: return Text(v.Number);
			default: return v.Type.ToString();
		}
	}

	static string Text(double d)
	{
		return d == Math.Floor(d) && Math.Abs(d) < 1e15 ? ((long)d).ToString(CultureInfo.InvariantCulture) : d.ToString("R", CultureInfo.InvariantCulture);
	}

	static DynValue Value(string text)
	{
		if (text == null) return DynValue.Nil;
		if (text[0] == '\'') return DynValue.NewString(text.Substring(1, text.Length - 2));
		if (text == "true") return DynValue.True;
		if (text == "false") return DynValue.False;
		long whole;

		if (Script.DefaultOptions.LanguageVersion == LuaVersion.Lua55 && long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out whole))
			return DynValue.NewInteger(whole);

		return DynValue.NewNumber(double.Parse(text, CultureInfo.InvariantCulture));
	}

	static int Main(string[] args)
	{
		MoonSharp.Interpreter.Script.DefaultOptions.RegisterVm = System.Environment.GetEnvironmentVariable("REGISTER_VM") == "1";

		// As Lua 5.2 unless LUA_VERSION=5.5, whose integers a table keeps apart from floats.
		Script.DefaultOptions.LanguageVersion = Environment.GetEnvironmentVariable("LUA_VERSION") == "5.5" ? LuaVersion.Lua55 : LuaVersion.Lua52;
		if (args.Length < 2)
		{
			Console.Error.WriteLine("usage: tables seed rounds");
			return 64;
		}

		int seed = int.Parse(args[0]), rounds = int.Parse(args[1]), findings = 0;
		long steps = 0, refused = 0;
		var watch = Stopwatch.StartNew();

		for (int round = 0; round < rounds && findings < 5; round++)
		{
			var log = new List<string>();

			try
			{
				Round(new Random(seed * 100003 + round), log, ref steps, ref refused);
			}
			catch (Exception e)
			{
				findings++;
				Console.WriteLine("--- round {0}: {1}", round, e is Difference ? e.Message : e.ToString());
				Console.WriteLine("    last steps:\n      " + string.Join("\n      ", log.Skip(Math.Max(0, log.Count - 14))));
			}
		}

		Console.WriteLine("{0} rounds, {1} steps, {2} refused for memory, {3} findings, {4:0} s", rounds, steps, refused, findings, watch.Elapsed.TotalSeconds);
		return findings == 0 ? 0 : 1;
	}

	sealed class Difference : Exception
	{
		public Difference(string what, string model, string table) : base(what + "\n    model " + model + "\n    table " + table) { }
	}

	static void Same(string what, string model, string table)
	{
		if (model != table)
			throw new Difference(what, model ?? "nil", table ?? "nil");
	}

	static void Round(Random random, List<string> log, ref long steps, ref long refused)
	{
		var script = new Script();
		bool limits = random.Next(3) == 0, handler = random.Next(4) == 0;
		script.Globals["SHOW"] = (Func<DynValue, string>)(v => Show(v) ?? "nil");
		Table f = script.DoString(Library).Table;

		if (handler)
			script.Options.InterruptHandler = n => { script.Call(f.Get("length"), new Table(script, DynValue.True, DynValue.True)); return false; };

		int size = 1 << random.Next(2, 9), oddKeys = random.Next(1, OddKeys.Length + 1);
		var tables = new Table[3];
		var models = new Model[3];

		for (int i = 0; i < 3; i++)
			Construct(script, random, size, out tables[i], out models[i], log);

		int count = random.Next(50, 600), serial = 0;

		for (int step = 0; step < count; step++)
		{
			steps++;
			int at = random.Next(3);
			Table t = tables[at];
			Model m = models[at];
			DynValue tv = DynValue.NewTable(t);
			string key = random.Next(4) == 0 ? OddKeys[random.Next(oddKeys)] : (random.Next(3) == 0 ? m.Length + random.Next(-1, 3) : random.Next(1, size + 2)).ToString(CultureInfo.InvariantCulture);
			string value = random.Next(5) < 2 ? null : random.Next(8) == 0 ? "'s'" : random.Next(9) == 0 ? "false" : (++serial).ToString(CultureInfo.InvariantCulture);

			// In a list of integers a float, and the other way round.
			if (value != null && char.IsDigit(value[0]) && random.Next(12) == 0)
				value += ".5";

			string some = value ?? "7";
			DynValue k = Value(key), v = Value(value), s = Value(some);
			int number = k.Type == DataType.Number && k.Number == (int)k.Number ? (int)k.Number : 0;
			string name = null;
			string got = null, want = null;
			Action act = null;          // on the table
			Action<Model> same = null;  // on the model

			switch (random.Next(limits ? 14 : 36))
			{
				case 0: case 1: case 2: case 3:
					name = Setters[random.Next(Setters.Length)];
					act = () => script.Call(f.Get(name), tv, k, v);
					same = x => x.Set(key, value);
					break;
				case 4:
					if (random.Next(2) == 0) { name = "a"; key = "'a'"; } else { name = "b"; key = "'b'"; }
					act = () => script.Call(f.Get(name), tv, DynValue.Nil, v);
					same = x => x.Set(key, value);
					break;
				case 5:
					if (random.Next(2) == 0) { name = "one"; key = "1"; } else { name = "two"; key = "2"; }
					act = () => script.Call(f.Get(name), tv, DynValue.Nil, v);
					same = x => x.Set(key, value);
					break;
				case 6:
					name = random.Next(2) == 0 ? "append" : "insert";
					act = () => script.Call(f.Get(name), tv, s);
					same = x => x.Set((x.Length + 1).ToString(CultureInfo.InvariantCulture), some);
					break;
				case 7:
					name = "Append";
					act = () => t.Append(v);
					same = x => x.Set((x.Length + 1).ToString(CultureInfo.InvariantCulture), value);
					break;
				case 8:
					name = "Set(DynValue)";
					act = () => t.Set(k, v);
					same = x => x.Set(key, value);
					break;
				case 9:
					name = "Set(object)";
					act = () => t.Set(k.ToObject(), v);
					same = x => x.Set(key, value);
					break;
				case 10:
					name = "Set(int)";
					act = () => t.Set(number, value == null ? null : v);
					same = x => x.Set(number.ToString(CultureInfo.InvariantCulture), value);
					key = number.ToString(CultureInfo.InvariantCulture);
					break;
				case 11:
				{
					name = random.Next(2) == 0 ? "remove" : "pop";
					act = () => got = Show(script.Call(f.Get(name), tv));
					same = x => { string n = x.Length.ToString(CultureInfo.InvariantCulture); want = x.Get(n); x.Set(n, null); };
					break;
				}
				case 12:
					name = "Remove";
					act = () => got = (random.Next(2) == 0 ? t.Remove(k) : t.Remove(k.ToObject())).ToString();
					same = x => want = x.Remove(key).ToString();
					break;
				case 13:
					name = "length";
					act = () => got = random.Next(2) == 0 ? t.Length.ToString() : Show(script.Call(f.Get("length"), tv));
					same = x => want = x.Length.ToString();
					break;
				case 14: case 15:
				{
					int before = m.Length, p = random.Next(1, m.Length + 2); // the library takes the length once, before the first store
					key = p.ToString();
					name = "insertAt";
					act = () => script.Call(f.Get(name), tv, DynValue.NewNumber(p), s);
					same = x => { for (int i = before; i >= p; i--) x.Set((i + 1).ToString(), x.Get(i.ToString())); x.Set(p.ToString(), some); };
					break;
				}
				case 16: case 17:
				{
					int before = m.Length, p = random.Next(1, m.Length + 2);
					key = p.ToString();
					name = "removeAt";
					act = () => got = Show(script.Call(f.Get(name), tv, DynValue.NewNumber(p)));
					same = x => { want = x.Get(p.ToString()); int i = p; for (; i < before; i++) x.Set(i.ToString(), x.Get((i + 1).ToString())); x.Set(i.ToString(), null); };
					break;
				}
				case 18: case 19:
				{
					int a = random.Next(1, size + 2), b = a + random.Next(size);
					key = a + ".." + b;
					name = random.Next(2) == 0 ? "fill" : "fillDown";
					bool down = name == "fillDown";
					act = () => script.Call(f.Get(name), tv, DynValue.NewNumber(a), DynValue.NewNumber(b), v);
					same = x => { for (int i = 0; i <= b - a; i++) x.Set((down ? b - i : a + i).ToString(), value); };
					break;
				}
				case 20: case 21:
				{
					int n = random.Next(1, 5);
					name = "flip";
					act = () => script.Call(f.Get(name), tv, k, s, DynValue.NewNumber(n));
					same = x => { for (int i = 0; i < n; i++) { x.Set(key, null); x.Set(key, some); } };
					break;
				}
				case 22:
				{
					int a = random.Next(1, 2 * size), n = random.Next(1, 2 * size);
					key = a + "+" + n;
					name = "queue";
					act = () => script.Call(f.Get(name), tv, DynValue.NewNumber(a), DynValue.NewNumber(n));
					same = x => { for (int i = a; i <= a + n; i++) { x.Set(i.ToString(), i.ToString()); x.Set((i - 3).ToString(), null); } };
					break;
				}
				case 23: case 24:
				{
					int mod = random.Next(2, 6), r = random.Next(mod);
					key = mod + "/" + r;
					name = "change";
					act = () => got = script.Call(f.Get(name), tv, DynValue.NewNumber(mod), DynValue.NewNumber(r), s).String;
					same = x => want = Change(x, mod, r, some);
					break;
				}
				case 25:
					name = "ipairs";
					act = () => got = Show(script.Call(f.Get(name), tv));
					same = x => { int n = 0; while (x.Get((n + 1).ToString()) != null) n++; want = n.ToString(); };
					break;
				case 26: case 27:
					name = "ab";
					act = () => { DynValue r = script.Call(f.Get(name), tv); got = Show(r.Tuple[0]) + " " + Show(r.Tuple[1]); };
					same = x => want = x.Get("'a'") + " " + x.Get("'b'");
					break;
				case 28: case 29:
					name = random.Next(2) == 0 ? "get" : "Get";
					act = () => got = Show(name == "get" ? script.Call(f.Get(name), tv, k) : random.Next(2) == 0 ? t.Get(k) : t.Get(k.ToObject()));
					same = x => want = x.Get(key);
					break;
				case 30: case 31:
					name = "NextKey";
					act = () => { TablePair? p = t.NextKey(k); got = p == null ? "none" : Show(p.Value.Key); };
					same = x => { int i = x.Keys.IndexOf(key); want = i < 0 ? "none" : x.Keys.Skip(i + 1).FirstOrDefault(q => x.Values[q] != null); };
					break;
				case 32:
					name = "CollectDeadKeys";
					act = t.CollectDeadKeys;
					same = x => x.Forget();
					break;
				case 33:
					if (random.Next(4) != 0) continue;
					name = random.Next(2) == 0 ? "Clear" : "drain";
					act = () => { if (name == "Clear") t.Clear(); else script.Call(f.Get(name), tv); };
					same = x => { if (name == "Clear") x.Clear(); else foreach (string q in x.Keys.ToArray()) x.Set(q, null); };
					break;
				case 34:
				{
					name = "read-only";
					act = () =>
					{
						t.ReadOnly = true;
						try { script.Call(f.Get("set"), tv, k, s); got = "written"; }
						catch (ScriptRuntimeException e) { got = e.Message; }
						finally { t.ReadOnly = false; }
					};
					same = x => want = "attempt to modify a read-only table";
					break;
				}
				default:
					name = "new";
					act = () => { Construct(script, random, size, out tables[at], out models[at], log); };
					break;
			}

			log.Add("table " + at + ": " + name + " " + key + " = " + (value ?? "nil") + (some == value ? "" : " (or " + some + ")"));

			if (limits && random.Next(2) == 0)
			{
				script.MemoryLimit = script.MeasureMemory() + random.Next(2) * random.Next(6000) + 1;
				string before = Pairs(t);

				try
				{
					act();
				}
				catch (ScriptRuntimeException e)
				{
					if (!e.Message.Contains("not enough memory"))
						throw;

					refused++;
					log.Add("  refused");
					script.MemoryLimit = 0;
					// All of it or nothing: the call can also be refused after its store.
					string after = Pairs(t);

					if (after != before)
						same(m);

					Same("contents and order after a refused store", m.Live(), after);
					// Whether the refused store has already forgotten the dead keys is left open.
					t.CollectDeadKeys();
					m.Forget();
					Same("contents and order after CollectDeadKeys", m.Live(), Pairs(t));
					continue;
				}
				finally
				{
					script.MemoryLimit = 0;
				}
			}
			else
			{
				act();
			}

			if (name == "new")
			{
				t = tables[at];
				m = models[at];
				tv = DynValue.NewTable(t);
			}
			else
			{
				same(m);
				Same("result of " + name, want, got);
			}

			// Not after every step: asking for the length moves what the table knows of it.
			if (random.Next(3) == 0)
				Same("length", m.Length.ToString(), t.Length.ToString());

			if (random.Next(3) == 0)
				Same("Pairs", m.Live(), Pairs(t));

			if (random.Next(12) == 0)
				Same("a walk", m.Live(), script.Call(f.Get(random.Next(2) == 0 ? "walk" : "nexts"), tv).String);
		}

		for (int i = 0; i < 3; i++)
		{
			Same("length at the end", models[i].Length.ToString(), tables[i].Length.ToString());
			Same("Pairs at the end", models[i].Live(), Pairs(tables[i]));
		}
	}

	static string Pairs(Table t)
	{
		return string.Join(" ", t.Pairs.Select(p => Show(p.Key) + "=" + Show(p.Value)));
	}

	// F.change on the model.
	static string Change(Model x, int mod, int r, string v)
	{
		string[] keys = x.Keys.Where(k => x.Values[k] != null).ToArray();
		var seen = new List<string>();
		int i = 0;

		for (int p = 0; p < x.Keys.Count; p++)
		{
			string k = x.Keys[p];

			if (x.Values[k] == null)
				continue;

			i++;
			seen.Add(k);

			if (i % mod == r)
				x.Set(k, null);
			else if (i % mod == 1)
				x.Set(k, v);

			string other = keys[i * 7 % keys.Length];

			if (i % 5 == 4)
				x.Set(other, null);
			else if (i % 5 == 3 && x.Get(other) != null)
				x.Set(other, v);
		}

		return string.Join(" ", seen);
	}

	// A constructor with nils, named fields and the results of a call at the end.
	static void Construct(Script script, Random random, int size, out Table table, out Model model, List<string> log)
	{
		var text = new StringBuilder("return {");
		var x = new Model();
		var listed = new List<string>();
		int n = random.Next(4) == 0 ? 0 : random.Next(size + 1);
		bool nils = random.Next(3) == 0, named = random.Next(3) == 0;
		var fields = new List<string>();

		for (int i = 0; i < n; i++)
		{
			string v = nils && random.Next(4) == 0 ? null : (1000 + i).ToString();
			listed.Add(v);
			text.Append(v ?? "nil").Append(", ");

			if (named && random.Next(4) == 0)
			{
				string k = OddKeys[random.Next(4)];
				fields.Add(k);
				text.Append("[" + k + "] = 5, ");
			}
		}

		if (random.Next(4) == 0)
		{
			int more = random.Next(4);
			var results = new List<string>();

			for (int i = 0; i < more; i++)
				results.Add(random.Next(3) == 0 ? null : (2000 + i).ToString());

			text.Append("(function() return " + string.Join(", ", results.Select(v => v ?? "nil")) + " end)(), ");
			text.Length -= 2;
			listed.AddRange(results);
		}

		text.Append("}");
		log.Add(text.ToString());
		table = script.DoString(text.ToString()).Table;
		// The order of a constructor's own keys is not part of this test: the model takes it from the table.
		foreach (string k in fields)
			x.Set(k, "5");

		for (int i = 0; i < listed.Count; i++)
			x.Set((i + 1).ToString(), listed[i]);

		x.EndConstructor(listed.Count);
		Same("contents of a constructor", string.Join(" ", x.Live().Split(' ').OrderBy(k => k, StringComparer.Ordinal)), string.Join(" ", Pairs(table).Split(' ').OrderBy(k => k, StringComparer.Ordinal)));
		List<string> order = table.Pairs.Select(p => Show(p.Key)).ToList();
		x.Keys.Clear();
		x.Keys.AddRange(order);
		model = x;
	}
}
