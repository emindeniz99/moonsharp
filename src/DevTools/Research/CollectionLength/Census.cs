#if !ENABLE_IL2CPP
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MoonSharp.Interpreter;

// What a collection walks through, by class, with the sizes of 64-bit IL2CPP: a header of 16 bytes (an array 32), and the collector
// adds a byte and rounds up to 16, or to 4 KB past 2 KB. "Slots" are the places for a reference that it reads, "null" those without one.
static partial class CollectionLength
{
	const BindingFlags AllFields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

	sealed class Row { public long Objects, Bytes, Slots, Null; }

	static readonly Dictionary<Type, List<FieldInfo>> s_Fields = new Dictionary<Type, List<FieldInfo>>();
	static readonly Dictionary<Type, bool> s_HasReferences = new Dictionary<Type, bool>();

	static List<FieldInfo> FieldsOf(Type type)
	{
		List<FieldInfo> fields;
		if (s_Fields.TryGetValue(type, out fields)) return fields;
		fields = new List<FieldInfo>();
		for (Type t = type; t != null; t = t.BaseType) fields.AddRange(t.GetFields(AllFields));
		return s_Fields[type] = fields;
	}

	static bool HasReferences(Type t)
	{
		if (!t.IsValueType) return !t.IsPointer;
		bool has;
		if (t.IsPrimitive || t.IsEnum) return false;
		if (s_HasReferences.TryGetValue(t, out has)) return has;
		return s_HasReferences[t] = FieldsOf(t).Any(f => HasReferences(f.FieldType));
	}

	static int Align(Type t)
	{
		if (!t.IsValueType || t.IsPointer) return 8;
		if (t.IsEnum) t = Enum.GetUnderlyingType(t);
		if (t.IsPrimitive) return t == typeof(IntPtr) || t == typeof(UIntPtr) ? 8 : System.Runtime.InteropServices.Marshal.SizeOf(t == typeof(bool) ? typeof(byte) : t == typeof(char) ? typeof(short) : t);
		return FieldsOf(t).Select(f => Align(f.FieldType)).DefaultIfEmpty(1).Max();
	}

	static int Size(Type t)
	{
		if (!t.IsValueType || t.IsPrimitive || t.IsEnum || t.IsPointer) return Align(t);
		int size = 0;
		foreach (FieldInfo f in FieldsOf(t)) { int a = Align(f.FieldType); size = (size + a - 1) / a * a + Size(f.FieldType); }
		int whole = Align(t);
		return Math.Max(1, (size + whole - 1) / whole * whole);
	}

	static readonly Dictionary<Type, long> s_Sizes = new Dictionary<Type, long>();

	static long ObjectSize(Type t)
	{
		long known;
		if (s_Sizes.TryGetValue(t, out known)) return known;
		long size = 16;
		// base class first, as the layout is
		foreach (FieldInfo f in FieldsOf(t).AsEnumerable().Reverse()) { int a = Align(f.FieldType); size = (size + a - 1) / a * a + Size(f.FieldType); }
		return s_Sizes[t] = size;
	}

	static long Rounded(long size) { return size + 1 > 2048 ? (size + 1 + 4095) / 4096 * 4096 : (size + 1 + 15) / 16 * 16; }

	static void Visit(object value, Type declared, Row row, Stack<object> stack)
	{
		if (!declared.IsValueType)
		{
			if (row != null) { row.Slots++; if (value == null) row.Null++; }
			if (value != null) stack.Push(value);
			return;
		}

		foreach (FieldInfo f in FieldsOf(declared))
			if (HasReferences(f.FieldType)) Visit(f.GetValue(value), f.FieldType, row, stack);
	}

	static Dictionary<string, Row> Walk(object root)
	{
		var rows = new Dictionary<string, Row>();
		var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
		var stack = new Stack<object>();
		stack.Push(root);

		while (stack.Count > 0)
		{
			object o = stack.Pop();
			if (o is MemberInfo || o is Assembly || o is Module || o is System.Threading.Thread || o is Pointer || !seen.Add(o)) continue;
			Type t = o.GetType();
			// descriptors and delegates of the bindings are a few, and shared
			Row row;
			if (!rows.TryGetValue(t.ToString(), out row)) rows[t.ToString()] = row = new Row();
			row.Objects++;
			var array = o as Array;

			if (o is string) row.Bytes += Rounded(22 + 2 * ((string)o).Length);
			else if (array != null)
			{
				Type e = t.GetElementType();
				row.Bytes += Rounded(32 + array.LongLength * Size(e));
				if (HasReferences(e)) foreach (object item in array) Visit(item, e, row, stack);
			}
			else
			{
				row.Bytes += Rounded(ObjectSize(t));
				foreach (FieldInfo f in FieldsOf(t)) if (HasReferences(f.FieldType)) Visit(f.GetValue(o), f.FieldType, row, stack);
			}
		}

		return rows;
	}

	static void Census(string folder, string only)
	{
		var before = new Dictionary<string, Row>();
		Dictionary<string, Row> all = null;

		foreach (string part in Build(folder))
		{
			var now = Walk(s_Script);
			if (only != null && part.StartsWith(only)) { Print(part, now, before); return; }
			before = all = now;
		}

		Print("all", all, new Dictionary<string, Row>());
	}

	static void Print(string name, Dictionary<string, Row> rows, Dictionary<string, Row> before)
	{
		var grown = rows.Select(p => { Row b; before.TryGetValue(p.Key, out b); b = b ?? new Row();
			return new { p.Key, Objects = p.Value.Objects - b.Objects, Bytes = p.Value.Bytes - b.Bytes, Slots = p.Value.Slots - b.Slots, Null = p.Value.Null - b.Null }; }).OrderByDescending(g => g.Bytes).ToList();
		Console.WriteLine("{0}: {1} objects, {2} KB, {3} slots, {4} of them null", name, grown.Sum(g => g.Objects), grown.Sum(g => g.Bytes) / 1024, grown.Sum(g => g.Slots), grown.Sum(g => g.Null));
		foreach (var g in grown.Take(24)) Console.WriteLine("{0,8} objects {1,7} KB {2,8} slots {3,8} null  {4}", g.Objects, g.Bytes / 1024, g.Slots, g.Null, g.Key.Replace("MoonSharp.Interpreter.", "").Replace("System.Collections.Generic.", ""));
	}
}
#endif
