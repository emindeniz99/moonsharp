using System;
using System.Collections.Generic;
using System.IO;
using MoonSharp.Interpreter.Debugging;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// The compiler emits fused instructions (a numeric for's step-test-jump in one instruction). These
	/// tests pin the Lua 5.2 behaviour the fused forms must keep, and the instruction counts that show
	/// the fusion happened.
	/// </summary>
	[TestFixture]
	public class CompilerFusionTests
	{
		// Instructions a coroutine runs for fn(n): with AutoYieldCounter = 1 it yields after every one.
		static int InstructionsFor(string chunk, int n)
		{
			Script s = new Script(CoreModules.None);
			DynValue fn = s.DoString(chunk);
			DynValue co = s.CreateCoroutine(fn);
			co.Coroutine.AutoYieldCounter = 1;

			int count = 0;
			DynValue r = co.Coroutine.Resume(n);

			while (r.Type == DataType.YieldRequest)
			{
				count++;
				r = co.Coroutine.Resume();
			}

			return count;
		}

		static int InstructionsPerIteration(string chunk)
		{
			return (InstructionsFor(chunk, 200) - InstructionsFor(chunk, 100)) / 100;
		}

		[Test]
		public void ForLoop_EmptyIterationIsOneInstruction()
		{
			// Before the ForLoop opcode: JFor, StoreLcl, Clean, Incr, Jump.
			Assert.AreEqual(1, InstructionsPerIteration("return function(n) for i = 1, n do end end"));
		}

		[Test]
		public void ForLoop_ClosuresCaptureEachIterationsVariable()
		{
			DynValue r = new Script().DoString(@"
				local fs = {}
				for i = 1, 3 do
					local j = i * 10
					fs[i] = function() i = i + 100 return i + j end
				end
				return fs[1](), fs[2](), fs[3](), fs[1]()");

			Assert.AreEqual("111\t122\t133\t211", r.ToPrintString());
		}

		[Test]
		public void ForLoop_AssigningTheVariableDoesNotChangeTheCount()
		{
			DynValue r = new Script().DoString(@"
				local seen = {}
				for i = 1, 3 do
					seen[#seen + 1] = i
					i = i * 100
					seen[#seen + 1] = i
				end
				return table.concat(seen, ',')");

			Assert.AreEqual("1,100,2,200,3,300", r.String);
		}

		// The runners take [Test] methods only, so cases are rows of a table.
		static readonly string[,] ForLoopCases =
		{
			{ "for i = 3, 1, -1 do t[#t + 1] = i end", "3,2,1" },
			{ "for i = 1, 2, 0.5 do t[#t + 1] = i end", "1,1.5,2" },
			{ "for i = 1, 0 do t[#t + 1] = i end", "" },
			{ "for i = 1, 3, 0/0 do t[#t + 1] = i end", "" },
			{ "for i = 1, 0/0 do t[#t + 1] = i end", "" },
			{ "for i = 0/0, 1 do t[#t + 1] = i end", "" },
			{ "for i = 1, math.huge do t[#t + 1] = i if i == 3 then break end end", "1,2,3" },
			{ "for i = '1', '3', '1' do t[#t + 1] = i end", "1,2,3" },
			{ "for i = 1, 3 do if i == 2 then goto continue end t[#t + 1] = i ::continue:: end", "1,3" },
			{ "for i = 1, 3 do for j = 1, 3 do if j > i then goto next end t[#t + 1] = i .. j end ::next:: end", "11,21,22,31,32,33" },
			{ "for i = 0, 1, 0.25 do t[#t + 1] = i end", "0,0.25,0.5,0.75,1" },
		};

		[Test]
		public void ForLoop_FollowsLua52()
		{
			for (int k = 0; k < ForLoopCases.GetLength(0); k++)
			{
				DynValue r = new Script().DoString("local t = {} " + ForLoopCases[k, 0] + " return table.concat(t, ',')");
				Assert.AreEqual(ForLoopCases[k, 1], r.String, ForLoopCases[k, 0]);
			}
		}

		static readonly string[,] ForLoopErrorCases =
		{
			{ "for i = 1, 'x' do end", "'for' limit must be a number" },
			{ "for i = 1, 2, {} do end", "'for' step must be a number" },
			{ "for i = nil, 2 do end", "'for' initial value must be a number" },
		};

		[Test]
		public void ForLoop_NonNumberBoundsKeepTheirMessages()
		{
			for (int k = 0; k < ForLoopErrorCases.GetLength(0); k++)
			{
				string loop = ForLoopErrorCases[k, 0];
				var ex = Assert.Throws<ScriptRuntimeException>(() => new Script().DoString(loop));
				Assert.AreEqual(ForLoopErrorCases[k, 1], ex.Message, loop);
			}
		}

		[Test]
		public void ForLoop_ErrorsInTheBodyReportTheirLine()
		{
			var ex = Assert.Throws<ScriptRuntimeException>(() => new Script().DoString("local x\nfor i = 1, 3 do\n  if i == 2 then\n    x = x + i\n  end\nend", null, "loop.lua"));
			StringAssert.StartsWith("loop.lua:(4,", ex.DecoratedMessage);
		}

		[Test]
		public void ForLoop_CoroutineYieldsInsideTheLoop()
		{
			DynValue r = new Script().DoString(@"
				local co = coroutine.wrap(function(n)
					for i = 1, n do
						local captured = function() return i end
						coroutine.yield(captured)
					end
					return 'done'
				end)
				local fs = { co(3), co(), co() }
				return fs[1]() .. fs[2]() .. fs[3]() .. co()");

			Assert.AreEqual("123done", r.String);
		}

		sealed class StepInDebugger : IDebugger
		{
			public List<int> Lines = new List<int>();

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

			public DebuggerAction GetAction(int ip, SourceRef sourceref)
			{
				if (sourceref != null)
					Lines.Add(sourceref.FromLine);

				return new DebuggerAction() { Action = DebuggerAction.ActionType.StepIn };
			}
		}

		static string StepLines(string code)
		{
			Script s = new Script(CoreModules.None);
			var debugger = new StepInDebugger();
			s.AttachDebugger(debugger);
			s.DoString(code);
			return string.Join(",", debugger.Lines);
		}

		[Test]
		public void ForLoop_StepInStopsAtTheEndOfEveryIteration()
		{
			// The for line is a stop when the loop starts; after that each iteration ends on the end line.
			// Before the ForLoop opcode the for line was a stop in every iteration too: 1,2,3,4,2,3,4,2,4,5.
			Assert.AreEqual("1,2,3,4,3,4,5", StepLines("local x = 0\nfor i = 1, 2 do\n  x = x + i\nend\nreturn x"));
		}

		// Instructions per loop iteration (ForLoop included) for each condition. Before fusion
		// `if i < 0` ran Local, Literal, Less, ToBool, Jf.
		static readonly string[,] ConditionCases =
		{
			{ "if i < 0 then c = 1 end", "2" },
			{ "if i > n then c = 1 end", "2" },
			{ "if i == nil then c = 1 end", "2" },
			{ "if i ~= i then c = 1 end", "2" },
			{ "if 0 >= i then c = 1 end", "2" },
			{ "if (i < 0) then c = 1 end", "2" },
			{ "if not (i == i) then c = 1 end", "2" },
			{ "if -i <= -n then c = 1 end", "6" },
		};

		[Test]
		public void Compare_ConditionIsOneInstruction()
		{
			for (int k = 0; k < ConditionCases.GetLength(0); k++)
			{
				string body = ConditionCases[k, 0];
				Assert.AreEqual(int.Parse(ConditionCases[k, 1]), InstructionsPerIteration("return function(n) local c for i = 1, n do " + body + " end end"), body);
			}
		}

		[Test]
		public void Compare_WhileConditionIsOneInstruction()
		{
			// The condition was Local i, Local n, LessEq, CNot, Jf and the body Local, Literal, Add,
			// StoreLcl, Pop; now each is one instruction, and the body goes on at the condition.
			Assert.AreEqual(1 + 1, (InstructionsFor("return function(n) local i = 0 while i <= n do i = i + 1 end end", 200)
				- InstructionsFor("return function(n) local i = 0 while i <= n do i = i + 1 end end", 100)) / 100);
		}

		// Every comparison operator, on every pair of values, in every operand shape the compiler fuses:
		// the branch an if or a while takes must match the value the same comparison gives when it is
		// not fused (an assignment), errors included.
		const string CompareDifferential = @"
			local MT = {}
			MT.__lt = function(x, y) return x.v < y.v end
			MT.__le = function(x, y) return x.v <= y.v end
			MT.__eq = function(x, y) return x.v == y.v end
			local LT = { __lt = function(x, y) return x.v < y.v end }
			local env = { o1 = setmetatable({ v = 1 }, MT), o2 = setmetatable({ v = 2 }, MT), o1b = setmetatable({ v = 1 }, MT),
				l1 = setmetatable({ v = 1 }, LT), l2 = setmetatable({ v = 2 }, LT), t = {},
				id = function(x) return x end, pcall = pcall, tostring = tostring }

			local literals = { '1', '2', '1.5', '""a""', '""b""', 'nil', 'true', 'false' }
			local values = { '0/0', 't', 'o1', 'o2', 'o1b', 'l1', 'l2' }
			for _, v in ipairs(literals) do values[#values + 1] = v end
			local isLiteral = {}
			for _, v in ipairs(literals) do isLiteral[v] = true end

			local ops = { '<', '<=', '>', '>=', '==', '~=' }

			local function run(src)
				local f = assert(load(src, 'cmp', 't', env))
				local ok, r = pcall(f)
				if ok then return tostring(r) end
				-- The name of a local is the only part of the message that depends on the form.
				local message = tostring(r):match('^.-%d%): (.*)$') or tostring(r)
				return 'error: ' .. message:gsub('on local .- %(a (%a+) value%)', 'on a %1 value')
			end

			local mismatches, checked = {}, 0

			for _, op in ipairs(ops) do
				for _, A in ipairs(values) do
					for _, B in ipairs(values) do
						local shapes = {
							{ 'local a, b = ' .. A .. ', ' .. B, 'a', 'b' },
							{ 'local a, b = ' .. A .. ', ' .. B, 'id(a)', 'id(b)' },
							{ 'local a, b = ' .. A .. ', ' .. B, 'a', 'id(b)' },
						}
						if isLiteral[B] then
							shapes[#shapes + 1] = { 'local a = ' .. A, 'a', B }
							shapes[#shapes + 1] = { 'local a = ' .. A, 'id(a)', B }
						end
						if isLiteral[A] then
							shapes[#shapes + 1] = { 'local b = ' .. B, A, 'b' }
						end

						for _, s in ipairs(shapes) do
							local expr = s[2] .. ' ' .. op .. ' ' .. s[3]
							local plain = run(s[1] .. ' local v = ' .. expr .. ' return v')
							local branch = run(s[1] .. ' if ' .. expr .. ' then return true else return false end')
							local loop = run(s[1] .. ' while ' .. expr .. ' do return true end return false')
							local negated = run(s[1] .. ' if not (' .. expr .. ') then return false else return true end')
							checked = checked + 1
							if branch ~= plain or loop ~= plain or negated ~= plain then
								mismatches[#mismatches + 1] = s[1] .. '; ' .. expr .. ': ' .. plain .. ' / ' .. branch .. ' / ' .. loop .. ' / ' .. negated
							end
						end
					end
				end
			end

			return checked, table.concat(mismatches, '\n')";

		[Test]
		public void Compare_FusedBranchesMatchUnfusedComparisons()
		{
			DynValue r = new Script().DoString(CompareDifferential);
			Assert.Greater(r.Tuple[0].Number, 1000);
			Assert.AreEqual("", r.Tuple[1].String);
		}

		[Test]
		public void Compare_MetamethodsThatYieldInsideAFusedCondition()
		{
			DynValue r = new Script().DoString(@"
				local mt = { __lt = function(a, b) coroutine.yield('lt') return a.v < b.v end,
					__eq = function(a, b) coroutine.yield('eq') return a.v == b.v end }
				local a, b = setmetatable({ v = 1 }, mt), setmetatable({ v = 2 }, mt)
				local co = coroutine.wrap(function()
					local out = {}
					for i = 1, 2 do
						if a < b then out[#out + 1] = 'lt' .. i end
						if a == b then out[#out + 1] = 'eq' .. i end
						if a ~= b then out[#out + 1] = 'ne' .. i end
					end
					return table.concat(out, ',')
				end)
				local steps = {}
				local v = co()
				while v == 'lt' or v == 'eq' do steps[#steps + 1] = v v = co() end
				return table.concat(steps, ',') .. '|' .. v");

			Assert.AreEqual("lt,eq,eq,lt,eq,eq|lt1,ne1,lt2,ne2", r.String);
		}

		[Test]
		public void Compare_ClrMetamethodsInAFusedCondition()
		{
			Script s = new Script();
			s.Globals["lt"] = DynValue.NewCallback((ctx, args) => DynValue.NewBoolean(args[0].Table.Get("v").Number < args[1].Table.Get("v").Number));

			DynValue r = s.DoString(@"
				local mt = { __lt = lt }
				local a, b = setmetatable({ v = 1 }, mt), setmetatable({ v = 2 }, mt)
				local out = {}
				if a < b then out[#out + 1] = 'a<b' end
				if b < a then out[#out + 1] = 'b<a' end
				if b > a then out[#out + 1] = 'b>a' end
				if a <= b then out[#out + 1] = 'a<=b' end
				return table.concat(out, ',')");

			Assert.AreEqual("a<b,b>a,a<=b", r.String);
		}

		[Test]
		public void Compare_JumpsIntoTheMiddleOfAFusedSequence()
		{
			// `and`/`or` jump to instructions inside the fused sequences; those still run unfused.
			DynValue r = new Script().DoString(@"
				local function f(x, a, b, c)
					local out = ''
					if x and a < b then out = out .. 'A' end
					if a < (x and b or c) then out = out .. 'B' end
					if (x and a or c) == 3 then out = out .. 'C' end
					if a > (x and b or 0) then out = out .. 'D' end
					while x and a <= b do out = out .. 'E' a = a + 1 end
					return out
				end
				return f(true, 1, 2, 0) .. '|' .. f(false, 3, 2, 5) .. '|' .. f(nil, 1, 2, 3)");

			Assert.AreEqual("ABEE|BD|BCD", r.String);
		}

		[Test]
		public void Compare_ErrorsReportTheirLine()
		{
			var ex = Assert.Throws<ScriptRuntimeException>(() => new Script().DoString("local a, b = 1, 'x'\nlocal c = 0\nif a < b then\n  c = 1\nend", null, "cmp.lua"));
			StringAssert.StartsWith("cmp.lua:(3,", ex.DecoratedMessage);
			StringAssert.Contains("attempt to compare number with string", ex.Message);
		}

		[Test]
		public void Compare_StepInStopsOnTheSameLines()
		{
			// The same stops as without fusion: a debugger sees the unfused instructions.
			Assert.AreEqual("1,2,3,4,2,3,4,2,5,6,7,8",
				StepLines("local i = 0\nwhile i < 2 do\n  i = i + 1\nend\nif i == 2 then\n  i = 3\nend\nreturn i"));
		}

		// Instructions per loop iteration (ForLoop included). Before fusion `x = x + 1` ran Local, Literal,
		// Add, StoreLcl, Pop.
		static readonly string[,] ArithmeticCases =
		{
			{ "x = x + 1", "2" },
			{ "x = (x * 31 + i) % 1000003", "4" },
			{ "local y = x - i", "2" },
			{ "x = 2 ^ i", "2" },
			{ "x = t[1] + t[2]", "4" },
			{ "x = x .. ''", "5" },
		};

		[Test]
		public void Arithmetic_LocalAndConstantOperandsAreOneInstruction()
		{
			for (int k = 0; k < ArithmeticCases.GetLength(0); k++)
			{
				string body = ArithmeticCases[k, 0];
				Assert.AreEqual(int.Parse(ArithmeticCases[k, 1]), InstructionsPerIteration("return function(n) local x, t = 1, { 1, 2 } for i = 1, n do " + body + " end end"), body);
			}
		}

		// Every arithmetic operator on every pair of values, in every operand shape the compiler fuses,
		// with and without a store into a local: the result (or error) must match the same operation on
		// two call results, which is never fused.
		const string ArithmeticDifferential = @"
			local MT = {}
			for _, e in ipairs({ '__add', '__sub', '__mul', '__div', '__mod', '__pow' }) do
				MT[e] = function(x, y) return e .. ':' .. type(x) .. ',' .. type(y) end
			end
			local env = { o = setmetatable({}, MT), t = {}, id = function(x) return x end, pcall = pcall, tostring = tostring }

			local literals = { '1', '2.5', '-3', '0', '1e308', '""10""', '""0x10""', '"" 5 ""', '""a""', 'nil', 'true' }
			local values = { '0/0', '1/0', '-(0)', 'o', 't' }
			for _, v in ipairs(literals) do values[#values + 1] = v end
			local isLiteral = {}
			for _, v in ipairs(literals) do isLiteral[v] = true end

			local ops = { '+', '-', '*', '/', '%', '^' }

			local function run(src)
				local f = assert(load(src, 'arith', 't', env))
				local ok, r = pcall(f)
				if ok then return type(r) .. ' ' .. tostring(r) end
				-- The name of a local is the only part of the message that depends on the form.
				local message = tostring(r):match('^.-%d%): (.*)$') or tostring(r)
				return 'error: ' .. message:gsub('on local .- %(a (%a+) value%)', 'on a %1 value')
			end

			local mismatches, checked = {}, 0

			for _, op in ipairs(ops) do
				for _, A in ipairs(values) do
					for _, B in ipairs(values) do
						local reference = run('return id(' .. A .. ') ' .. op .. ' id(' .. B .. ')')
						local forms = {
							'local a, b = ' .. A .. ', ' .. B .. ' return a ' .. op .. ' b',
							'local a, b = ' .. A .. ', ' .. B .. ' local r r = a ' .. op .. ' b return r',
							'local b = ' .. B .. ' return id(' .. A .. ') ' .. op .. ' b',
							'local b = ' .. B .. ' local r r = id(' .. A .. ') ' .. op .. ' b return r',
							'local r r = id(' .. A .. ') ' .. op .. ' id(' .. B .. ') return r',
						}
						if isLiteral[B] then
							forms[#forms + 1] = 'local a = ' .. A .. ' return a ' .. op .. ' ' .. B
							forms[#forms + 1] = 'local a = ' .. A .. ' a = a ' .. op .. ' ' .. B .. ' return a'
							forms[#forms + 1] = 'return id(' .. A .. ') ' .. op .. ' ' .. B
							forms[#forms + 1] = 'local r r = id(' .. A .. ') ' .. op .. ' ' .. B .. ' return r'
						end

						for _, src in ipairs(forms) do
							checked = checked + 1
							local got = run(src)
							if got ~= reference then
								mismatches[#mismatches + 1] = src .. ': ' .. reference .. ' / ' .. got
							end
						end
					end
				end
			end

			return checked, table.concat(mismatches, '\n')";

		[Test]
		public void Arithmetic_FusedOperationsMatchUnfusedOnes()
		{
			DynValue r = new Script().DoString(ArithmeticDifferential);
			Assert.Greater(r.Tuple[0].Number, 1000);
			Assert.AreEqual("", r.Tuple[1].String);
		}

		// Reads and assignments of fields and elements, on every kind of object and key, in every place where one
		// instruction does the work of several: the result (or error) must match the same access through a call,
		// which is never fused, the first time and when the field caches know the way. Lua 5.2.4 finds no
		// mismatch either.
		const string TableDifferential = @"
			local id = function(...) return ... end
			local none = function() end
			local function show(v) local t = type(v) if t == 'table' then local n = rawget(v, 'name') return 'T:' .. (type(n) == 'table' and 'T' or tostring(n)) elseif t == 'function' then return 'function' end return tostring(v) end
			-- Every kind of object. Each case makes new ones: assignments change them.
			local objects = {
			  plain = function() return { name = 'plain', x = 1, f = false, 10, 20, nil, 40, [1.5] = 'half', [-1] = 'minus', [0] = 'zero', m = function(self, a) return self.name, a end } end,
			  empty = function() return {} end,
			  inherits = function() return setmetatable({ name = 'inherits' }, { __index = { x = 2, 11, m = function(self, a) return self.name, a end } }) end,
			  twice = function() return setmetatable({ name = 'twice' }, { __index = setmetatable({}, { __index = { x = 3, y = false } }) }) end,
			  computed = function() return setmetatable({ name = 'computed' }, { __index = function(t, k) return k ~= 'f' and 'got ' .. type(k), 'second' end, __newindex = function(t, k, v) rawset(t, 'name', type(k) .. '=' .. show(v)) end }) end,
			  redirects = function() local store = { name = 'store' } return setmetatable({ name = 'redirects', store = store, x = 5 }, { __index = store, __newindex = store }) end,
			  noindex = function() return setmetatable({ name = 'noindex', x = 6, 30 }, {}) end,
			  string = function() return 'text' end,
			  number = function() return 7 end,
			  nothing = function() return nil end,
			}
			local names = {} for k in pairs(objects) do names[#names + 1] = k end table.sort(names)
			local reads = { '.x', '.f', '.y', '.name', '[1]', '[2]', '[3]', '[4]', '[5]', '[1.5]', '[-1]', '[0]', '[k]', '[""x""]', '.x.y', '[k][k]' }
			local keys = { '1', '3', '1.5', '""x""', '""name""', 'nil', '0/0', 'true', 'k0' }
			local env = { id = id, none = none, show = show, select = select, tostring = tostring, setmetatable = setmetatable, rawget = rawget }
			local out, count = {}, 0
			local function clean(e) return (tostring(e):gsub('^[^:]*:[%d(),-]+: ', ''):gsub(""(%a+) '[^']*' "", ''):gsub('%(a (%a+) value%)', 'a %1 value')) end
			local function run(name, key, body)
			  env.new, env.k0 = objects[name], objects.empty()
			  local f = assert(load('local new, k = new, ' .. key .. ' local o = new() ' .. body, 'c', 't', env))
			  count = count + 1
			  -- The second run finds the fields where the first one did.
			  local results = {}
			  for n = 1, 2 do
			    local r = { pcall(f) }
			    if r[1] then for i = 1, #r do r[i] = show(r[i]) end else r = { 'error', clean(r[2]) } end
			    results[n] = table.concat(r, ' ')
			  end
			  return table.concat(results, ' then ')
			end
			-- The value of a read in every place where the VM treats the instructions around it in one step.
			local places = {
			  { 'local r r = @ return show(r)', 'local r = id(@) return show(r)' },
			  { 'local r = @ return show(r)', 'local r = id(@) return show(r)' },
			  { 'return show(@)', 'local r = id(@) return show(r)' },
			  { 'local f = function() return show(@) end return f()', 'local r = id(@) return show(r)' },
			  { 'local f = function() local r = @ return show(r) end return f()', 'local r = id(@) return show(r)' },
			  { 'local r = 0 if @ then r = 1 end return r', 'local r = 0 if id(@) then r = 1 end return r' },
			  { 'local r = 0 if not @ then r = 1 end return r', 'local r = 0 if not id(@) then r = 1 end return r' },
			  { 'local r = 0 while @ do r = r + 1 if r == 3 then break end end return r', 'local r = 0 while id(@) do r = r + 1 if r == 3 then break end end return r' },
			  { 'local r = 0 repeat r = r + 1 until @ or r == 3 return r', 'local r = 0 repeat r = r + 1 until id(@) or r == 3 return r' },
			  { 'local a = true if a and @ then a = 1 else a = 2 end return a', 'local a if id(@) then a = 1 else a = 2 end return a' },
			  { 'local a = false if a or @ then a = 1 else a = 2 end return a', 'local a if id(@) then a = 1 else a = 2 end return a' },
			  { 'local r = @ or ""none"" return show(r)', 'local r = id(@) if not r then r = ""none"" end return show(r)' },
			  { 'local r = @ and ""some"" return show(r)', 'local r = id(@) if r then r = ""some"" end return show(r)' },
			  { 'local r = 0 if @ == 1 then r = 1 end return r', 'local r = 0 if id(@) == 1 then r = 1 end return r' },
			  { 'o = @ return show(o)', 'local r = id(@) return show(r)' },
			  { 'k = @ return show(k)', 'local r = id(@) return show(r)' },
			}
			for _, name in ipairs(names) do for _, key in ipairs(keys) do for _, read in ipairs(reads) do
			  if key == '1' or read:find('k') then
			    for _, base in ipairs({ 'o', '(id(o))' }) do for _, p in ipairs(places) do
			      local a, b = run(name, key, (p[1]:gsub('@', function() return base .. read end))), run(name, key, (p[2]:gsub('@', function() return '(id(o))' .. read end)))
			      if a ~= b then out[#out + 1] = name .. ' ' .. key .. ' ' .. p[1] .. ' ' .. base .. read .. ': ' .. a .. ' / ' .. b end
			    end end
			  end
			end end end
			-- Assignments, with every kind of value.
			local values = { '1', '""s""', 'nil', 'false', 'v', 'id(v)', 'none()', 'id(1, 2)', 'o', 'v + 1', '{}' }
			local targets = { '.x', '.new', '.name', '[1]', '[3]', '[9]', '[1.5]', '[k]', '[""x""]' }
			local after = ' return show(rawget(o, ""x"")), show(rawget(o, ""new"")), show(rawget(o, ""name"")), show(rawget(o, 1)), show(rawget(o, 3)), show(rawget(o, 9)), show(rawget(o, 1.5)), show(k ~= nil and k == k and rawget(o, k))'
			for _, name in ipairs(names) do for _, key in ipairs(keys) do for _, target in ipairs(targets) do for _, value in ipairs(values) do
			  if key == '1' or target:find('k') then
			    local plain = run(name, key, 'local v = 5 id(o)' .. target .. ' = ' .. value .. after)
			    for _, form in ipairs({ 'o@ = #', 'local f = function() o@ = # end f()', 'local a a, o@ = 0, #' }) do
			      local a = run(name, key, 'local v = 5 ' .. form:gsub('[@#]', function(c) return c == '@' and target or value end) .. after)
			      if a ~= plain then out[#out + 1] = name .. ' ' .. key .. ' ' .. form .. ' ' .. target .. ' ' .. value .. ': ' .. a .. ' / ' .. plain end
			    end
			  end
			end end end end
			-- Methods.
			for _, name in ipairs(names) do for _, call in ipairs({ ':m()', ':m(1)', ':m(id(1, 2))', ':name()', ':len()', ':missing()', ':x()' }) do
			  local plain = run(name, '1', 'local s = id(o) local m = s.' .. call:match('%a+') .. ' return m(s' .. (call:match('%((.+)%)') and ', ' .. call:match('%((.+)%)') or '') .. ')')
			  for _, form in ipairs({ 'return o' .. call, 'return (id(o))' .. call, 'local f = function() return o' .. call .. ' end return f()', 'o' .. call .. ' return o' .. call }) do
			    local a = run(name, '1', form)
			    if a ~= plain then out[#out + 1] = name .. ' ' .. form .. ': ' .. a .. ' / ' .. plain end
			  end
			end end
			return count, table.concat(out, '\n')";

		[Test]
		public void Tables_FusedAccessesMatchUnfusedOnes()
		{
			DynValue r = new Script().DoString(TableDifferential);
			Assert.Greater(r.Tuple[0].Number, 10000);
			Assert.AreEqual("", r.Tuple[1].String);
		}

		// Generic loops over next and the iterator of ipairs, which the VM steps itself, against the same loops over
		// a script function that calls them. Lua 5.2.4 finds no mismatch either.
		const string IterationDifferential = @"
			local step = ipairs({})
			local function nextCall(t, k) return next(t, k) end
			local function stepCall(t, k) return step(t, k) end
			local tables = {
			  '{}', '{ 1 }', '{ 1, 2, nil, 4 }', '{ x = 1, y = 2 }', '{ 1, 2, x = 3, [1.5] = 4, [true] = 5 }',
			  'setmetatable({ 1, 2 }, { __index = { 7, 7, 7 }, __newindex = error })', '{ {}, { 1 } }', '{ false, false }',
			}
			-- @ is the iterator, its table and its first key.
			local loops = {
			  'for k in @ do P(k) end',
			  'for k, v in @ do P(k, v) end',
			  'for k, v, w in @ do P(k, v, w) end',
			  'for k, v in @ do P(k, v) k = nil v = nil end',
			  'for k, v in @ do P(k, v) if k == 1 then break end end',
			  'for k, v in @ do if v == 1 then t[k] = nil elseif v == 2 then t[k] = 9 end P(k, v) end',
			  'local fs = {} for k, v in @ do fs[#fs + 1] = function() v = show(v) .. 1 return k, v end end for i = 1, #fs do P(fs[i]()) P(fs[i]()) end',
			  'local function f() for k, v in @ do return k, v end return 0 end P(f())',
			  'for k, v in @ do for l, w in @ do P(k, v, l, w) end end',
			  'local c = coroutine.wrap(function() for k, v in @ do coroutine.yield(k, v) end return 0 end) P(c()) P(c())',
			}
			local firsts = { { 'next', 'nil' }, { 'next', '1' }, { 'next', '""none""' }, { 'next', '0/0' }, { 'step', '0' }, { 'step', '1' }, { 'step', '-5' }, { 'step', '0.5' }, { 'step', 'nil' }, { 'step', '{}' } }
			local out, count = {}, 0
			local function show(v) return type(v) == 'table' and 'T' or tostring(v) end
			local function run(iterator, src)
			  local log = {}
			  local function P(...) local r = { ... } for i = 1, select('#', ...) do r[i] = show(r[i]) end log[#log + 1] = table.concat(r, ' ') end
			  local f = assert(load(src, 'c', 't', { P = P, show = show, iterator = iterator, setmetatable = setmetatable, coroutine = coroutine, error = error }))
			  local ok = pcall(f)
			  return tostring(ok) .. ' ' .. table.concat(log, ',')
			end
			for _, t in ipairs(tables) do for _, loop in ipairs(loops) do for _, first in ipairs(firsts) do
			  local src = 'local t = ' .. t .. ' ' .. loop:gsub('@', function() return 'iterator, t, ' .. first[2] end)
			  local fused, called = run(first[1] == 'next' and next or step, src), run(first[1] == 'next' and nextCall or stepCall, src)
			  count = count + 1
			  if fused ~= called then out[#out + 1] = first[1] .. ' ' .. src .. ': ' .. fused .. ' / ' .. called end
			end end end
			return count, table.concat(out, '\n')";

		[Test]
		public void Loops_FusedIterationsMatchCalledOnes()
		{
			DynValue r = new Script().DoString(IterationDifferential);
			Assert.AreEqual(800, r.Tuple[0].Number);
			Assert.AreEqual("", r.Tuple[1].String);
		}

		[Test]
		public void Loops_AnIterationWithoutABodyIsTwoInstructions()
		{
			// The step, and the jump back that clears the variables.
			string loop = "local t = {{}} for i = 1, {0} do t[i] = i end return function(n) for i = 1, n do for k, v in {1} do end end end";

			foreach (string iterator in new[] { "pairs(t)", "ipairs(t)", "next, t" })
				Assert.AreEqual(20, InstructionsPerIteration(string.Format(loop, 20, iterator)) - InstructionsPerIteration(string.Format(loop, 10, iterator)), iterator);
		}

		[Test]
		public void Arithmetic_ModuloFollowsLua52()
		{
			DynValue r = new Script().DoString(@"
				local a, b, c, d = 5, -5, 5.5, -3
				return a % -3, b % 3, c % -2, a % d, b % 3.5, -0.0 % 2");

			Assert.AreEqual("-1\t1\t-0.5\t-1\t2\t0", r.ToPrintString());
		}

		[Test]
		public void Arithmetic_MetamethodThatYieldsInsideAFusedAssignment()
		{
			DynValue r = new Script().DoString(@"
				local mt = {}
				mt.__add = function(a, b) coroutine.yield('add') return setmetatable({ v = a.v + b }, mt) end
				local co = coroutine.wrap(function()
					local x = setmetatable({ v = 0 }, mt)
					for i = 1, 3 do x = x + 1 end
					return x.v
				end)
				local steps = {}
				local v = co()
				while v == 'add' do steps[#steps + 1] = v v = co() end
				return #steps .. '|' .. v");

			Assert.AreEqual("3|3", r.String);
		}

		[Test]
		public void Arithmetic_StoreIsSeenByClosuresAndKeepsTheLoopCount()
		{
			DynValue r = new Script().DoString(@"
				local x = 0
				local get = function() return x end
				local n = 0
				for i = 1, 3 do x = x + i i = i + 10 n = n + 1 end
				return get(), n");

			Assert.AreEqual("6\t3", r.ToPrintString());
		}

		[Test]
		public void Arithmetic_ErrorsReportTheirLine()
		{
			var ex = Assert.Throws<ScriptRuntimeException>(() => new Script().DoString("local x = {}\nlocal y = 0\ny = x + 1", null, "arith.lua"));
			StringAssert.StartsWith("arith.lua:(3,", ex.DecoratedMessage);
			StringAssert.Contains("attempt to perform arithmetic on local 'x' (a table value)", ex.Message);
		}

		// Instructions per loop iteration (ForLoop included). A number the compiler can compute is an operand
		// like a literal, so it fuses. The last four stay as they are: '^' and '%' can give another result on
		// the runtime that loads a dump, the sign of a nan depends on the processor, and strings convert at
		// run time.
		static readonly string[,] FoldingCases =
		{
			{ "x = x % -3", "2" },
			{ "x = x * (60 * 60 * 24)", "2" },
			{ "x = x + (2 + 6) / 2 - 4", "3" },
			{ "x = x - - -1", "2" },
			{ "if x == -1 then end", "2" },
			{ "x = t[-1]", "2" },
			{ "x = x * (2 ^ 3)", "5" },
			{ "x = x * (7 % 4)", "5" },
			{ "x = x * (0 / 0)", "5" },
			{ "x = x * ('2' * 3)", "7" },
		};

		[Test]
		public void Folding_ConstantOperandsAreOneOperand()
		{
			for (int k = 0; k < FoldingCases.GetLength(0); k++)
			{
				string body = FoldingCases[k, 0];
				Assert.AreEqual(int.Parse(FoldingCases[k, 1]), InstructionsPerIteration("return function(n) local x, t = 1, { 1, 2 } for i = 1, n do " + body + " end end"), body);
			}
		}

		// Every arithmetic operator and unary minus on literals, against the same operation on two call
		// results, which the VM always computes; from source, and through a dump. "%.17g" shows every bit of
		// a number, the sign of a zero and of a nan included.
		const string FoldingDifferential = @"
			local env = { id = function(x) return x end }
			local literals = {
				'0', '1', '3', '2.5', '0.1', '1e308', '5e-324', '(1e308 * 10)', '0x10', '9007199254740993',
				'""10""', '""a""', 'nil', 'true',
			}

			local function describe(ok, r)
				if not ok then
					-- The forms differ in the column, and only a constant has a name.
					r = tostring(r):gsub('^.-:%(1,[%d%-]+%)', ''):gsub(""on constant '.-' %(a (%a+) value%)"", 'on a %1 value')
					return 'error: ' .. r
				end
				return type(r) .. ' ' .. (type(r) == 'number' and string.format('%.17g', r) or tostring(r))
			end

			local mismatches, checked = {}, 0

			local function check(folded, reference)
				local expected = describe(pcall(load('return ' .. reference, '=c', 't', env)))
				local f = assert(load('return ' .. folded, '=c', 't', env))

				for _, g in ipairs({ f, load(string.dump(f), '=c', 'b', env) }) do
					checked = checked + 1
					local got = describe(pcall(g))
					if got ~= expected then
						mismatches[#mismatches + 1] = folded .. ': ' .. expected .. ' / ' .. got
					end
				end
			end

			for _, a in ipairs(literals) do
				check('-' .. a, '-id(' .. a .. ')')
				check('- - ' .. a, '-id(-id(' .. a .. '))')
				check('-(' .. a .. ')', '-id(' .. a .. ')')

				for _, b in ipairs(literals) do
					for _, op in ipairs({ '+', '-', '*', '/', '%', '^' }) do
						local ia, ib = 'id(' .. a .. ')', 'id(' .. b .. ')'
						check(a .. op .. b, ia .. op .. ib)
						check('(-' .. a .. ')' .. op .. ' -' .. b, 'id(-' .. ia .. ')' .. op .. 'id(-' .. ib .. ')')
						check(a .. op .. b .. op .. a, op == '^' and ia .. op .. 'id(' .. ib .. op .. ia .. ')'
							or 'id(' .. ia .. op .. ib .. ')' .. op .. ia)
					end
				end
			end

			return checked, table.concat(mismatches, '\n')";

		[Test]
		public void Folding_MatchesTheVirtualMachine()
		{
			DynValue r = new Script().DoString(FoldingDifferential);
			Assert.AreEqual("", r.Tuple[1].String);
			Assert.AreEqual((14 * 3 + 14 * 14 * 6 * 3) * 2, r.Tuple[0].Number);
		}

		[Test]
		public void Folding_ErrorsStayAtRunTimeWithTheirLine()
		{
			Script s = new Script();
			DynValue f = s.LoadString("if false then return -{} end\nlocal x = 1 + 2\nreturn 3 * 4 - nil", null, "fold.lua");
			var ex = Assert.Throws<ScriptRuntimeException>(() => s.Call(f));
			StringAssert.StartsWith("fold.lua:(3,", ex.DecoratedMessage);
			StringAssert.Contains("attempt to perform arithmetic on a nil value", ex.Message);
		}

		[Test]
		public void BinDump_ForLoopRoundTrips()
		{
			Script s1 = new Script();
			DynValue fn = s1.DoString(LoopSource);

			using (MemoryStream ms = new MemoryStream())
			{
				s1.Dump(fn, ms);
				ms.Seek(0, SeekOrigin.Begin);
				DynValue loaded = new Script().LoadStream(ms);
				Assert.AreEqual(20.0, loaded.Function.Call(5).Number);
			}
		}

		[Test]
		public void BinDump_LoadsAPreviousVersionDumpWithLoops()
		{
			using (MemoryStream ms = new MemoryStream(Convert.FromBase64String(LoopDump0x152)))
			{
				DynValue fn = new Script().LoadStream(ms, null, "old.lua");
				Assert.AreEqual(20.0, fn.Function.Call(5).Number);
			}
		}

		const string LoopSource = @"return function(n)
  local fs, s = {}, 0
  for i = 1, n do
    if i ~= 3 and i <= n then fs[#fs + 1] = function() return i end end
  end
  for k = #fs, 1, -1 do s = s + fs[k]() * 2 - 1 end
  return s
end
";

		// LoopSource's function dumped in format 0x152 (before the fused opcodes) by origin/next 90c9c2a.
		const string LoopDump0x152 = "HU1PT04jDRp/UgEBTwcAAAABbgABAQJmcwACAgFzAAMDAWkABAQBawEABQRfRU5WAQED/////////xVPAQYLPGNodW5rXzE6MT4AFgUCBQABAgMEFwEABwAFAQMAAAAAAAAAAAoBAAEKAAACAgILADIDBQEDAAAAAAAA8D8yAgUBAwAAAAAAAPA/MgEUAwMeMQoAAAMLAwUBAwAAAAAAAAhAJDMqIBsLAwsAIi4cLhQEAwYfAgUDGyQVBAEHCzxjaHVua18xOjQ+ABYA/wANBhoBGgAFAQALAQsBKwUBAwAAAAAAAPA/JQ4BAAD/AgIUBAMbLhQDAzEBGw8CAwUBAwAAAAAAAPA/MgMFAQMAAAAAAADwPywyAgsBKzIBFAQEHkwKAAAECwILAQsEDwAYAAgABQEDAAAAAAAAAEAnJQUBAwAAAAAAAPA/JgoAAAICARQEBDEBGzsCAwsCGgEaAAYBAA8DAQEGAQACEwEBAQEGAQACDwEBAQEBAQEBBgEABBkBAQEBAQEBAQEBAQYAADQCAQEBBgAANwgBBgAAQAMGAAAeJQEBAQEBAQEGAABEAwb/AAIPBgIAAgMBAQEGAQACFQEBAQEBAQEBAQEGAAAYFwEBAQEBAQEBAQEBBgAAMAMBAQEGAQACCAEGAQAAAw==";
	}
}
