// How far Script.MemoryLimit is from the memory of an IL2CPP player: a script fills its limit of 16 MB with one kind of value, and the
// program prints what MoonSharp counts, what the heap holds after full collections, and the size of the heap. One process per kind,
// because the heap does not get smaller again. First run at commit a58f0e37 and again at 242a5913, with 6000.0.85f1, Low, on x64 Linux:
//   INCREMENTAL=3 ARCH=x64 unity-il2cpp.sh DATA OUT il2cpp/MemoryLimit.cs tables
//   (cd OUT/build && for kind in empty records strings long numbers closures keys garbage; do ./app $kind; done)
using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MoonSharp.Interpreter;

static class MemoryLimit
{
	const long LIMIT = 16L << 20;
	const double MB = 1 << 20;

	[DllImport("__Internal")]
	static extern long il2cpp_gc_get_heap_size();

	static string Code(string kind)
	{
		string value;

		switch (kind)
		{
			case "tables": value = "{ i }"; break;
			case "empty": value = "{}"; break;
			case "records": value = "{ x = i, y = i, name = 'n' }"; break;
			case "strings": value = "'item number ' .. i"; break;
			case "long": value = "('x'):rep(1000) .. i"; break;
			case "numbers": value = "i"; break;
			case "closures": value = "function() return i end"; break;
			case "keys": return "keep = {} for i = 1, 1e9 do keep['key' .. i] = i end";
			case "garbage": return "for i = 1, 3e6 do local t = { i } end";
			default: throw new ArgumentException(kind);
		}

		return "keep = {} for i = 1, 1e9 do keep[i] = " + value + " end";
	}

	// Not inlined, so that no local of the caller holds what the script made.
	[MethodImpl(MethodImplOptions.NoInlining)]
	static string Fill(Script script, string kind)
	{
		try
		{
			script.DoString(Code(kind));
			return "ran to its end";
		}
		catch (ScriptRuntimeException e)
		{
			return e.Message;
		}
	}

	static long Held()
	{
		for (int i = 0; i < 3; i++)
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
		}

		return GC.GetTotalMemory(true);
	}

	// The collector takes old words on the stack for references.
	[MethodImpl(MethodImplOptions.NoInlining)]
	static long Wipe(int depth)
	{
		Span<long> words = stackalloc long[512];
		words.Clear();
		return depth == 0 ? words[3] : Wipe(depth - 1) + words[depth];
	}

	static void Main(string[] args)
	{
		// What the first script of a process leaves is not the limit's.
		Fill(new Script(CoreModules.Preset_Complete) { MemoryLimit = LIMIT / 64 }, args[0]);
		Wipe(20);

		var script = new Script(CoreModules.Preset_Complete);
		long before = Held(), heap = il2cpp_gc_get_heap_size();
		script.MemoryLimit = LIMIT;
		string end = Fill(script, args[0]);
		Wipe(20);
		long counted = script.MeasureMemory();
		Wipe(20);
		long held = Held() - before;

		Console.WriteLine("LIMIT {0}: counted {1:F2} MB, held {2:F2}, heap {3:F1} -> {4:F1}, {5}", args[0], counted / MB, held / MB,
			heap / MB, il2cpp_gc_get_heap_size() / MB, end);
		GC.KeepAlive(script);
	}
}
