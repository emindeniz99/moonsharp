using System;
using System.Reflection;
using MoonSharp.Interpreter.Interop;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Allocation budgets for VM workloads, in bytes per loop iteration. Allocation is what makes MoonSharp
	/// slow on Unity's Boehm collector, and unlike time it is exact and repeatable, so a change that adds an
	/// allocation to a hot path fails here instead of hiding in benchmark noise. A change that removes
	/// allocations lowers the budget in the same commit, so the gain cannot silently come back.
	///
	/// Measured with GC.GetAllocatedBytesForCurrentThread on 64-bit .NET 8 or later; other runtimes (Mono,
	/// IL2CPP, .NET Framework) skip, because object sizes and runtime allocations differ there. Each workload
	/// runs n and 2n iterations and the difference of the two counts is divided by n, which cancels the fixed
	/// cost of the call itself.
	///
	/// The workloads are the ones in src/DevTools/Benchmarks/LuaWorkloads.cs. The idea of pinning allocation
	/// counts in unit tests comes from Jint:
	/// https://github.com/sebastienros/jint/blob/9ec2352c222dff6b7bff806d16b087cf0f1e6384/Jint.Tests/Runtime/SlotLocationCacheTests.cs#L250-L267
	/// </summary>
	[TestFixture]
	[EveryLuaVersion]
	public class AllocationBudgetTests
	{
		const int N = 4000;

		static readonly Func<long> s_AllocatedBytes = FindAllocatedBytesCounter();

		/// <summary>null where the runtime does not count.</summary>
		internal static Func<long> FindAllocatedBytesCounter()
		{
#if ENABLE_IL2CPP
			// It is there, but libil2cpp has no code for it: a call runs into whatever function comes next.
			return null;
#else
			// Not in the netstandard2.0 surface, so bind it at run time.
			MethodInfo mi = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);

			if (mi == null)
				return null;

			return (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), mi);
#endif
		}

		internal static long AllocatedBytes()
		{
			return s_AllocatedBytes();
		}

		/// <summary>
		/// The bytes that objects hold after a full collection. GC.GetTotalMemory is not that with .NET's older collector, which macOS
		/// has (DOTNET_GCName=libclrgc.so on Linux): it said 10 MB of a heap that had 6.
		/// </summary>
		internal static long LiveBytes()
		{
			long total = GC.GetTotalMemory(true);
			MethodInfo mi = typeof(GC).GetMethod("GetGCMemoryInfo", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);

			if (mi == null)
				return total;

			object info = mi.Invoke(null, null);
			return (long)info.GetType().GetProperty("HeapSizeBytes").GetValue(info, null) - (long)info.GetType().GetProperty("FragmentedBytes").GetValue(info, null);
		}

		internal static void SkipUnlessMeasurable()
		{
			bool coreClr64 = Environment.Version.Major >= 8 && IntPtr.Size == 8 && Type.GetType("Mono.Runtime") == null;

			if (s_AllocatedBytes == null || !coreClr64)
			{
				TestRunner.Skip();
				Assert.Ignore("allocation budgets are measured on 64-bit .NET 8 or later");
			}
		}

		/// <summary>
		/// Bytes allocated per iteration by run(n), without the fixed per-call cost.
		/// </summary>
		internal static double BytesPerIteration(Action<long> run, long n)
		{
			run(n); // warm-up: JIT, lazy caches, stack growth
			run(2 * n);

			long a = s_AllocatedBytes();
			run(n);
			long b = s_AllocatedBytes();
			run(2 * n);
			long c = s_AllocatedBytes();

			return ((c - b) - (b - a)) / (double)n;
		}

		internal static Action<long> LuaLoop(Script script, string source)
		{
			DynValue fn = script.DoString(source);
			return n => script.Call(fn, DynValue.NewNumber(n));
		}

		// A measured call can hold an allocation that is not the loop's: CI failed on "216.0 bytes per iteration,
		// budget 216.0", less than 200 bytes over in 4000 iterations. One more object per iteration is at least
		// 24 bytes on 64-bit, so this hides none.
		const double OneOffAllocations = 1;

		internal static void AssertBudget(string workload, Action<long> run, long n, double budget)
		{
			double measured = BytesPerIteration(run, n);

			// CI also saw 3,072 bytes once in 1000 iterations. What the loop allocates is in every measurement, so the
			// lowest of three hides none of it.
			for (int again = 0; again < 2 && measured > budget + OneOffAllocations; again++)
				measured = Math.Min(measured, BytesPerIteration(run, n));

			// MOONSHARP_ALLOC_REPORT=1 prints every measurement, to set budgets after a change.
			if (Environment.GetEnvironmentVariable("MOONSHARP_ALLOC_REPORT") != null)
				Console.WriteLine("ALLOC {0}: {1:0.0} bytes per iteration, budget {2:0.0}", workload, measured, budget);

			Assert.IsTrue(measured <= budget + OneOffAllocations, string.Format(
				"{0}: {1:0.000} bytes per iteration, budget {2:0.0}. If the increase is intended, raise the budget and say why in the commit.",
				workload, measured, budget));
		}

		internal static void AssertLuaBudget(string workload, string source, double budget, long n = N)
		{
			SkipUnlessMeasurable();
			AssertBudget(workload, LuaLoop(new Script(), source), n, budget);
		}

		public class Calc
		{
			public int Value { get; set; } = 1;
			public int Add(int a, int b) { return a + b; }
		}

		// ---------------------------------------------------------------------------------------------
		// A generic for keeps its iterator, its state and its control variable in three places on the value stack,
		// as Lua does: a loop over pairs or ipairs made a tuple and an array, 240 to 290 bytes, however it ended.

		static readonly string[,] GenericForLoops =
		{
			{ "pairs", "for k, v in pairs(map) do s = s + v end" },
			{ "ipairs", "for j, v in ipairs(list) do s = s + v end" },
			{ "next", "for k, v in next, map do s = s + v end" },
			{ "one variable", "for k in pairs(map) do s = s + 1 end" },
			{ "three variables", "for k, v, w in pairs(map) do s = s + v end" },
			{ "break", "for k, v in pairs(map) do s = s + v break end" },
			{ "break in ipairs", "for j, v in ipairs(list) do if j == 2 then break end end" },
			{ "goto", "for k, v in pairs(map) do goto out end ::out::" },
			{ "return", "s = s + first(map)" },
			{ "nested", "for j, v in ipairs(list) do for k, w in pairs(map) do s = s + w end end" },
			{ "empty", "for k, v in pairs(none) do s = s + v end" },
			{ "a Lua iterator", "for j in count, 3, 0 do s = s + j end" },
			{ "Luau: a table", "for k, v in map do s = s + v end" },
			{ "Luau: a list and break", "for j, v in list do if j == 2 then break end end" },
		};

		[Test]
		public void AllocationBudget_AGenericForMakesNoGarbage()
		{
			SkipUnlessMeasurable();

			var over = new System.Collections.Generic.List<string>();

			for (int c = 0; c < GenericForLoops.GetLength(0); c++)
			{
				Script script = new Script();

				if (GenericForLoops[c, 0].StartsWith("Luau"))
					script.Options.LuauFeatures = LuauFeatures.GeneralizedIteration;

				Action<long> loop = LuaLoop(script, @"
					local map, list, none = { a = 1, b = 2, c = 3 }, { 1, 2, 3 }, {}
					local function first(t) for k, v in pairs(t) do return v end end
					local function count(to, j) if j < to then return j + 1 end end
					return function(n)
						local s = 0
						for i = 1, n do " + GenericForLoops[c, 1] + @" end
						return s
					end");

				// the lowest of three, as AssertBudget takes it
				double bytes = Math.Min(BytesPerIteration(loop, N), Math.Min(BytesPerIteration(loop, N), BytesPerIteration(loop, N)));

				if (bytes > OneOffAllocations)
					over.Add(GenericForLoops[c, 0] + " " + bytes.ToString("0", System.Globalization.CultureInfo.InvariantCulture));
			}

			Assert.AreEqual(0, over.Count, "bytes per loop: " + string.Join(", ", over.ToArray()));
		}

		// ---------------------------------------------------------------------------------------------
		// The harness itself

		[Test]
		public void AllocationBudget_HarnessSeesOneExtraAllocation()
		{
			// The same Lua -> C# loop twice; the second callback allocates one more object per call.
			// The harness must report exactly that object's size, and the budget of the plain loop
			// must reject the second one.
			SkipUnlessMeasurable();

			const string loop = "local f = f\nreturn function(n) local s = 0 for i = 1, n do s = s + f(i) end return s end";

			Script plain = new Script();
			plain.Globals["f"] = DynValue.NewCallback((ctx, args) => DynValue.NewNumber(args[0].Number + 1));

			object keep = null;
			Script extra = new Script();
			extra.Globals["f"] = DynValue.NewCallback((ctx, args) => { keep = new object(); return DynValue.NewNumber(args[0].Number + 1); });

			double basePerIter = BytesPerIteration(LuaLoop(plain, loop), N);
			double extraPerIter = BytesPerIteration(LuaLoop(extra, loop), N);

			Assert.AreEqual(IntPtr.Size * 3, Math.Round(extraPerIter - basePerIter), "one System.Object per iteration");
			Assert.IsNotNull(keep);
			Assert.Throws<AssertionException>(() => AssertBudget("lua_to_cs_call1 + object", LuaLoop(extra, loop), N, basePerIter));
		}

		[Test]
		public void AllocationBudget_OneOffAllocationIsNotAnOverrun()
		{
			// One object in the measured call must pass; the same object in every iteration must still fail.
			SkipUnlessMeasurable();

			object keep = null;
			int call = 0;
			Action<long> oneOff = n => { if (++call == 4) keep = new object(); };
			Action<long> everyTime = n => { for (long i = 0; i < n; i++) keep = new object(); };

			AssertBudget("one object in the last call", oneOff, N, 0);
			Assert.AreEqual(4, call);
			Assert.IsNotNull(keep);
			Assert.Throws<AssertionException>(() => AssertBudget("one object per iteration", everyTime, N, 0));
		}

		// ---------------------------------------------------------------------------------------------
		// Budgets. Lower a row when a change removes allocations from that workload.

		// For loops that allocate nothing per iteration; any per-iteration allocation is at least 24 bytes.
		const double NoAllocation = 1;

		[Test]
		public void AllocationBudget_EmptyLoop()
		{
			AssertLuaBudget("empty_loop", "return function(n) for i = 1, n do end end", NoAllocation);
		}

		sealed class RunDebugger : Debugging.IDebugger
		{
			public Debugging.DebuggerCaps GetDebuggerCaps() { return Debugging.DebuggerCaps.CanDebugSourceCode; }
			public void SetDebugService(Debugging.DebugService debugService) { }
			public void SetSourceCode(Debugging.SourceCode sourceCode) { }
			public void SetByteCode(string[] byteCode) { }
			public bool IsPauseRequested() { return false; }
			public bool SignalRuntimeException(ScriptRuntimeException ex) { return false; }
			public void SignalExecutionEnded() { }
			public void Update(Debugging.WatchType watchType, System.Collections.Generic.IEnumerable<Debugging.WatchItem> items, int stackFrameIndex) { }
			public System.Collections.Generic.List<DynamicExpression> GetWatchItems() { return new System.Collections.Generic.List<DynamicExpression>(); }
			public void RefreshBreakpoints(System.Collections.Generic.IEnumerable<Debugging.SourceRef> refs) { }
			public Debugging.DebuggerAction GetAction(int ip, Debugging.SourceRef sourceref) { return new Debugging.DebuggerAction() { Action = Debugging.DebuggerAction.ActionType.Run }; }
		}

		[Test]
		public void AllocationBudget_LoopUnderADebugger()
		{
			// The loop made an array for every instruction that a debugger looks at: 56 bytes each, 448 for one pass here.
			SkipUnlessMeasurable();
			Script script = new Script(CoreModules.None);
			script.AttachDebugger(new RunDebugger());
			AssertBudget("debugged_loop", LuaLoop(script, "return function(n) local x = 0 for i = 1, n do x = x + i % 7 end return x end"), N, NoAllocation);
		}

		[Test]
		public void AllocationBudget_FunctionCall()
		{
			AssertLuaBudget("function_call", "local function f(a) return a + 1 end\nreturn function(n) local x = 0 for i = 1, n do x = f(x) end return x end", NoAllocation);
		}

		[Test]
		public void AllocationBudget_MethodCall()
		{
			// Tables store numbers as VM values: the update of self.v allocates nothing (40 bytes before).
			AssertLuaBudget("method_call", "local C = {} C.__index = C\nfunction C:inc() self.v = self.v + 1 end\nlocal o = setmetatable({ v = 0 }, C)\nreturn function(n) for i = 1, n do o:inc() end return o.v end", NoAllocation);
		}

		[Test]
		public void AllocationBudget_MethodCallOnManyObjects()
		{
			// One call site over eight instances of one class, each with a fractional field.
			AssertLuaBudget("method_call_many_objects", "local C = {} C.__index = C\nfunction C:get() return self.v end\nlocal objs = {} for k = 1, 8 do objs[k] = setmetatable({ v = k + 0.5 }, C) end\nreturn function(n) local s = 0 for i = 1, n do s = s + objs[i % 8 + 1]:get() end return s end", NoAllocation);
		}

		[Test]
		public void AllocationBudget_FloatFieldWrites()
		{
			// The nbody pattern: fractional fields of same-shaped tables read and written (40 bytes per
			// stored number before tables stored VM values).
			AssertLuaBudget("float_field_writes", "local bodies = {} for k = 1, 4 do bodies[k] = { x = k * 0.5, vx = 0.25 } end\nreturn function(n) for i = 1, n do local b = bodies[i % 4 + 1] b.vx = b.vx * 0.999 b.x = b.x + b.vx * 0.01 end end", NoAllocation);
		}

		[Test]
		public void AllocationBudget_Metamethods()
		{
			// Lua-CSharp's "metamethods" case per iteration: __add and an __index function. Metamethods are
			// read from the metatable as VM values, without a DynValue.
			AssertLuaBudget("metamethods", "local mt = { __add = function(a, b) return a.x + b.x end, __index = function(t, k) return 5 end }\nlocal a, b = setmetatable({ x = 3 }, mt), setmetatable({ x = 4 }, mt)\nreturn function(n) local s = 0 for i = 1, n do s = s + (a + b) + a.missing end return s end", NoAllocation);
		}

		[Test]
		public void AllocationBudget_TableArrayRead()
		{
			AssertLuaBudget("table_array_read", "local t = {} for i = 1, 1024 do t[i] = i end\nreturn function(n) local s, j = 0, 1 for i = 1, n do s = s + t[j] j = j + 1 if j > 1024 then j = 1 end end return s end", NoAllocation);
		}

		[Test]
		public void AllocationBudget_TableHashSetGet()
		{
			// 40 bytes before tables stored VM values: the stored number's DynValue.
			AssertLuaBudget("table_hash_set_get", "local keys = {} for i = 1, 64 do keys[i] = 'key' .. i end\nreturn function(n) local t, s, j = {}, 0, 1 for i = 1, n do local k = keys[j] t[k] = i s = s + t[k] j = j + 1 if j > 64 then j = 1 end end return s end", NoAllocation);
		}

		[Test]
		public void AllocationBudget_TableConstructors()
		{
			// A constructor sizes both parts of its table for the fields it lists: 920 and 440 bytes before,
			// when the parts grew from four entries.
			AssertLuaBudget("constructor_6_fields", "return function(n) local t for i = 1, n do t = { a = 1, b = 2, c = 3, d = 4, e = 5, f = 6 } end return t.a end", 632);
			AssertLuaBudget("constructor_6_items", "return function(n) local t for i = 1, n do t = { 1, 2, 3, 4, 5, 6 } end return t[1] end", 320);
			AssertLuaBudget("constructor_varargs", "local function f(...) return { ... } end\nreturn function(n) local t for i = 1, n do t = f(1, 2, 3, 4, 5, 6) end return t[1] end", 320);
		}

		[Test]
		public void AllocationBudget_IntMath()
		{
			AssertLuaBudget("int_math", "return function(n) local x = 1 for i = 1, n do x = (x * 31 + i) % 1000003 end return x end", NoAllocation);
		}

		[Test]
		public void AllocationBudget_FloatMath()
		{
			AssertLuaBudget("float_math", "return function(n) local x, y = 0.5, 0.25 for i = 1, n do x = x * 0.5 + y * 0.25 y = y * 0.5 + x / 3.0 + 0.001 end return x + y end", NoAllocation);
		}

		[Test]
		public void AllocationBudget_ClosureCreateCall()
		{
			// 160, was 152. Closure carries the register code (Closure.Register, 8 bytes).
			AssertLuaBudget("closure_create_call", "return function(n) local s = 0 for i = 1, n do local f = function() return i end s = s + f() end return s end", 160);
		}

		[Test]
		public void AllocationBudget_FibRecursive()
		{
			// One iteration is fib(12): 465 Lua calls.
			AssertLuaBudget("fib_recursive", "local function fib(n) if n < 2 then return n end return fib(n - 1) + fib(n - 2) end\nreturn function(n) local s = 0 for i = 1, n do s = s + fib(12) end return s end", NoAllocation, 40);
		}

		[Test]
		public void AllocationBudget_CallsVarArgs()
		{
			// Lua-CSharp's calls-varargs case. '...' stays on the value stack where the caller pushed it: no
			// argument list, no array and no tuple per call (248 bytes before).
			AssertLuaBudget("calls_varargs", "local function f(a, ...) local b, c = ... return a + b + c end\nreturn function(n) local s = 0 for i = 1, n do s = s + f(i, 2, 3) end return s end", NoAllocation);
		}

		[Test]
		public void AllocationBudget_VarArgsForward()
		{
			// '...' passed on to another vararg function, to select('#') and to a library function, and
			// counted: the call copies the values from where they are (808 bytes before).
			AssertLuaBudget("varargs_forward", "local function g(...) return select('#', ...) + math.max(...) end\nlocal function f(...) return g(...) end\nreturn function(n) local s = 0 for i = 1, n do s = s + f(1, 2, 3) end return s end", NoAllocation);
		}

		[Test]
		public void AllocationBudget_ReturnVarArgs()
		{
			// return ... with one value returns it as it is (184 bytes before: the '...' tuple, and a DynValue
			// for the value once it lived on the stack).
			AssertLuaBudget("return_varargs", "local function e(...) return ... end\nreturn function(n) local s = 0 for i = 1, n do s = s + e(i) end return s end", NoAllocation);
		}

		[Test]
		public void AllocationBudget_SeveralResults()
		{
			// The results go from the function's frame to the locals, the arguments or the table that take them
			// (160 bytes before: an array, a tuple and a DynValue for each number). A function on the way that
			// returns them changes nothing. The table is the one of a call.
			AssertLuaBudget("results_to_locals", "local function f(i) return i + 5000, i + 6000 end\nlocal function g(i) return f(i) end\nreturn function(n) local s = 0 for i = 1, n do local a, b = g(i) s = s + a + b end return s end", NoAllocation);
			AssertLuaBudget("results_to_arguments", "local function f(i) return i + 5000, i + 6000 end\nreturn function(n) local s = 0 for i = 1, n do s = math.max(s, f(i)) end return s end", NoAllocation);
			AssertLuaBudget("results_dropped", "local function f(i) return i + 5000, i + 6000 end\nreturn function(n) for i = 1, n do f(i) end return n end", NoAllocation);
		}

		[Test]
		public void AllocationBudget_SeveralResultsOfALibraryFunction()
		{
			// The function writes its results to the value stack, where the instruction after the call takes them
			// (128 to 280 bytes more before: an array, a tuple and a DynValue for each result). What is left are the
			// strings, one for gsub and two for match, and the DynValue of the argument of next and modf.
			AssertLuaBudget("find_plain", "local find = string.find\nreturn function(n) local s = 0 for i = 1, n do local a, b = find('key=value', '=', 1, true) s = s + a + b end return s end", NoAllocation);
			AssertLuaBudget("find_condition", "local find = string.find\nreturn function(n) local s = 0 for i = 1, n do if find('key=value', 'v%a+') then s = s + 1 end end return s end", NoAllocation);
			AssertLuaBudget("match_captures", "local match = string.match\nreturn function(n) local s = 0 for i = 1, n do local k, v = match('key=value', '(%a+)=(%a+)') s = s + #k + #v end return s end", 64);
			AssertLuaBudget("gsub", "local gsub = string.gsub\nreturn function(n) local s = 0 for i = 1, n do local r, c = gsub('a b c', ' ', '_') s = s + #r + c end return s end", 32);
			AssertLuaBudget("next", "local t = { x = 1.5 }\nreturn function(n) local s = 0 for i = 1, n do local k, v = next(t) s = s + v end return s end", 40);
			AssertLuaBudget("unpack", "local t, unpack = { 1.5, 2.5, 3.5 }, table.unpack\nreturn function(n) local s = 0 for i = 1, n do local a, b, c = unpack(t) s = s + a + b + c end return s end", NoAllocation);
			AssertLuaBudget("select", "local function f(...) local a, b = select(2, ...) return a + b end\nreturn function(n) local s = 0 for i = 1, n do s = s + f(i, 1.5, 2.5) end return s end", NoAllocation);
			AssertLuaBudget("modf", "local modf = math.modf\nreturn function(n) local s = 0 for i = 1, n do local a, b = modf(i + 0.5) s = s + a + b end return s end", 40);
		}

		[Test]
		public void AllocationBudget_ArgumentsOfStringFunctions()
		{
			// Only the new string: no DynValue (40 bytes) for each argument, no array and tuple for the results of byte.
			AssertLuaBudget("upper", "local upper = string.upper\nreturn function(n) for i = 1, n do local s = upper('hello') end return n end", 32);
			AssertLuaBudget("lower", "local lower = string.lower\nreturn function(n) for i = 1, n do local s = lower('HELLO') end return n end", 32);
			AssertLuaBudget("bytes", "local byte = string.byte\nreturn function(n) local s = 0 for i = 1, n do local a, b, c = byte('hello', 1, 3) s = s + c end return s end", 32);
		}

		[Test]
		public void AllocationBudget_VarArgs()
		{
			// '...' stays where the caller put it: returned (an array, a tuple and a DynValue for each number before) and
			// read by select, whose results are a part of it.
			AssertLuaBudget("varargs_returned", "local function f(...) return ... end\nreturn function(n) local s = 0 for i = 1, n do local a, b = f(i + 0.5, 2.5) s = s + a + b end return s end", NoAllocation);
			AssertLuaBudget("varargs_select_loop", "local function f(...) local s = 0 for i = 1, select('#', ...) do s = s + (select(i, ...)) end return s end\nreturn function(n) local s = 0 for i = 1, n do s = s + f(i, 1.5, 2.5) end return s end", NoAllocation);
		}

		[Test]
		public void AllocationBudget_ProtectedCall()
		{
			// pcall of a Lua function gets its frame from the VM: no tail call request with its data and
			// argument array, no callbacks and handlers made per call, and no context, argument list and
			// status value for the continuation (768 bytes before). The (true, result) tuple, its array and
			// the result's DynValue (120 bytes) are gone too: the results go to the two locals.
			AssertLuaBudget("pcall", "local function f(x) return x end\nreturn function(n) local s = 0 for i = 1, n do local ok, v = pcall(f, i + 5000) s = s + v end return s end", NoAllocation);

			// A C# function runs in the frame of pcall, and its results go to the locals (688 bytes before: a context, two
			// arrays, a tuple and a DynValue for each value).
			AssertLuaBudget("pcall_find", "local pcall, find = pcall, string.find\nreturn function(n) local s = 0 for i = 1, n do local ok, a, b = pcall(find, 'key=value', '=', 1, true) s = s + b end return s end", NoAllocation);
		}

		[Test]
		public void AllocationBudget_ProtectedCallNoResult()
		{
			// A protected function that returns nothing gives true alone, which is no tuple (680 bytes before).
			AssertLuaBudget("pcall_no_result", "local t = { v = 0 }\nlocal function f(x) t.v = x end\nreturn function(n) for i = 1, n do pcall(f, i + 5000) end return t.v end", NoAllocation);
		}

		[Test]
		public void AllocationBudget_ProtectedCallWithMessageHandler()
		{
			// xpcall of a Lua function with a function as message handler gets its frame from the VM, as
			// pcall does. The frame's handlers carry the message handler, so the VM keeps the ones it made
			// for the handler of the last xpcall: a loop that passes the same handler allocates nothing
			// (968 bytes before).
			AssertLuaBudget("xpcall", "local function f(x) return x end\nlocal function h(m) return m end\nreturn function(n) local s = 0 for i = 1, n do local ok, v = xpcall(f, h, i + 5000) s = s + v end return s end", NoAllocation);
		}

		[Test]
		public void AllocationBudget_ProtectedCallWithMessageHandlerNoResult()
		{
			// No result gives true alone (920 bytes before); tostring as the handler, a C# function.
			AssertLuaBudget("xpcall_no_result", "local t = { v = 0 }\nlocal function f(x) t.v = x end\nlocal h = tostring\nreturn function(n) for i = 1, n do xpcall(f, h, i + 5000) end return t.v end", NoAllocation);
		}

		[Test]
		public void AllocationBudget_ProtectedCallWithNewMessageHandler()
		{
			// A handler made per call: its closure, new handlers for the frame and the handler's DynValue
			// (960 bytes before).
			AssertLuaBudget("xpcall_new_handler", "local t = { v = 0 }\nlocal function f(x) t.v = x end\nreturn function(n) for i = 1, n do xpcall(f, function(m) return m end, i + 5000) end return t.v end", 176); // 168 before Closure.Register
		}

		// Nobody sees the exception of an error that pcall catches: it gets no list of the calls, which grew with the depth of the
		// stack and gave each function without a name its text. The rest is the exception, the message and the results.
		[Test]
		public void AllocationBudget_ACaughtErrorListsNoCalls()
		{
			const string loop = "\nreturn function(n) local s = 0 for i = 1, n do local ok, m = pcall(f) s = s + #m end return s end";
			AssertLuaBudget("pcall_error", "local pcall, error = pcall, error\nreturn function(n) local s = 0 for i = 1, n do local ok, m = pcall(error, 'x') s = s + #m end return s end", 400); // 984 before
			AssertLuaBudget("pcall_function_error", "local function f() error('x') end" + loop, 850); // 2,528 before
			AssertLuaBudget("pcall_deep_error", "local function g(k) if k == 0 then error('x') end g(k - 1) return 1 end local function f() g(50) end" + loop, 850); // 12,624 before
			AssertLuaBudget("pcall_nil_index", "local t = {} local function f() return t.x.y end" + loop, 1050); // 1,712 before
		}

		[Test]
		public void AllocationBudget_CoroutineSwitch()
		{
			// Each coroutine reuses its yield request, a resume with no values pushes nil without a DynValue,
			// and an empty argument list is a shared array (400 bytes before). The two calls' contexts and
			// argument views are reused (248 bytes before), the yielded values wait in a buffer the coroutine
			// keeps, and coroutine.wrap hands one value to its caller through its context (72 bytes before).
			AssertLuaBudget("coroutine_switch", "return function(n) local co = coroutine.wrap(function() local i = 0 while true do i = i + 1 coroutine.yield(i) end end)\nlocal s = 0 for i = 1, n do s = s + co() end return s end", NoAllocation);
		}

		[Test]
		public void AllocationBudget_StringFormat()
		{
			// The library reads its arguments in place: no argument array and no DynValue per string or
			// number argument (368 bytes before), through a context and an argument view the processor
			// reuses, and the table stores the string itself since it keeps VM values (216 bytes before,
			// 176 with either change alone), and the result goes onto the value stack without a DynValue (80
			// before). What is left: the result string.
			AssertLuaBudget("string_format", "local format = string.format\nreturn function(n) local buf, j = {}, 1 for i = 1, n do buf[j] = format('%d:%s', i, 'x') j = j + 1 if j > 64 then j = 1 end end return buf[64] end", 40);
		}

		[Test]
		public void AllocationBudget_StringPattern()
		{
			// The string_pattern workload: find with two captures, gsub of one character, match at the end.
			// 48,840 bytes with the KopiLua matcher, 968 with the calls' own contexts and argument views; what
			// is left is the captures, results and their DynValues, and gsub's result string (680 before match returned its
			// capture without a DynValue).
			AssertLuaBudget("string_pattern", "local s = 'the quick brown fox 123 jumps over the lazy dog 4567'\nreturn function(n) local c = 0 for i = 1, n do local a, b = s:find('(%a+) (%d+)') local r, k = s:gsub('o', '0') c = c + a + k + #s:match('%d+$') end return c end", 640);
		}

		[Test]
		public void AllocationBudget_GsubCapture()
		{
			// Lua-CSharp's "patterns" case: gsub with a capture and a %1 replacement. 7,528 bytes with the
			// KopiLua matcher, 328 before the call's context and argument view were reused.
			AssertLuaBudget("gsub_capture", "local gsub = string.gsub\nreturn function(n) local c = 0 for i = 1, n do c = c + #gsub('hello 123 world 456', '(%a+)', '[%1]') end return c end", 232);
		}

		[Test]
		public void AllocationBudget_BuiltinCalls()
		{
			// Fast-called library functions run on the value stack: no frame, context or argument list.
			AssertLuaBudget("builtin_calls", "local floor, len, byte, max = math.floor, string.len, string.byte, math.max\nreturn function(n) local s = 0 for i = 1, n do s = s + floor(i / 3) + len('abc') + byte('xyz', 2) + max(i, 5) + select('#', i, i) + (type(s) == 'number' and 1 or 0) end return s end", NoAllocation);
		}

		[Test]
		public void AllocationBudget_LuaToCsCall1()
		{
			// What a host callback may keep: its own context (48 bytes; a context reused per call depth showed a
			// kept context the values of later calls, so only MoonSharp's own functions share one) and its own
			// argument list (an array and its CallbackArguments). Left besides: the DynValue of i and the
			// result's DynValue. 144 bytes while host callbacks shared contexts, 216 with the 72-byte context
			// that kept Return's result itself.
			SkipUnlessMeasurable();
			Script script = new Script();
			script.Globals["f"] = DynValue.NewCallback((ctx, args) => DynValue.NewNumber(args[0].Number + 1));
			AssertBudget("lua_to_cs_call1", LuaLoop(script, "local f = f\nreturn function(n) local s = 0 for i = 1, n do s = s + f(i) end return s end"), N, 192);
		}

		[Test]
		public void AllocationBudget_LuaToCsCall1InPlace()
		{
			// A host callback that uses its arguments only during the call reads them in place through a
			// reused view, but still gets a context of its own (48 bytes), which it may keep: the flag is about
			// arguments only. Left besides: the DynValue args[0] creates for i and the result's DynValue (80
			// while host callbacks shared contexts).
			SkipUnlessMeasurable();
			Script script = new Script();
			script.Globals["f"] = new CallbackFunction((ctx, args) => DynValue.NewNumber(args[0].Number + 1)) { UsesArgumentsOnlyDuringCall = true };
			AssertBudget("lua_to_cs_call1_in_place", LuaLoop(script, "local f = f\nreturn function(n) local s = 0 for i = 1, n do s = s + f(i) end return s end"), N, 128);
		}

		[Test]
		public void AllocationBudget_HostCallsWithoutDynValues()
		{
			// Lua-CSharp's host-calls case written against the DynValue-free API: arguments read in place with
			// NumberAt and the result returned with ScriptExecutionContext.Return (240 bytes with
			// DynValue.NewCallback, args[i].Number and DynValue.NewNumber). Left: the callback's own context,
			// which a host callback may keep (0 while host callbacks shared the context reused per depth; 72
			// while the context kept Return's result itself).
			SkipUnlessMeasurable();
			Script script = new Script();
			script.Globals["add"] = new CallbackFunction((ctx, args) => ctx.Return(args.NumberAt(0) + args.NumberAt(1))) { UsesArgumentsOnlyDuringCall = true };
			AssertBudget("host_calls_no_dynvalues", LuaLoop(script, "local add = add\nreturn function(n) local s = 0 for i = 1, n do s = add(s, i) end return s end"), N, 48);
		}

		[Test]
		public void AllocationBudget_CsToLuaCall3()
		{
			// Left: the host's params array, the host's DynValue for i and the result's DynValue. The call's
			// calling location is shared and the arguments are pushed without an adjusted copy (224 before).
			SkipUnlessMeasurable();
			Script script = new Script();
			DynValue fn = script.DoString("return function(a, b, c) return a * b + c end");
			DynValue two = DynValue.NewNumber(2), three = DynValue.NewNumber(3);

			AssertBudget("cs_to_lua_call3", n =>
			{
				for (long i = 0; i < n; i++)
					script.Call(fn, DynValue.NewNumber(i), two, three);
			}, N, 128);
		}

		[Test]
		public void AllocationBudget_CsToLuaCall0()
		{
			// Script.Call(fn) and Closure.Call() with no arguments share one empty argument array (24 bytes per
			// call before); the result 1 is a shared DynValue.
			SkipUnlessMeasurable();
			Script script = new Script();
			DynValue fn = script.DoString("return function() return 1 end");

			AssertBudget("cs_to_lua_call0", n =>
			{
				for (long i = 0; i < n; i++)
					script.Call(fn);
			}, N, NoAllocation);
		}

		[Test]
		public void AllocationBudget_CsToLuaCall3Typed()
		{
			// The typed call pushes its arguments and reads the result as VM values: no boxes, no argument
			// array, no DynValue per argument or for the result.
			SkipUnlessMeasurable();
			Script script = new Script();
			Closure fn = script.DoString("return function(a, b, c) return a * b + c end").Function;

			AssertBudget("cs_to_lua_call3_typed", n =>
			{
				for (long i = 0; i < n; i++)
					fn.Call<double, double, double, double>(i, 2, 3);
			}, N, NoAllocation);
		}

		// The C# -> Lua cases of the xLua-NG comparison (docs/comparison-xlua-ng.md): a Lua function
		// `function(a, b, c) return a end` called with three class instances or three Vector3-like structs,
		// the shape of a host handing objects to a script from a Unity Update loop on every frame. The harness
		// calls it through a delegate from Closure.ToDelegate, which runs the typed calls.
		public delegate CsToLuaUserDataArgsTests.Payload RetClass3(CsToLuaUserDataArgsTests.Payload a, CsToLuaUserDataArgsTests.Payload b, CsToLuaUserDataArgsTests.Payload c);
		public delegate CsToLuaUserDataArgsTests.Vec3 RetVec3(CsToLuaUserDataArgsTests.Vec3 a, CsToLuaUserDataArgsTests.Vec3 b, CsToLuaUserDataArgsTests.Vec3 c);

		static void AssertUserDataArgsBudget(string workload, Func<Script, Closure, Action<long>> loop, double budget)
		{
			SkipUnlessMeasurable();

			using (new RegistrySnapshot(typeof(CsToLuaUserDataArgsTests.Payload), typeof(CsToLuaUserDataArgsTests.Vec3)))
			{
				UserData.RegisterType<CsToLuaUserDataArgsTests.Payload>();
				UserData.RegisterType<CsToLuaUserDataArgsTests.Vec3>();
				Script script = new Script();
				Closure fn = script.DoString("return function(a, b, c) return a end").Function;
				AssertBudget(workload, loop(script, fn), N, budget);
			}
		}

		[Test]
		public void AllocationBudget_CsToLuaClassArgs3Delegate()
		{
			// Left: a UserData per argument (56 bytes). Each went into a DynValue the call threw away, and the
			// result came back through a DynValue (328 bytes before; 341 on IL2CPP in the comparison).
			var obj = new CsToLuaUserDataArgsTests.Payload();
			AssertUserDataArgsBudget("cs_to_lua_class_args3_delegate", (script, fn) =>
			{
				RetClass3 f = fn.ToDelegate<RetClass3>();
				return n => { for (long i = 0; i < n; i++) f(obj, obj, obj); };
			}, 168);
		}

		public class OfType<T> { }

		[Test]
		public void AllocationBudget_CsToLuaObjectsOfManyTypes()
		{
			// The registry remembers the last eight types of objects outside its lock. An object of a ninth type
			// must not cost an entry of its own at every call. Left: the UserData (56 bytes).
			SkipUnlessMeasurable();

			object[] objects =
			{
				new OfType<int>(), new OfType<uint>(), new OfType<long>(), new OfType<ulong>(), new OfType<short>(),
				new OfType<ushort>(), new OfType<byte>(), new OfType<sbyte>(), new OfType<float>(), new OfType<double>(),
			};
			Type[] types = Array.ConvertAll(objects, o => o.GetType());

			using (new RegistrySnapshot(types))
			{
				foreach (Type t in types)
					UserData.RegisterType(t);

				Closure fn = new Script().DoString("return function(o) return 1 end").Function;

				AssertBudget("cs_to_lua_objects_of_many_types", n =>
				{
					for (long i = 0; i < n; i++)
						fn.Call<object, int>(objects[i % objects.Length]);
				}, N, 56);
			}
		}

		[Test]
		public void AllocationBudget_CsToLuaStructArgs3Delegate()
		{
			// Left: a box (32 bytes) and a UserData (56) per argument (424 bytes before; 433 on IL2CPP).
			var v = new CsToLuaUserDataArgsTests.Vec3(1, 2, 3);
			// The factory the source generator writes. Without one, NativeAOT has no code for a delegate over
			// structs, and ToDelegate says so.
			UserData.RegisterDelegateType<RetVec3>(f => new RetVec3(f.Call<CsToLuaUserDataArgsTests.Vec3, CsToLuaUserDataArgsTests.Vec3, CsToLuaUserDataArgsTests.Vec3, CsToLuaUserDataArgsTests.Vec3>));
			AssertUserDataArgsBudget("cs_to_lua_struct_args3_delegate", (script, fn) =>
			{
				RetVec3 f = fn.ToDelegate<RetVec3>();
				return n => { for (long i = 0; i < n; i++) f(v, v, v); };
			}, 264);
		}

		[Test]
		public void AllocationBudget_CsToLuaClassArgs3ScriptCall()
		{
			// Script.Call(fn, object[]) with up to four arguments pushes them without a DynValue array and a
			// DynValue each (424 bytes before). Left: the caller's params array (48), a UserData per argument
			// (56) and the result's DynValue (40).
			var obj = new CsToLuaUserDataArgsTests.Payload();
			AssertUserDataArgsBudget("cs_to_lua_class_args3_script_call", (script, fn) =>
			{
				DynValue f = DynValue.NewClosure(fn);
				return n => { for (long i = 0; i < n; i++) script.Call(f, obj, obj, obj); };
			}, 256);
		}

		[Test]
		public void AllocationBudget_CsToLuaStructArgs3ScriptCall()
		{
			// As above, plus the box of each struct the caller's params array holds (520 bytes before).
			var v = new CsToLuaUserDataArgsTests.Vec3(1, 2, 3);
			AssertUserDataArgsBudget("cs_to_lua_struct_args3_script_call", (script, fn) =>
			{
				DynValue f = DynValue.NewClosure(fn);
				return n => { for (long i = 0; i < n; i++) script.Call(f, v, v, v); };
			}, 352);
		}

		[Test]
		public void AllocationBudget_ClrInteropGenerated()
		{
			// The source generator's descriptors (the IL2CPP path) read their arguments in place
			// (CallbackArguments.TypeAt, NumberAt) and give a number or string result through
			// ScriptExecutionContext.Return: no allocation for a method call (248 bytes per call before this
			// branch, docs/source-generator.md).
			SkipUnlessMeasurable();

			using (new RegistrySnapshot(typeof(InteropParityTests.ParityClass)))
			{
				UserData.RegisterType(MoonSharp.Generated.GeneratedUserData.CreateDescriptor(typeof(InteropParityTests.ParityClass)));
				Script script = new Script();
				script.Globals["obj"] = new InteropParityTests.ParityClass();
				AssertBudget("clr_interop_generated", LuaLoop(script, "return function(n) local s = 0 for i = 1, n do s = s + obj:Add(i, 2) + obj:Add(i, i) end return s end"), N, NoAllocation);
			}
		}

		public class Results
		{
			CsToLuaUserDataArgsTests.Payload m_Payload = new CsToLuaUserDataArgsTests.Payload();
			public int RetInt3(int a, int b, int c) { return a; }
			public string RetString3(string a, string b, string c) { return a; }
			public CsToLuaUserDataArgsTests.Payload RetClass3(CsToLuaUserDataArgsTests.Payload a, CsToLuaUserDataArgsTests.Payload b, CsToLuaUserDataArgsTests.Payload c) { return a; }
			public CsToLuaUserDataArgsTests.Payload RetClass0() { return m_Payload; }
			public CsToLuaUserDataArgsTests.Vec3 RetStruct0() { return new CsToLuaUserDataArgsTests.Vec3(1, 2, 3); }
		}

		// A reflected method (the path without the source generator, also on IL2CPP) gives its result to
		// the VM without a DynValue: 40 bytes less per call than before. Left: a box per number argument
		// (24); reflection's object[] (24 plus 8 per parameter) serves every call after the first.
		static void AssertMethodResultBudget(string workload, string call, double budget)
		{
			SkipUnlessMeasurable();

			using (new RegistrySnapshot(typeof(Results), typeof(CsToLuaUserDataArgsTests.Payload), typeof(CsToLuaUserDataArgsTests.Vec3)))
			{
				UserData.RegisterType<Results>(InteropAccessMode.Reflection);
				UserData.RegisterType<CsToLuaUserDataArgsTests.Payload>(InteropAccessMode.Reflection);
				UserData.RegisterType<CsToLuaUserDataArgsTests.Vec3>(InteropAccessMode.Reflection);
				Script script = new Script();
				script.Globals["o"] = new Results();
				script.Globals["c"] = new CsToLuaUserDataArgsTests.Payload();
				AssertBudget(workload, LuaLoop(script, "local o, c = o, c\nreturn function(n) local x for i = 1, n do x = " + call + " end return x end"), N, budget);
			}
		}

		[Test]
		public void AllocationBudget_LuaToCsMethodRetInt3()
		{
			// Three boxed arguments (72) and the box of the result (24); 184 before.
			AssertMethodResultBudget("lua_to_cs_method_ret_int3", "o:RetInt3(1, 2, 3)", 96);
		}

		[Test]
		public void AllocationBudget_LuaToCsMethodRetString3()
		{
			// A string that goes to a string parameter needs no DynValue (208 before).
			AssertMethodResultBudget("lua_to_cs_method_ret_string3", "o:RetString3('a', 'b', 'c')", NoAllocation);
		}

		[Test]
		public void AllocationBudget_LuaToCsMethodRetClass3()
		{
			// As the strings, plus the UserData of the result (56); 264 before.
			AssertMethodResultBudget("lua_to_cs_method_ret_class3", "o:RetClass3(c, c, c)", 56);
		}

		[Test]
		public void AllocationBudget_LuaToCsMethodRetClass0()
		{
			// The UserData of the result (56); 120 before.
			AssertMethodResultBudget("lua_to_cs_method_ret_class0", "o:RetClass0()", 56);
		}

		[Test]
		public void AllocationBudget_LuaToCsMethodRetStruct0()
		{
			// As the class, plus the box of the struct (32); 152 before.
			AssertMethodResultBudget("lua_to_cs_method_ret_struct0", "o:RetStruct0()", 88);
		}

		[Test]
		public void AllocationBudget_ClrInteropReflection()
		{
			SkipUnlessMeasurable();
			UserData.UnregisterType<Calc>();
			UserData.RegisterType<Calc>(InteropAccessMode.Reflection);

			try
			{
				Script script = new Script();
				script.Globals["obj"] = new Calc();
				// Userdata methods read their arguments in place through a reused context and view (424 bytes
				// before): no argument array, argument object or DynValue for obj. Left: reflection's boxes.
				// Neither the method's result nor i nor the property read needs a DynValue (256 before).
				AssertBudget("clr_interop_reflection", LuaLoop(script, "return function(n) local s = 0 for i = 1, n do s = s + obj:Add(i, 2) + obj.Value end return s end"), N, 96);
			}
			finally
			{
				UserData.UnregisterType<Calc>();
			}
		}

		// ---------------------------------------------------------------------------------------------
		// Loading: bytes per line of source. A load is every player's first seconds.

		// Loads a source of n lines; the sources are made in the warm-up.
		static Action<long> LoadOf(string line)
		{
			var sources = new System.Collections.Generic.Dictionary<long, string>();

			return n =>
			{
				string source;

				if (!sources.TryGetValue(n, out source))
					sources[n] = source = new System.Text.StringBuilder().Insert(0, line, (int)n).ToString();

				Script s = new Script(CoreModules.None);
				s.Options.RegisterVm = false;
				s.LoadString(source);
			};
		}

		[Test]
		public void AllocationBudget_LoadSkipsACommentWithoutItsText()
		{
			SkipUnlessMeasurable();
			// 576 bytes per line before: a StringBuilder and a string per comment, and a string per line of the source.
			// The script holds a text of ASCII as bytes: one for each character, and nothing else.
			foreach (string comment in new[] { "-- a comment of some words that nobody reads\n", "--[[ a comment\nof two lines ]]\n" })
				AssertBudget("load_comment_lines", LoadOf(comment), N, comment.Length + NoAllocation);
		}

		[Test]
		public void AllocationBudget_LoadMakesNoObjectPerToken()
		{
			SkipUnlessMeasurable();
			// 4,071 bytes before: an object of 56 bytes for each of the ten tokens, a string for each name and
			// operator, and a StringBuilder for the numeral and for the string. 2,816 with an object per instruction,
			// 2,778 with a code array that grew from one element. What is left is the tree and the code; whoever
			// makes those smaller lowers this. The arrays of a chunk get their exact length at its end, a copy. Every chunk
			// starts with the return addresses of register code, and the nodes have the address of their code.
			// 2,939 when the JIT of .NET 10 puts one object of 24 bytes on the stack, which it decides anew in each run.
			AssertBudget("load_statement", LoadOf("v = f.g(v, 12, 'text')\n"), N, 2964);
		}

		// A script that loads short texts one after the other: the arrays that a load fills are those of the one before it.
		// 596,720 bytes without that.
		[Test]
		public void AllocationBudget_ALoadUsesTheArraysOfTheLastOne()
		{
			SkipUnlessMeasurable();
			Script s = new Script(CoreModules.None);
			s.Options.RegisterVm = false;
			string source = new System.Text.StringBuilder().Insert(0, "v = f.g(v, 12, 'text')\n", 200).ToString();
			AssertBudget("load_again", n => { for (long i = 0; i < n; i++) s.LoadString(source); }, 100, 505000);
		}
	}
}
