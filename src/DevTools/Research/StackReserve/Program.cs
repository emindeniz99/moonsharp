using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;
using MoonSharp.Interpreter.Tests.EndToEnd;

// Runs one endless recursion on a thread with a small stack, once per process, and prints how much of the stack was never
// written. See README.md.
unsafe static class Program
{
	[DllImport("libc")] static extern IntPtr pthread_self();
	[DllImport("libc")] static extern int pthread_getattr_np(IntPtr thread, byte* attr);
	[DllImport("libc")] static extern int pthread_attr_getstack(byte* attr, out IntPtr low, out IntPtr size);

	// what a script or the host may do for the first time when little stack is left
	static readonly Dictionary<string, string> s_Leaves = new Dictionary<string, string>
	{
		{ "nothing", "" },
		{ "error", "pcall(function() local x = nil return x.y.z end)" },
		{ "error in C#", "pcall(string.rep)" },
		{ "host exception", "pcall(throws)" },
		{ "number text", "tostring(1.5e300) tonumber('0x1p4') tonumber('1.25') string.format('%5.3f %g %x', 1.5, 2.5, 255)" },
		{ "os.date", "os.date('%c', 0) os.date('*t') os.time({ year = 2020, month = 1, day = 1 })" },
		{ "load", "assert(load('local t = { a = 1, [2] = 3 } for i = 1, 3 do t[i] = function(...) return i, ... end end return t.a == 1 and #t or -t.a'))()" },
		{ "json", "json.serialize(json.parse('{ \"a\": [ 1, 2.5, \"x\", null, { \"b\": true } ] }'))" },
		{ "string.dump", "load(string.dump(function() return 1 end))()" },
		{ "patterns", "('key = value'):match('^(%w+)%s*=%s*(%w+)$') ('abc'):gsub('%w', { a = 'b' }) ('x'):find('x', 1, true)" },
		{ "sort", "table.sort({ 3, 1, 2, 5, 4 }, function(a, b) return a < b end) table.concat({ 1, 2, 3 }, ',')" },
		{ "coroutine", "coroutine.wrap(function() coroutine.yield(1) end)()" },
		{ "traceback", "debug.traceback('x')" },
		{ "file", "local f = io.open('/proc/self/stat') f:read('*a') f:close()" },
		{ "first member of a type", "Late.Create('x').Sum(1, 2) Late.Create('y').Name = 'z'" },
		{ "delegate from a function", "fire(function(a) return a + 1 end)" },
		{ "new Script", "newscript()" },
	};

	public class Late
	{
		public string Name { get; set; }
		public static Late Create(string s) { return new Late { Name = s }; }
		public double Sum(double a, int b = 3) { return a + b; }
		public List<int> List = new List<int> { 1, 2 };
	}

	static Script NewScript(InteropAccessMode mode)
	{
		UserData.RegisterType<Late>(mode);
		Script s = EndlessRecursions.NewScript(mode, Environment.GetEnvironmentVariable("LUA_ERROR_LOCATIONS") == "1");
		s.Globals["throws"] = (Func<int>)(() => throw new ScriptRuntimeException("from C#"));
		s.Globals["fire"] = (Func<Func<double, double>, double>)(f => f(1));
		s.Globals["newscript"] = (Func<double>)(() => new Script(CoreModules.Preset_Complete).DoString("return #'abc'").Number);
		s.Globals["Late"] = typeof(Late);
		return s;
	}

	static string Run(Script s, string chunk)
	{
		try
		{
			DynValue r = s.DoString(chunk);
			return "returned " + r.ToString();
		}
		catch (Exception ex)
		{
			return ex.Message;
		}
	}

	static long Untouched(byte* low, byte* here)
	{
		byte* p = low;
		while (p < here && *(long*)p == 0) p += 8;
		return p - low;
	}

	static int Main(string[] args)
	{
		Script.DefaultOptions.BinaryChunks = BinaryChunks.Allowed; // these programs load what string.dump and Script.Dump give
		if (args.Length == 0)
		{
			foreach (string name in EndlessRecursions.Chunks.Keys) Console.WriteLine("case\t" + name);
			foreach (string name in s_Leaves.Keys) Console.WriteLine("leaf\t" + name);
			return 0;
		}

		string line = null;
		int kilobytes = int.Parse(args[2]);
		InteropAccessMode mode = args.Length > 3 ? (InteropAccessMode)Enum.Parse(typeof(InteropAccessMode), args[3]) : InteropAccessMode.LazyOptimized;

		var thread = new Thread(() =>
		{
			byte* attr = stackalloc byte[256];
			pthread_getattr_np(pthread_self(), attr);
			pthread_attr_getstack(attr, out IntPtr low, out IntPtr size);
			byte here;
			string result;

			if (args[0] == "case")
				result = Run(NewScript(mode), EndlessRecursions.Chunks[args[1]]);
			else
			{
				// How deep the recursion goes, then the leaf for the first time at the last level that runs.
				Script s = NewScript(mode);
				DynValue r = s.DoString("local d = 0 local function f(m) d = d + 1 return (m:gsub('.', f)) end pcall(f, 'a') return d");
				int depth = (int)r.Number;
				result = depth + " levels, " + Run(s, "local d = 0 local function f(m) d = d + 1 if d == " + (depth - 1) + " then " + s_Leaves[args[1]]
					+ " return 'ok' end return (m:gsub('.', f)) end return f('a')");
			}

			// The first bytes can be a guard page of glibc, which has no access; the runtime keeps one more.
			line = Untouched((byte*)low + 8192, &here) / 1024 + "\t" + (long)size / 1024 + "\t" + result.Replace('\n', ' ');
		}, kilobytes * 1024);
		thread.Start();
		thread.Join();
		Console.WriteLine(line);
		return 0;
	}
}
