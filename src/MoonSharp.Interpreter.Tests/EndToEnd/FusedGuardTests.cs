using System.Collections.Generic;
using MoonSharp.Interpreter.Debugging;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Read-only tables and the memory limit in code whose instructions the VM fuses. With a debugger attached it
	/// runs the instructions one by one, so each script runs both ways and must give the same errors, at the same
	/// places, and leave the same tables.
	/// </summary>
	[TestFixture]
	public class FusedGuardTests
	{
		sealed class IdleDebugger : IDebugger
		{
			public DebuggerCaps GetDebuggerCaps() { return DebuggerCaps.CanDebugSourceCode; }
			public void SetDebugService(DebugService debugService) { }
			public void SetSourceCode(SourceCode sourceCode) { }
			public void SetByteCode(string[] byteCode) { }
			public bool IsPauseRequested() { return false; }
			public bool SignalRuntimeException(ScriptRuntimeException ex) { return false; }
			public void SignalExecutionEnded() { }
			public void Update(WatchType watchType, IEnumerable<WatchItem> items, int stackFrameIndex) { }
			public List<DynamicExpression> GetWatchItems() { return new List<DynamicExpression>(); }
			public void RefreshBreakpoints(IEnumerable<SourceRef> refs) { }
			public DebuggerAction GetAction(int ip, SourceRef sourceref) { return new DebuggerAction() { Action = DebuggerAction.ActionType.Run }; }
		}

		[Test]
		public void FusedGuard_TheClosingValueOfACallableTable()
		{
			// Without a debugger, the results are such a list when the iterator is called through __call. The loop then
			// closed the first local variable of the outermost function.
			Assert.AreEqual("body 1, loop closed, done, outer closed", new Script(CoreModules.Preset_Complete, LuaVersion.Lua55).DoString(@"
				local out = {}
				local function closes(text) return setmetatable({}, { __close = function() out[#out + 1] = text end }) end
				local function outer()
					local first <close> = closes('outer closed')
					local function inner()
						local once = setmetatable({}, { __call = function(self, s, c) if not c then return 1 end end })
						for i in (function() return once, nil, nil, closes('loop closed') end)() do out[#out + 1] = 'body ' .. i end
						out[#out + 1] = 'done'
					end
					inner()
				end
				outer()
				return table.concat(out, ', ')").String);
		}

		[Test]
		public void FusedGuard_TheClosingValueOfPairsUnderADebugger()
		{
			// pairs has four results in Lua 5.5. With a debugger they are a list, not values on the stack of the VM, where
			// the loop then found something else as its closing value.
			foreach (bool registers in new[] { false, true })
			{
				Script s = new Script(CoreModules.Preset_Complete, LuaVersion.Lua55);
				s.Options.RegisterVm = registers;
				s.AttachDebugger(new IdleDebugger());
				Assert.AreEqual("1 7 closed 2", s.DoString(@"
					local a, b, c, d, e = 1, 'x', 3, 4, 5
					local out, t = {}, { 7 }
					for k, v in pairs(t) do out[#out + 1] = k .. ' ' .. v end
					local function mine() return next, t, nil, setmetatable({}, { __close = function() out[#out + 1] = 'closed' end }) end
					for k in mine() do end
					out[#out + 1] = select('#', pairs(t)) - 2
					return table.concat(out, ' ')").String);
			}
		}

		static Script NewScript(bool fused, long memoryLimit)
		{
			Script s = new Script(CoreModules.Preset_Complete);
			s.Options.RegisterVm = false; // about the stack code
			s.MemoryLimit = memoryLimit;

			if (!fused)
				s.AttachDebugger(new IdleDebugger());

			return s;
		}

		// Each statement writes to t, once with the caches cold and once after writes to tables that can be written.
		// 'refused' counts those that failed on a table without __newindex, which must be all of them.
		const string Writes = @"
			local freeze = ...
			local statements = {}
			local values = { 'nil', '5', '""s""', 'true', 'v', 'n', 'v + 1', '{}', 'f()', '(f())', 'none()', 'function() end', '#t', 't.x', '...' }
			local targets = { 't.x', 't.y', 't[1]', 't[2]', 't[9]', 't[k]', 't[j]', 't[s]', 't[h]', 't[#t + 1]', 't[f()]', 't[true]', 't.sub.x, t.x', 't.x, t.y', 'local_, t.x', 't.x, local_', 't[1], t[k]' }
			for _, target in ipairs(targets) do for _, value in ipairs(values) do statements[#statements + 1] = target .. ' = ' .. value end end
			for _, more in ipairs({ 'function t.x() end', 'function t.y() end', 'function t:x() end', 'function t:y() end', 'local _ENV = t x = v_', 'local _ENV = t y = 1', 'local _ENV = t function y() end',
				'rawset(t, ""x"", v)', 'rawset(t, ""y"", v)', 'table.insert(t, v)', 'table.insert(t, 1, v)', 'table.remove(t)', 'table.remove(t, 1)', 'table.sort(t)', 'setmetatable(t, {})', 'setmetatable(t, nil)' }) do
				statements[#statements + 1] = more
			end

			local log
			local metatables = {
				function() return nil end,
				function() return {} end,
				function() return { __index = { y = 1, [9] = 1 } } end,
				function() return { __newindex = function(t, k, v) log[#log + 1] = 'function ' .. tostring(k) .. ' ' .. type(v) end } end,
				function() return { __newindex = setmetatable({}, { __newindex = function(t, k, v) log[#log + 1] = 'table ' .. tostring(k) .. ' ' .. type(v) end }) } end,
				function() return { __newindex = freeze({ y = 1 }) } end,
			}
			-- the table as a parameter, an upvalue and a global
			local forms = {
				'local v, n, k, j, s, h, f, none = ... return function(t, ...) local local_ @ end',
				'local v, n, k, j, s, h, f, none = ... return function(p, ...) local t, local_ = p local function g(...) @ end g(...) end',
				'local v, n, k, j, s, h, f, none = ... return function(p, ...) local local_ t = p @ end',
			}
			local function new(mt) return setmetatable({ x = 1, [1] = 10, [2] = 20, [3] = 30, [1.5] = 1, sub = {} }, mt) end
			local function dump(t)
				local r = {}
				for k, v in next, t do r[#r + 1] = tostring(k) .. '=' .. (type(v) == 'number' and v or type(v)) end
				return table.concat(r, ' ')
			end
			local out, refused, expected = {}, 0, 0
			for _, form in ipairs(forms) do for _, statement in ipairs(statements) do for m, metatable in ipairs(metatables) do for warm = 0, 1 do
				local code = form:gsub('@', function() return statement end)
				local write = assert(load(code, 'c'))(7, nil, 3, 9, 'x', 1.5, function() return 1, 2 end, function() end)
				log = {}
				if warm == 1 then for i = 1, 3 do pcall(write, new(metatable()), 4) end pcall(write, new(), 4) log = {} end
				local mt = metatable()
				local t = freeze(new(mt))
				local before = dump(t)
				local ok, message = pcall(write, t, 4)
				if dump(t) ~= before or getmetatable(t) ~= mt then out[#out + 1] = 'WRITTEN' end
				if m <= 3 then
					expected = expected + 1
					if not ok and message:find('attempt to modify a read-only table', 1, true) then refused = refused + 1 else out[#out + 1] = 'NOT REFUSED' end
				end
				out[#out + 1] = m .. ' ' .. code .. ': ' .. tostring(ok) .. ' ' .. tostring(message) .. ' ' .. table.concat(log, ',')
			end end end end
			return table.concat(out, '\n'), refused, expected";

		static DynValue RunWrites(bool fused)
		{
			Script s = NewScript(fused, 0);
			DynValue freeze = DynValue.NewCallback((ctx, args) => { args[0].Table.ReadOnly = true; return args[0]; });
			return s.Call(s.LoadString(Writes), freeze);
		}

		[EveryLuaVersion]
		[Test]
		public void ReadOnly_FusedWritesAreRefusedAsUnfusedOnes()
		{
			DynValue fused = RunWrites(true);
			StringAssert.DoesNotContain("WRITTEN", fused.Tuple[0].String);
			StringAssert.DoesNotContain("NOT REFUSED", fused.Tuple[0].String);
			Assert.Greater(fused.Tuple[1].Number, 3000);
			Assert.AreEqual(fused.Tuple[2].Number, fused.Tuple[1].Number);
			Assert.AreEqual(RunWrites(false).Tuple[0].String, fused.Tuple[0].String);
		}

		static string Repeat(string text, int count)
		{
			return new System.Text.StringBuilder().Insert(0, text, count).ToString();
		}

		// Loops that hold one kind of thing. A constructor sizes its table for what it lists up to the last value, so one of nils
		// with a value behind them is large; the VM starts a function and takes its results in one step.
		static readonly string[] Allocations =
		{
			"held[i] = { " + Repeat("nil, ", 4000) + "i }",
			"held[i] = { " + Repeat("a = nil, ", 4000) + "}",
			"held[i] = { a = nil, " + Repeat("nil, ", 4000) + "i }",
			"held[i] = { " + Repeat("nil, ", 9000) + "i }",
			"held[i] = {}",
			"held[i] = { i }",
			"held[i] = { i, x = i, y = {} }",
			"held[i] = ${}",
			"held[i] = { nothing(4000) }",
			"held[i] = { several() }",
			"held[i] = { select(2, nothing(4000)) }",
			"held[i] = (function(...) return { ... } end)(nothing(4000))",
			"held[i] = { pcall(several) }",
			"held['k' .. i] = i",
			"held[i + 0.5] = i",
			"local t = held t[i] = i",
			"local t = {} held[i] = t t.a = i t.b = i t.c = i t.d = i t.e = i",
			"held[i] = i .. text",
			"held[i] = text .. text .. i",
			"held[i] = text:sub(1, 900)",
			"held[i] = text:upper()",
			"held[i] = function() return i end",
			"local function f() return i end held[i] = f",
			"held[i] = coroutine.create(several)",
			"local c = coroutine.wrap(function() local s = text .. i coroutine.yield() return s end) c() held[i] = c",
			"local function f(a) local b, c, d = a, a, a return 1 + f(a) end f(1)",
			"local function f(...) local a, b = ... return 1 + f(...) end f(1, 2)",
			"local o = {} function o:f(a) return 1 + self:f(a) end o:f(1)",
			"held[i] = load('local a = ' .. i .. ' return a')",
		};

		static string RunAllocations(string statement, bool fused)
		{
			const long Limit = 4 * 1024 * 1024;
			Script s = NewScript(fused, 0);

			// The \u00e9: a text of ASCII is held as bytes, but as a string with a debugger, which 'unfused' has.
			// Without the limit: compiling the longest constructor takes more than it allows.
			DynValue chunk = s.LoadString(@"
				held = {}
				local n
				local text = ('x'):rep(1000)
				local function several() return 1, 2, 3 end
				local function nothing(n) return table.unpack({ [n] = 1 }, 1, n) end
				local ok, message = pcall(function() for i = 1, 1e6 do n = i " + statement + @" end end)
				return ok, message, n -- " + "\u00e9", null, "c");
			s.MemoryLimit = Limit;
			DynValue r = s.Call(chunk);

			Assert.IsFalse(r.Tuple[0].Boolean, statement);
			Assert.Less(s.MeasureMemory(), Limit + Limit / 4, statement); // with what 'held' still holds
			return r.Tuple[1].CastToString() + " at " + r.Tuple[2].Number;
		}

		[Test]
		public void MemoryLimit_FusedCodeIsStoppedAsUnfusedCode()
		{
			foreach (string statement in Allocations)
			{
				string start = statement.Substring(0, System.Math.Min(60, statement.Length));
				string fused = RunAllocations(statement, true);

				StringAssert.Contains("not enough memory", fused, start);
				Assert.AreEqual(RunAllocations(statement, false), fused, start);
			}
		}
	}
}
