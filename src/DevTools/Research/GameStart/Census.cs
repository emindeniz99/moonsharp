#if NET8_0_OR_GREATER
using System;
using System.Collections.Generic;
using System.Diagnostics.Tracing;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using MoonSharp.Interpreter;

// What the kept memory and the garbage are made of, by type. .NET only.
static partial class GameStart
{
	const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

	static int SizeOf(Type t)
	{
		if (!t.IsValueType) return 8;
		return (int)typeof(Unsafe).GetMethod("SizeOf").MakeGenericMethod(t).Invoke(null, null);
	}

	static readonly Dictionary<Type, (long size, List<FieldInfo> refs)> s_Layouts = new Dictionary<Type, (long, List<FieldInfo>)>();

	// The bytes of an object as the 64-bit runtimes lay it out, header included, and its fields that can hold references.
	static (long size, List<FieldInfo> refs) Layout(Type type)
	{
		if (s_Layouts.TryGetValue(type, out var known)) return known;
		long size = 16;
		var refs = new List<FieldInfo>();

		for (Type t = type; t != null; t = t.BaseType)
			foreach (FieldInfo f in t.GetFields(Fields))
			{
				if (f.FieldType.IsPointer || f.FieldType.IsByRefLike) { size += 8; continue; }
				size += SizeOf(f.FieldType);
				if (!f.FieldType.IsPrimitive && !f.FieldType.IsEnum) refs.Add(f);
			}

		return s_Layouts[type] = ((size + 7) / 8 * 8, refs);
	}

	static void Walk(object root, Dictionary<string, (long n, long bytes)> found)
	{
		var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
		var stack = new Stack<object>();
		stack.Push(root);

		while (stack.Count > 0)
		{
			object o = stack.Pop();
			Type t = o.GetType();
			bool boxed = t.IsValueType;
			// A value type field comes boxed from reflection: only its references count.
			if (!boxed && (!seen.Add(o) || o is MemberInfo || o is Assembly || o is Module || o is Thread || o is System.IO.Stream)) continue;
			long size = 0;

			if (o is string text) size = 22 + 2 * text.Length;
			else if (o is Array array)
			{
				Type e = t.GetElementType();
				size = 24 + array.LongLength * SizeOf(e);
				if (!e.IsPrimitive && !e.IsEnum) foreach (object item in array) if (item != null) stack.Push(item);
			}
			else
			{
				var layout = Layout(t);
				size = layout.size;
				foreach (FieldInfo f in layout.refs) { object v = f.GetValue(o); if (v != null) stack.Push(v); }
			}

			if (boxed) continue;
			found.TryGetValue(t.ToString(), out var x);
			found[t.ToString()] = (x.n + 1, x.bytes + (size + 7) / 8 * 8);
		}
	}

	static void Census(string variant)
	{
		var before = new Dictionary<string, (long n, long bytes)>();
		var after = new Dictionary<string, (long n, long bytes)>();
		Script s = new Script(CoreModules.Preset_SoftSandbox);
		Walk(s, before);
		DynValue chunk = Load(variant)(s);
		Walk(s, after);

		var grown = after.Select(p => { before.TryGetValue(p.Key, out var b); return (p.Key, n: p.Value.n - b.n, bytes: p.Value.bytes - b.bytes); }).ToList();
		Console.WriteLine("kept by a load of {0}: {1:F0} KB; new Script {2:F0} KB", variant, grown.Sum(g => g.bytes) / 1024.0, before.Values.Sum(b => b.bytes) / 1024.0);
		foreach (var g in grown.OrderByDescending(g => g.bytes).Take(14)) Console.WriteLine("{0,9} {1,9:F1} KB  {2}", g.n, g.bytes / 1024.0, g.Key);

		// Which fields the instructions use, and how many of their constants are different.
		object byteCode = typeof(Closure).GetField("Chunk", Fields).GetValue(chunk.Function);
		var code = ((System.Collections.IEnumerable)byteCode.GetType().GetField("Code").GetValue(byteCode)).Cast<object>().ToList();
		foreach (FieldInfo f in code[0].GetType().GetFields(Fields).Where(f => !f.FieldType.IsEnum))
		{
			var values = code.Select(i => f.GetValue(i)).Where(v => v != null && !v.Equals(0)).ToList();
			Console.WriteLine("{0,9} of {1} instructions use {2}, {3} objects, {4} values", values.Count, code.Count, f.Name,
				f.FieldType.IsValueType ? 0 : new HashSet<object>(values, ReferenceEqualityComparer.Instance).Count, values.Select(v => v.ToString()).Distinct().Count());
		}
		GC.KeepAlive(chunk);
	}

	sealed class Ticks : EventListener
	{
		public readonly Dictionary<string, long> Bytes = new Dictionary<string, long>();
		protected override void OnEventSourceCreated(EventSource source)
		{
			if (source.Name == "Microsoft-Windows-DotNETRuntime") EnableEvents(source, EventLevel.Verbose, (EventKeywords)1);
		}
		protected override void OnEventWritten(EventWrittenEventArgs e)
		{
			if (e.EventName == null || !e.EventName.StartsWith("GCAllocationTick")) return;
			string type = (string)e.Payload[e.PayloadNames.IndexOf("TypeName")];
			long amount = Convert.ToInt64(e.Payload[e.PayloadNames.IndexOf("AllocationAmount64")]);
			lock (Bytes) { Bytes.TryGetValue(type, out long b); Bytes[type] = b + amount; }
		}
	}

	// Sampled by the runtime, one allocation in about 100 KB.
	static void Garbage(string variant)
	{
		var load = Load(variant);
		using (var ticks = new Ticks())
		{
			for (int i = 0; i < 60; i++) load(new Script(CoreModules.Preset_SoftSandbox));
			Thread.Sleep(300);
			lock (ticks.Bytes)
			{
				double total = ticks.Bytes.Values.Sum();
				Console.WriteLine("allocated by a load of {0}: {1:F0} KB, by type", variant, total / 60 / 1024);
				foreach (var p in ticks.Bytes.OrderByDescending(p => p.Value).Take(24)) Console.WriteLine("{0,6:P1}  {1}", p.Value / total, p.Key);
			}
		}
	}
}
#endif
