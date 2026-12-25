// What the bytes of 'loads kept' are: every object that the loaded functions reach and the script did not hold before, with its
// size on this runtime, by the field of the chunk that holds it.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Debugging;

static class Census
{
#if NET8_0_OR_GREATER
	const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

	sealed class Same : IEqualityComparer<object>
	{
		bool IEqualityComparer<object>.Equals(object a, object b) { return ReferenceEquals(a, b); }
		int IEqualityComparer<object>.GetHashCode(object o) { return RuntimeHelpers.GetHashCode(o); }
	}

	sealed class Part { public long Objects, Bytes, Il2cpp; }

	// What the script held before the loads: the walk goes through it again, because it can hold new objects, but does not count it.
	static HashSet<object> s_Before = new HashSet<object>(new Same());
	static HashSet<object> s_Seen = new HashSet<object>(new Same());
	static readonly Dictionary<string, Part> s_Parts = new Dictionary<string, Part>();
	static readonly Dictionary<string, long> s_Counts = new Dictionary<string, long>();
	static readonly Dictionary<Type, long> s_Sizes = new Dictionary<Type, long>();
	static readonly Dictionary<Type, FieldInfo[]> s_References = new Dictionary<Type, FieldInfo[]>();

	// Measured, not computed: what one new object takes from the heap.
	static long SizeOf(Type type)
	{
		if (!s_Sizes.TryGetValue(type, out long size))
		{
			Func<object> make = type.IsArray ? (Func<object>)(() => Array.CreateInstance(type.GetElementType(), 1000)) : () => FormatterServices.GetUninitializedObject(type);
			GC.SuppressFinalize(make());
			long before = GC.GetAllocatedBytesForCurrentThread();
			object o = make();
			size = GC.GetAllocatedBytesForCurrentThread() - before;
			GC.SuppressFinalize(o);
			if (type.IsArray) size = (size - 24) / 1000; // of an element
			s_Sizes[type] = size;
		}

		return size;
	}

	static void Add(string name, object o)
	{
		if (s_Before.Contains(o)) return;

		// These are in several places: one part for all of them.
		if (o is SymbolRef) name = "both: SymbolRef objects";
		else if (o is SourceRef) name = "positions: SourceRef objects";
		else if (o is string && !name.StartsWith("text", StringComparison.Ordinal)) name = "names and texts of the script";

		long exact, il2cpp;

		if (o is string s)
			exact = il2cpp = 22 + 2 * s.Length;
		else if (o is Array a)
		{
			long items = SizeOf(o.GetType()) * a.Length;
			exact = 24 + items;
			il2cpp = 32 + items;
		}
		else
			exact = il2cpp = SizeOf(o.GetType());

		if (!s_Parts.TryGetValue(name, out Part part)) s_Parts[name] = part = new Part();
		part.Objects++;
		part.Bytes += (exact + 7) & ~7L;
		// il2cpp's collector gives a byte more than asked, in steps of 16, and whole pages from 2 KB on. A model, not a measurement.
		part.Il2cpp += il2cpp < 2048 ? (il2cpp + 16) & ~15L : (il2cpp + 4096) & ~4095L;
	}

	static FieldInfo[] ReferencesOf(Type type)
	{
		if (!s_References.TryGetValue(type, out FieldInfo[] found))
		{
			var fields = new List<FieldInfo>();
			for (Type t = type; t != null; t = t.BaseType)
				fields.AddRange(t.GetFields(Fields).Where(f => !f.FieldType.IsPrimitive && !f.FieldType.IsEnum && !f.FieldType.IsPointer
					&& (!f.FieldType.IsValueType || ReferencesOf(f.FieldType).Length > 0)));
			s_References[type] = found = fields.ToArray();
		}

		return found;
	}

	static bool IsOurs(Type t) { return t.Namespace != null && t.Namespace.StartsWith("MoonSharp", StringComparison.Ordinal); }

	// Everything below `root` that was not seen, into the part `name`; the texts of names into a part of their own.
	static void Walk(string name, object root, bool count)
	{
		var open = new Stack<object>();
		open.Push(root);

		while (open.Count > 0)
		{
			object o = open.Pop();
			if (o == null || o is MemberInfo || o is Delegate || o is System.Threading.Thread || !s_Seen.Add(o)) continue;
			if (count) Add(name, o);
			if (o is string) continue;

			Type type = o.GetType();

			if (type.IsArray)
			{
				Type element = type.GetElementType();
				if (element.IsPrimitive || element.IsEnum || element.IsValueType && ReferencesOf(element).Length == 0) continue;
				if (!element.IsValueType) { foreach (object item in (Array)o) if (item != null) open.Push(item); }
				else foreach (object item in (Array)o) Struct(item, open);
			}
			else
				Struct(o, open);
		}
	}

	static void Struct(object o, Stack<object> open)
	{
		foreach (FieldInfo f in ReferencesOf(o.GetType()))
		{
			object v = f.GetValue(o);
			if (v == null) continue;
			if (f.FieldType.IsValueType) Struct(v, open); else open.Push(v);
		}
	}

	static bool Has(object o, string field) { return o.GetType().GetField(field, Fields) != null; }

	static object Get(object o, string field)
	{
		for (Type t = o.GetType(); t != null; t = t.BaseType)
		{
			FieldInfo f = t.GetField(field, Fields);
			if (f != null) return f.GetValue(o);
		}

		throw new MissingFieldException(o.GetType().Name, field);
	}

	// How long the positions would be as numbers. Four of 16 bits fit when no line has 65,536 characters, and the difference to
	// the position before takes a byte for a number below 64, as Lua's own table of lines does.
	static void Pack(SourceRef[] positions)
	{
		int line = 0;

		foreach (SourceRef r in positions)
		{
			if (r.FromLine > ushort.MaxValue || r.FromChar > ushort.MaxValue || r.ToLine - r.FromLine > ushort.MaxValue || r.ToChar > ushort.MaxValue)
				Count("positions that do not fit into 8 bytes", 1);

			foreach (int n in new[] { r.FromLine - line, r.FromChar, r.ToLine - r.FromLine, r.ToLine == r.FromLine ? r.ToChar - r.FromChar : r.ToChar })
				Count("bytes of the positions as differences", Math.Abs(n) < 64 ? 1 : Math.Abs(n) < 8192 ? 2 : 3);

			line = r.FromLine;
		}
	}

	static void Count(string name, long n) { s_Counts.TryGetValue(name, out long v); s_Counts[name] = v + n; }

	// The caches that the instructions get when they run: each source runs once, for a million instructions at most.
	static string RunAll(string root, List<KeyValuePair<string, string>> sources, double kb)
	{
		int sites = 0, stopped = 0;
		var caches = new HashSet<object>(new Same());
		long bytes = 0;

		foreach (var s in sources)
		{
			var script = new Script(CoreModules.Preset_SoftSandbox | CoreModules.LoadMethods | CoreModules.Debug);
			script.Options.ScriptLoader = new MoonSharp.Interpreter.Loaders.FileSystemScriptLoader()
				{ ModulePaths = new[] { root + "/src/MoonSharp.Interpreter.Tests/TestMore/Modules/?.lua" } };
			script.Options.DebugPrint = text => { };
			script.Options.InterruptHandler = executed => executed > 1000000;
			DynValue f = script.LoadString(s.Value, null, s.Key);
			try { script.Call(f); } catch (InterpreterException e) { stopped++; if (Environment.GetEnvironmentVariable("SHOW") != null) Console.Error.WriteLine(s.Key + ": " + e.DecoratedMessage); }

			foreach (object p in ((Array)Get(Get(f.Function, "Chunk"), "Registers")).Cast<object>().Where(p => p != null))
				foreach (object cache in (Array)Get(p, "Caches"))
				{
					sites++;
					if (cache == null || !caches.Add(cache)) continue;
					var levels = (Array)Get(cache, "m_Levels");
					bytes += SizeOf(cache.GetType()) + (levels == null ? 0 : 24 + SizeOf(levels.GetType()) * levels.Length);
				}
		}

		return string.Format("after one run of each source ({0} of {1} ended with an error or were stopped): {2} of {3} cache sites used, {4:F0} bytes per KB",
			stopped, sources.Count, caches.Count, sites, bytes / kb);
	}

	public static int Run(string root, List<KeyValuePair<string, string>> sources)
	{
		foreach (var s in sources) new Script(CoreModules.None).LoadString(s.Value, null, s.Key);

		// Before the walk: that one makes empty objects of the framework to weigh them, and a collection can meet them later.
		double kb = sources.Sum(s => (long)s.Value.Length) / 1024.0;
		string run = RunAll(root, sources, kb);
		var script = new Script(CoreModules.None);
		var functions = new List<DynValue>();
		List<byte[]> dumps = null;

		if (Environment.GetEnvironmentVariable("BYTECODE") == "1") // the sources as Script.Dump writes them
		{
			dumps = new List<byte[]>();

			foreach (var s in sources)
			{
				var other = new Script(CoreModules.None);
				var stream = new System.IO.MemoryStream();
				other.Dump(other.LoadString(s.Value, null, s.Key), stream);
				dumps.Add(stream.ToArray());
			}
		}

		Walk("before", script, false);
		foreach (var s in sources) Walk("before", s.Key, false);
		s_Before = s_Seen;
		s_Seen = new HashSet<object>(new Same());
		long before = GC.GetTotalMemory(true);
		foreach (var s in sources) functions.Add(dumps == null ? script.LoadString(System.IO.File.ReadAllText(System.IO.Path.Combine(root, s.Key)), null, s.Key) : script.LoadStream(new System.IO.MemoryStream(dumps[functions.Count]), null, s.Key));
		long kept = GC.GetTotalMemory(true) - before;

		foreach (DynValue f in functions)
		{
			object chunk = Get(f.Function, "Chunk");
			object text = Get(chunk, "Text");
			var registers = (Array)Get(chunk, "Registers"); // with up to 8 empty places at the end, as the other arrays
			int count = (int)Get(chunk, "Count");
			Count("stack instructions", count);
			Count("functions with register code", registers.Cast<object>().Count(p => p != null));
			Count("field sites", ((Array)Get(chunk, "Fields")).Length);
			Count("symbols", ((Array)Get(chunk, "Symbols")).Length);
			s_Seen.Add(chunk);
			Add("the objects of a chunk", chunk);

			// The order matters for an object that two parts hold: the first one gets it.
			Walk("text: the source", Get(text, Has(text, "m_Code") ? "m_Code" : "Code"), true);
			foreach (object p in registers.Cast<object>().Where(p => p != null))
			{
				Count("register instructions", ((Array)Get(p, "Code")).Length);
				Count("register constants", ((Array)Get(p, "K")).Length);
				Count("register caches", ((Array)Get(p, "Caches")).Length);
				Count("statements", ((Array)Get(p, "Statements")).Length);
				Count("empty arrays of functions", new[] { "Code", "Stack", "Sources", "K", "Caches", "Statements", "Scopes", "Names" }.Count(f => ((Array)Get(p, f)).Length == 0));
				s_Seen.Add(p);
				Add("register: the RegisterProto objects", p);
				foreach (string field in new[] { "Code", "Stack", "Sources", "K", "Caches", "Keys", "Statements", "Scopes", "Names" })
					Walk("register: " + field, Get(p, field), true);
			}

			Walk("register: the RegisterProto objects", registers, true);
			Walk("stack: instructions", Get(chunk, "Code"), true);
			Walk("stack: constants", Get(chunk, "Constants"), true);
			Walk("both: the arrays of symbols", Get(chunk, "SymbolLists"), true);
			Walk("both: the arrays of symbols", Get(chunk, "Symbols"), true);
			Walk("stack: field sites and their keys", Get(chunk, "Fields"), true);
			Walk("stack: names", Get(chunk, "m_Names"), true);

			var positions = (IEnumerable)Get(chunk, "m_Sources");
			var list = Get(text, "Refs");
			Count("positions", positions.Cast<object>().Count(r => r != null));
			Count("positions that a debugger can stop at", ((IEnumerable)list).Cast<object>().Count());
			Pack(positions.Cast<SourceRef>().Where(r => r != null).ToArray());
			object array = positions;
			s_Seen.Add(array);
			Add("positions: the array of them", array);
			foreach (object r in positions) Walk("positions: SourceRef objects", r, true);
			Walk("positions: number for each stack instruction", Get(chunk, "m_SourceOf"), true);
			foreach (object r in (IEnumerable)list) Walk("positions: SourceRef objects", r, true);
			Walk("positions: the list for a debugger", list, true);
			Walk("both: the list of all names", Get(chunk, "Names"), true);
			Walk("the objects of a chunk", chunk, true);
		}

		foreach (DynValue f in functions) Walk("the closures", f, true);
		Walk("the script's own lists", script, true);

		long bytes = s_Parts.Values.Sum(p => p.Bytes), model = s_Parts.Values.Sum(p => p.Il2cpp);
		Console.WriteLine("kept per KB: {0:F0} bytes on the heap, {1:F0} found by the walk; {2:F0} by the model of il2cpp's heap", kept / kb, bytes / kb, model / kb);
		Console.WriteLine("{0,8} {1,6} {2,9} {3,8}  per KB of source", "bytes", "share", "objects", "il2cpp");

		foreach (var p in s_Parts.OrderByDescending(p => p.Value.Bytes))
			Console.WriteLine("{0,8:F0} {1,5:F1}% {2,9:F2} {3,8:F0}  {4}", p.Value.Bytes / kb, 100.0 * p.Value.Bytes / bytes, p.Value.Objects / kb, p.Value.Il2cpp / kb, p.Key);

		Console.WriteLine();
		foreach (var c in s_Counts) Console.WriteLine("{0,8:F2}  {1}", c.Value / kb, c.Key);
		Console.WriteLine();
		Console.WriteLine(run);
		GC.KeepAlive(functions);
		return 0;
	}
#else
	public static int Run(string root, List<KeyValuePair<string, string>> sources) { throw new NotSupportedException(".NET only"); }
#endif
}
