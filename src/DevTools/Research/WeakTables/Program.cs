// What a weak table can rely on, for each collector (docs/research/2026-12-24-weak-tables.md). No MoonSharp in it.
//   works: entries of a table with weak keys, taken out for one blocking collection and put back: which of them are left?
//   times: ms of that for N entries, dead or alive, next to LIVE other objects, against the collection alone
//   reads: ns of a read through a Dictionary, a WeakReference and a ConditionalWeakTable
using System; using System.Collections.Generic; using System.Diagnostics; using System.Runtime.CompilerServices; using System.Threading;

class Key { public object Ref; public int Number; }
class Box { public object Key, Value; }
struct Entry { public object Key, Value; }

static class Program
{
	static object[] s_Live; static readonly List<Key> s_Host = new List<Key>(); static object s_Sink;

	// One collection in which the entries are ephemerons: the value lives as long as the key does.
	[MethodImpl(MethodImplOptions.NoInlining)]
	static WeakReference[] TakeOut(Entry[][] tables, ConditionalWeakTable<object, Box> boxes)
	{
		int n = 0; foreach (Entry[] t in tables) n += t.Length;
		var keys = new WeakReference[n]; int k = 0;
		for (int t = 0; t < tables.Length; t++)
			for (int i = 0; i < tables[t].Length; i++)
			{
				ref Entry e = ref tables[t][i];
				keys[k++] = new WeakReference(e.Key);
				boxes.Add(e.Key, new Box { Key = e.Key, Value = e.Value });
				e = default(Entry);
			}
		return keys;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	static int PutBack(Entry[][] tables, WeakReference[] keys, ConditionalWeakTable<object, Box> boxes)
	{
		int k = 0, left = 0;
		for (int t = 0; t < tables.Length; t++)
			for (int i = 0; i < tables[t].Length; i++)
			{
				object key = keys[k++].Target; Box box;
				if (key != null && boxes.TryGetValue(key, out box)) { tables[t][i] = new Entry { Key = box.Key, Value = box.Value }; left++; }
			}
		return left;
	}

	static void Elsewhere(Action a) { var t = new Thread(() => a(), 1 << 20); t.Start(); t.Join(); }

	static int Collect(params Entry[][] tables)
	{
		var boxes = new ConditionalWeakTable<object, Box>(); WeakReference[] keys = null;
		Elsewhere(() => keys = TakeOut(tables, boxes));
		GC.Collect();
		return PutBack(tables, keys, boxes);
	}

	static void Works(string what, int most, int least, Func<Entry[][]> make)
	{
		Entry[][] tables = null; s_Host.Clear();
		Elsewhere(() => tables = make());
		int left = Collect(tables); bool whole = true;
		foreach (Entry[] t in tables) foreach (Entry e in t) if (e.Key != null && e.Value == null) whole = false;
		Console.WriteLine("{0,-46} {1,6} left, {2}", what, left, left <= most && left >= least && whole ? "right" : "WRONG: " + least + " to " + most);
	}

	static Entry[] Fill(int n, Func<int, Key, object> value, bool host)
	{
		var t = new Entry[n];
		for (int i = 0; i < n; i++) { var k = new Key { Number = i }; t[i] = new Entry { Key = k, Value = value(i, k) }; if (host) s_Host.Add(k); }
		return t;
	}

	static double Ms(Action a) { double best = 1e9; for (int r = 0; r < 5; r++) { var w = Stopwatch.StartNew(); a(); best = Math.Min(best, w.Elapsed.TotalMilliseconds); } return best; }

	static void Main(string[] args)
	{
		const int N = 10000, Few = N / 100; // a conservative collector may keep a few
		Works("keys nobody holds", Few, 0, () => new[] { Fill(N, (i, k) => "v", false) });
		Works("keys the host holds", N, N, () => new[] { Fill(N, (i, k) => new Key(), true) });
		Works("values that hold their key", Few, 0, () => new[] { Fill(N, (i, k) => new Key { Ref = k }, false) });
		Works("the same, keys held", N, N, () => new[] { Fill(N, (i, k) => new Key { Ref = k }, true) });
		// a chain of 1,000 through two tables: the value of one entry is the key of the next
		foreach (bool held in new[] { false, true })
			Works("a chain through two tables, first key " + (held ? "held" : "dropped"), held ? 1000 : 10, held ? 1000 : 0, () =>
			{
				var a = new List<Entry>(); var b = new List<Entry>(); var key = new Key(); if (held) s_Host.Add(key);
				for (int i = 0; i < 1000; i++) { var next = new Key { Number = i }; (i % 2 == 0 ? a : b).Add(new Entry { Key = key, Value = next }); key = next; }
				return new[] { a.ToArray(), b.ToArray() };
			});

		// Is what stays of a dropped chain chance (one word on a stack) or a rule? Twenty chains, each collected three times.
		var kept = new List<string>();
		for (int c = 0; c < 20; c++)
		{
			Entry[][] chain = null; s_Host.Clear();
			Elsewhere(() =>
			{
				var a = new Entry[1000]; var key = new Key();
				for (int i = 0; i < 1000; i++) { var next = new Key(); a[i] = new Entry { Key = key, Value = next }; key = next; }
				chain = new[] { a };
			});
			string counts = "";
			for (int r = 0; r < 3; r++) { Elsewhere(() => chain[0] = Array.FindAll(chain[0], e => e.Key != null)); counts += (r > 0 ? "/" : "") + Collect(chain); }
			kept.Add(counts);
		}
		Console.WriteLine("dropped chains, links left after 1/2/3 collections: " + string.Join(" ", kept.ToArray()));

		int live = int.Parse(args[0]); var random = new Random(1); s_Live = new object[live];
		for (int i = 0; i < live; i++) s_Live[i] = new byte[random.Next(200)];
		GC.Collect();
		Console.WriteLine("collection alone, {0} other objects: {1:0.0} ms", live, Ms(() => GC.Collect()));

		foreach (int n in new[] { 100, 10000, 100000 })
			foreach (bool host in new[] { false, true })
			{
				double best = 1e9;
				for (int r = 0; r < 5; r++)
				{
					Entry[] t = null; s_Host.Clear(); Elsewhere(() => t = Fill(n, (i, k) => new Key { Ref = k }, host)); GC.Collect();
					var w = Stopwatch.StartNew(); Collect(t); best = Math.Min(best, w.Elapsed.TotalMilliseconds);
				}
				Console.WriteLine("{0,7} entries, keys {1}: {2:0.0} ms", n, host ? "alive  " : "dropped", best);
			}

		const int K = 1000, Reads = 2000000; var keys = new Key[K]; var d = new Dictionary<object, object>(); var cwt = new ConditionalWeakTable<object, object>(); var weak = new WeakReference[K];
		for (int i = 0; i < K; i++) { keys[i] = new Key(); d[keys[i]] = keys[i]; cwt.Add(keys[i], keys[i]); weak[i] = new WeakReference(keys[i]); }
		object o;
		double a1 = Ms(() => { for (int i = 0; i < Reads; i++) { d.TryGetValue(keys[i % K], out o); s_Sink = o; } });
		double a2 = Ms(() => { for (int i = 0; i < Reads; i++) s_Sink = weak[i % K].Target; });
		double a3 = Ms(() => { for (int i = 0; i < Reads; i++) { cwt.TryGetValue(keys[i % K], out o); s_Sink = o; } });
		Console.WriteLine("ns per read: Dictionary {0:0}, WeakReference {1:0}, ConditionalWeakTable {2:0}", a1 * 1e6 / Reads, a2 * 1e6 / Reads, a3 * 1e6 / Reads);
	}
}
