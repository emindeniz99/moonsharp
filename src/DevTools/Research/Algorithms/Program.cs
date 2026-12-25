using System;
using System.Reflection;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using MoonSharp.Interpreter;

// doubling <cases.lua> [filter] [repetitions]
// Runs the cases of cases.lua and adds the ones that need C#: conversions and the Table API. The interrupt
// handler records the longest CPU time between two of its calls, which is the longest stretch a time limit
// cannot cut.
static class Program
{
	struct TimeSpec { public long Seconds, Nanoseconds; }

	[DllImport("libc")] static extern int clock_gettime(int clock, out TimeSpec time);

	// The CPU time of this thread: other programs on the machine disturb it less than the wall clock.
	static double Now()
	{
		TimeSpec t;
		clock_gettime(3, out t);
		return t.Seconds + t.Nanoseconds * 1e-9;
	}

	static double s_Last, s_Gap;

	class HostCase
	{
		public string Name;
		public int N;
		public bool Fixed;
		public Func<Script, int, object> Make;
		public Func<Script, object, double> Run;
	}

	static readonly List<HostCase> s_Cases = new List<HostCase>();

	static void Case(string name, int n, Func<Script, int, object> make, Func<Script, object, double> run, bool isFixed = false)
	{
		s_Cases.Add(new HostCase { Name = name, N = n, Make = make, Run = run, Fixed = isFixed });
	}

	static Table Sequence(Script s, int n)
	{
		Table t = new Table(s);
		for (int i = 1; i <= n; i++) t.Set(i, DynValue.NewNumber(i));
		return t;
	}

	static void HostCases()
	{
		Case("call_args", 20000,
			(s, n) =>
			{
				DynValue[] a = new DynValue[n];
				for (int i = 0; i < n; i++) a[i] = DynValue.NewNumber(i);
				return new object[] { s.LoadString("return select('#', ...)"), a };
			},
			(s, o) => s.Call((DynValue)((object[])o)[0], (DynValue[])((object[])o)[1]).Number);

		Case("from_list", 20000,
			(s, n) => { List<int> l = new List<int>(); for (int i = 0; i < n; i++) l.Add(i); return l; },
			(s, o) => DynValue.FromObject(s, o).Table.Length);

		Case("from_dictionary", 20000,
			(s, n) => { Dictionary<string, int> d = new Dictionary<string, int>(); for (int i = 0; i < n; i++) d["k" + i] = i; return d; },
			(s, o) => DynValue.FromObject(s, o).Type == DataType.Table ? 1 : 0);

		Case("to_list", 20000, (s, n) => Sequence(s, n), (s, o) => DynValue.NewTable((Table)o).ToObject<List<int>>().Count);
		Case("to_array", 20000, (s, n) => Sequence(s, n), (s, o) => DynValue.NewTable((Table)o).ToObject<int[]>().Length);
		Case("to_object", 20000, (s, n) => Sequence(s, n), (s, o) => DynValue.NewTable((Table)o).ToObject() != null ? 1 : 0);

		Case("to_dictionary", 20000,
			(s, n) => { Table t = new Table(s); for (int i = 0; i < n; i++) t.Set("k" + i, DynValue.NewNumber(i)); return t; },
			(s, o) => DynValue.NewTable((Table)o).ToObject<Dictionary<string, int>>().Count);

		Case("table_set_int", 20000, (s, n) => n, (s, o) => Sequence(s, (int)o).Length);

		Case("table_append", 20000, (s, n) => n,
			(s, o) => { Table t = new Table(s); for (int i = 0; i < (int)o; i++) t.Append(DynValue.NewNumber(i)); return t.Length; });

		Case("table_get_int", 20000, (s, n) => Sequence(s, n),
			(s, o) => { Table t = (Table)o; double x = 0; for (int i = 1; i <= t.Length; i++) x += t.Get(i).Number; return x; });

		Case("table_pairs", 20000, (s, n) => Sequence(s, n),
			(s, o) => { double x = 0; foreach (TablePair p in ((Table)o).Pairs) x += p.Value.Number; return x; });

		Case("table_remove_from_end", 20000, (s, n) => n,
			(s, o) => { Table t = Sequence(s, (int)o); for (int i = (int)o; i >= 1; i--) t.Remove(i); return t.Length; });

		Case("table_remove_from_start", 20000, (s, n) => n,
			(s, o) => { Table t = Sequence(s, (int)o); for (int i = 1; i <= (int)o; i++) t.Remove(i); return t.Length; });

		Case("table_remove_odd_from_end", 2000, (s, n) => n,
			(s, o) => { Table t = Sequence(s, (int)o); for (int i = (int)o - 1; i >= 1; i -= 2) t.Remove(i); return t.Length; });

		Case("table_remove_string_keys", 20000, (s, n) => n,
			(s, o) =>
			{
				Table t = new Table(s);
				for (int i = 0; i < (int)o; i++) t.Set("k" + i, DynValue.True);
				for (int i = 0; i < (int)o; i++) t.Remove("k" + i);
				return 0;
			});

		Case("table_collect_dead_keys_100", 20000, (s, n) => Sequence(s, n),
			(s, o) => { for (int i = 0; i < 100; i++) ((Table)o).CollectDeadKeys(); return 0; }, true);

		Case("callback_args_100", 2000,
			(s, n) =>
			{
				s.Globals["cb"] = DynValue.NewCallback((c, a) =>
				{
					double x = 0;
					for (int i = 0; i < a.Count; i++) x += a[i].Number;
					return DynValue.NewNumber(x);
				});
				s.Globals["cbt"] = Sequence(s, n);
				return s.LoadString("local c = 0 for i = 1, 100 do c = c + cb(table.unpack(cbt)) end return c");
			},
			(s, o) => s.Call((DynValue)o).Number, true);

		Case("callback_tuple_100", 2000,
			(s, n) =>
			{
				DynValue[] a = new DynValue[n];
				for (int i = 0; i < n; i++) a[i] = DynValue.NewNumber(i);
				s.Globals["cbr"] = DynValue.NewCallback((c, x) => DynValue.NewTuple(a));
				return s.LoadString("local c = 0 for i = 1, 100 do c = c + select('#', cbr()) end return c");
			},
			(s, o) => s.Call((DynValue)o).Number, true);

		Case("dostring_chunks", 500, (s, n) => n,
			(s, o) => { Script fresh = new Script(); double x = 0; for (int i = 0; i < (int)o; i++) x += fresh.DoString("return 1").Number; return x; });

		Case("globals_set", 20000, (s, n) => n,
			(s, o) => { Script fresh = new Script(); for (int i = 0; i < (int)o; i++) fresh.Globals["g" + i] = i; return 0; });

		Case("create_coroutines", 5000, (s, n) => s.LoadString("return 1"),
			(s, o) => { for (int i = 0; i < 5000; i++) s.CreateCoroutine((DynValue)o); return 0; }, true);

		Case("string_hash", 100000, (s, n) => new string('a', n),
			(s, o) => { double x = 0; for (int i = 0; i < 100; i++) x += o.GetHashCode(); return x; }, true);
	}

	static int Main(string[] args)
	{
		PropertyInfo binary = typeof(ScriptOptions).GetProperty("BinaryChunks"); // these programs load what string.dump gives; an older interpreter has no such option
		if (binary != null)
			binary.SetValue(Script.DefaultOptions, Enum.Parse(binary.PropertyType, "Allowed"), null);
		Script script = new Script(CoreModules.Preset_Complete);

		script.Options.InterruptHandler = executed =>
		{
			double now = Now();
			if (now - s_Last > s_Gap) s_Gap = now - s_Last;
			s_Last = now;
			return false;
		};

		Table arg = new Table(script);
		script.Globals["arg"] = arg;
		if (args.Length > 1) arg[1] = args[1];
		if (args.Length > 2) arg[2] = args[2];

		Table host = new Table(script);
		Table names = new Table(script);
		script.Globals["host"] = host;
		host["names"] = names;
		host["engine"] = Type.GetType("Mono.Runtime") != null ? "Mono" : ".NET " + Environment.Version.Major;
		host["clock"] = (Func<double>)Now;

		host["gap"] = (Func<double>)(() =>
		{
			double now = Now();
			double gap = Math.Max(s_Gap, now - s_Last);
			s_Gap = 0;
			s_Last = now;
			return gap;
		});

		HostCases();

		foreach (HostCase c in s_Cases)
		{
			HostCase hc = c;
			object state = null;
			Table t = new Table(script);
			t["n"] = hc.N;
			t["fixed"] = hc.Fixed;
			t["make"] = (Func<int, int>)(n => { state = hc.Make(script, n); return n; });
			t["run"] = (Func<double>)(() => hc.Run(script, state));
			host[hc.Name] = t;
			names.Append(DynValue.NewString(hc.Name));
		}

		script.DoFile(args[0]);
		return 0;
	}
}
