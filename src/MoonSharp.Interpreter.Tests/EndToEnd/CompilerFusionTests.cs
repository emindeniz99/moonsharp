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
			Script s = new Script(CoreModules.TableIterators);
			s.Options.RegisterVm = false; // this counts instructions of the stack code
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

		[Lua52]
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

		[Lua52]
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

		[Lua52]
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

		[Lua52]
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
			s.Options.RegisterVm = false; // this counts instructions of the stack code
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

		[Lua52]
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
			Assert.AreEqual("1,2,3,4,2,3,4,2,5,6,8",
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

		[Lua52]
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

		[Lua52]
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

		[Lua52]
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

		// Lua functions and functions of the library that return several values, in every place that takes them, against
		// a list that a C# function returned through pcall. Lua 5.2.4 finds no mismatch either.
		const string ReturnDifferential = @"
			local unpack = table.unpack
			local id, none = function(...) return ... end, function() end
			local probe = function(...) return select('#', ...), ... end
			-- Each makes f, a function that returns the values after it.
			local producers = {
			  { 'local function f() return 1, 2 end', 2, 1, 2 },
			  { 'local function f() return nil, 2 end', 2, nil, 2 },
			  { 'local function f() return 1, nil end', 2, 1 },
			  { 'local function f() return nil, nil end', 2 },
			  { 'local function f() return 1, 2, 3, 4, 5 end', 5, 1, 2, 3, 4, 5 },
			  { 'local function f() return 1, none() end', 1, 1 },
			  { 'local function f() return none(), none() end', 1 },
			  { 'local function f() return id(1, 2), none() end', 1, 1 },
			  { 'local function f() return id(1, 2), id(3, 4) end', 3, 1, 3, 4 },
			  { 'local function f() return 1, unpack({ 2, 3 }) end', 3, 1, 2, 3 },
			  { 'local function f() return 1, unpack({}, 1, 40) end', 41, 1 },
			  { 'local function f() return 1, unpack({}, 1, 400) end', 401, 1 },
			  { 'local function f() local function g(...) return 1, ... end return g(2, nil) end', 3, 1, 2 },
			  { 'local function f() local a, b = 1, 2 local g = function() a = a + 1 end g() return a, b end', 2, 2, 2 },
			  { 'local function g() return 1, 2 end local function f() return g() end', 2, 1, 2 },
			  { 'local function r(n) if n == 0 then return 1, 2 end return r(n - 1) end local function f() return r(5) end', 2, 1, 2 },
			  { 'local a = 5 local function g() local b = 6 local h = function() return a, b end b = 7 return h() end local function f() local c = 1 local k = function() return c end return g() end', 2, 5, 7 },
			  { 'local function g(n) if n == 0 then return 1, 2 end return (g(n - 1)), 3 end local function f() return g(2) end', 2, 1, 3 },
			  { 'local g = setmetatable({}, { __call = function() return 1, 2 end }) local function f() return g() end', 2, 1, 2 },
			  { 'local function f() return probe, 6 end', 2, probe, 6 },
			  { 'local function f() return false, ""message"" end', 2, false, 'message' },
			  { 'local function f(...) local g = function(...) return ... end return g() end', 0 },
			  { 'local function f() return (function(...) local a, b, c = 7, 8, 9 return ... end)() end', 0 },
			  { 'local function f() return unpack({}) end', 0 },
			  -- C# functions, called by the consumer itself or by a function that returns their results.
			  { 'local f = string.rep(""k=v "", 50):gmatch(""(%w)=(%w)"")', 2, 'k', 'v' },
			  { 'local function f() return string.find(""abc"", ""b"") end', 2, 2, 2 },
			  { 'local function f() return string.find(""abcd"", ""b(c)()"") end', 4, 2, 3, 'c', 4 },
			  { 'local function f() return string.gsub(""abc"", ""b"", ""x"") end', 2, 'axc', 1 },
			  { 'local function f() return (""12-34""):match(""(%d+)-(%d+)"") end', 2, '12', '34' },
			  { 'local function f() return next({ k = 8 }) end', 2, 'k', 8 },
			  { 'local function f() return unpack({ 1, nil, 3 }, 1, 3) end', 3, 1, nil, 3 },
			  { 'local function f() local t = { probe, 6 } local g = function() return t end return unpack(g()) end', 2, probe, 6 },
			  { 'local function f() return select(2, 0, 1, 2) end', 2, 1, 2 },
			  { 'local function f() return math.modf(-3.5) end', 2, -3, -0.5 },
			  { 'local function g() return math.frexp(8) end local function f() return g() end', 2, 0.5, 4 },
			}
			local consumers = {
			  'f() return 0', 'return f()', 'return (f())', 'return 5, f()', 'return f(), 5', 'return f(), f()',
			  'local a = f() return a', 'local a, b = f() return a, b', 'local a, b, c = f() return a, b, c', 'local z, a, b = 0, f() return z, a, b',
			  'local a a = f() return a', 'local a, b a, b = f() return a, b', 'local a, b, c = 7, 7, 7 a, b, c = f() return a, b, c',
			  'local a, b b, a = f() return a, b', 'local a, b local g = function() a, b = f() end g() return a, b',
			  'local a, b local g = function() return a, b end a, b = f() return g()',
			  'local t = {} t.x, t.y = f() return t.x, t.y', 'local t = {} t.x = f() return t.x', 'local t = {} t[1], t[2] = f() return t[1], t[2]',
			  'return id(f())', 'return id(9, f())', 'return id(f(), 9)', 'return id(f(), f())', 'return id(none(), f())', 'return id((f()))', 'id(f()) return id(9, f())',
			  'local g = function(a, b) return b, a end return g(f())', 'local g = function(a, b) return b, a end return g(9, f())', 'local g = function(...) return select(""#"", ...), ... end return g(f())',
			  'local g = function() return 8, 9 end return g(f())', 'local o = { m = function(self, a, b) return type(self), a, b end } return o:m(f())', 'local o = { m = function(self, ...) return ... end } return o:m(9, f())',
			  'local t = { f() } return #t, t[1], t[2]', 'local t = { 9, f() } return #t, t[1], t[2], t[3]', 'local t = { f(), 9 } return #t, t[1], t[2]', 'local t = { f(), x = 1 } return t.x, t[1], t[2]', 'local t = { x = f() } return t.x',
			  'return select(""#"", f())', 'return select(""#"", 1, f())', 'return pcall(f)', 'local a, b, c = pcall(f) return a, b, c', 'local a = pcall(f) return a', 'pcall(f) return 0', 'local t = { pcall(f) } return #t, t[1], t[2], t[3]', 'return id(pcall(f))', 'return id(9, pcall(id, f()))', 'return id(xpcall(f, show))', 'local a, b = pcall(pcall, f) return a, b', 'local a, b, c = pcall(f) return id(a, b, c, pcall(none))', 'return pcall(id, f())', 'return pcall(error, f())', 'return pcall(function() return f(), missing.x end)',
			  'if f() then return 1 end return 0', 'if not f() then return 1 end return 0', 'if pcall(f) then return 1 end return 0', 'return pcall(f) == true', 'return 1 == f()', 'return pcall(function() return f() < 2 end)', 'return pcall(function() return 2 <= f() end)', 'return pcall(function() return f() * f() end)', 'return pcall(function() return f().x end)', 'return pcall(function() local k = 1 return f()[k] end)', 'return pcall(function() return f():m(1) end)', 'return pcall(function() return 9 - f() end)', 'return pcall(function() return ""!"" .. f() end)', 'return f() == 1', 'return f() and 5', 'return f() or 5', 'local n = 0 while f() do n = n + 1 if n == 3 then break end end return n',
			  'return pcall(function() return f() + 1 end)', 'return pcall(function() return f() .. ""!"" end)', 'return pcall(function() return missing(f()) end)', 'return pcall(function() local m = {} m(f()) end)',
			  'return type(f()())', 'return pcall(function() return f()() end)', 'return pcall(function() return f()(4) end)', 'return pcall(function() f()(f()) end)',
			  'local c = coroutine.wrap(function() return f() end) return c()', 'local c = coroutine.wrap(f) return c()', 'local c = coroutine.wrap(function() local a, b = coroutine.yield(f()) return b, a end) id(c()) return c(f())', 'local c = coroutine.wrap(function() coroutine.yield(9, f()) end) return c()',
			  'local t = setmetatable({}, { __index = function() return f() end }) return t.x', 'local t = setmetatable({}, { __index = function() return f() end }) local a, b = t.x return a, b', 'local t = setmetatable({}, { __index = function() return f() end }) return id(t.x)',
			  'local t = setmetatable({}, { __newindex = function() return f() end }) t.x = 1 return 6', 'local t = setmetatable({}, { __add = function() return f() end }) local a, b = t + 1 return a, b', 'local t = setmetatable({}, { __lt = function() return f() end }) return t < t',
			  'local n = 0 for a, b in function() n = n + 1 if n < 3 then return f() end end do id(a, b) end return n', 'for a, b in f do return a, b end return ""none""',
			  'return tostring(f())', 'return math.max(9, 9, (tonumber((f())) or 0))', 'local s = """" for i = 1, 3 do local a, b = f() s = s .. show(a) .. show(b) end return s',
			  'do return f() end', 'local a, b = f() local g = function() return a, b end a = 4 return g()',
			}
			local out, count = {}, 0
			local function show(v) return (type(v) == 'function' or type(v) == 'table') and type(v) or tostring(v) end
			local function result(...) local r = { ... } for i = 1, select('#', ...) do r[i] = show(r[i]) end return table.concat(r, ' ') end
			local function run(src, reference)
			  local env = { id = id, none = none, show = show, probe = probe, reference = reference, unpack = unpack, select = select, type = type, tostring = tostring, tonumber = tonumber, pcall = pcall, error = error, coroutine = coroutine, math = math, string = string, next = next, setmetatable = setmetatable }
			  local function outcome(ok, ...) if ok then return result(...) end return 'error ' .. tostring((...)) end
			  return outcome(pcall(assert(load(src, 'c', 't', env))))
			end
			for _, p in ipairs(producers) do for _, consumer in ipairs(consumers) do
			  local returned = run(p[1] .. '\n' .. consumer)
			  local reference = run('local f = reference\n' .. consumer, function() return select(2, pcall(unpack, p, 3, p[2] + 2)) end)
			  count = count + 1
			  if returned ~= reference then out[#out + 1] = p[1] .. ' ' .. consumer .. ': ' .. returned .. ' / ' .. reference end
			end end
			return count, table.concat(out, '\n')";

		[Test]
		public void Calls_SeveralResultsMatchThoseOfACSharpFunction()
		{
			DynValue r = new Script().DoString(ReturnDifferential);
			Assert.Greater(r.Tuple[0].Number, 3200);
			Assert.AreEqual("", r.Tuple[1].String);
		}

		// Constructors of every size, with a last value that gives several, against the fields they list: the order
		// of pairs (named fields first), the length, and the same after more fields have gone in and out.
		const string ConstructorSizes = @"
			local checked, wrong = 0, {}
			local function check(src, names, count, ...)
			  for _, dumped in ipairs({ false, true }) do
			    local f = assert(load(src))
			    if dumped then f = assert(load(string.dump(f))) end
			    local t = f(...)
			    local expected = {}
			    for i = 1, names do expected[#expected + 1] = 'k' .. i end
			    for i = 1, count do expected[#expected + 1] = i end
			    local function same(when)
			      local n = 0
			      for k, v in pairs(t) do
			        n = n + 1
			        if k ~= expected[n] or v ~= 'v' .. k then wrong[#wrong + 1] = when .. ' ' .. src .. ': ' .. tostring(k) .. ' ' .. tostring(v) end
			      end
			      if n ~= #expected or #t ~= count then wrong[#wrong + 1] = when .. ' ' .. src .. ': ' .. n .. ' fields, length ' .. #t end
			      checked = checked + 1
			    end
			    same('new')
			    for i = count + 1, count + 3 do t[i] = 'v' .. i expected[#expected + 1] = i end
			    t.last = 'vlast' expected[#expected + 1] = 'last'
			    count = count + 3 same('grown')
			    for i = count, count - 2, -1 do t[i] = nil end
			    expected = { unpack(expected, 1, names + count - 3) } expected[#expected + 1] = 'last'
			    count = count - 3 same('cut')
			  end
			end
			local values = {} for i = 1, 5000 do values[i] = 'v' .. i end
			for _, names in ipairs({ 0, 1, 2, 4, 5, 8, 9, 17 }) do for _, listed in ipairs({ 0, 1, 3, 4, 5, 6, 8, 9, 20 }) do for _, more in ipairs({ 0, 1, 4, 5, 30 }) do
			  local fields = {}
			  for i = 1, names do fields[i] = 'k' .. i .. ' = ""vk' .. i .. '""' end
			  for i = 1, listed do fields[#fields + 1] = '""v' .. i .. '""' end
			  if more > 0 then
			    fields[#fields + 1] = '...'
			    check('return { ' .. table.concat(fields, ', ') .. ' }', names, listed + more, unpack(values, listed + 1, listed + more))
			    fields[#fields] = '(function(...) return ... end)(...)'
			    check('return { ' .. table.concat(fields, ', ') .. ' }', names, listed + more, unpack(values, listed + 1, listed + more))
			  else
			    check('return { ' .. table.concat(fields, ', ') .. ' }', names, listed)
			  end
			end end end
			-- More than NewTable counts.
			local many = {} for i = 1, 5000 do many[i] = '""v' .. i .. '""' end
			check('return { ' .. table.concat(many, ', ') .. ' }', 0, 5000)
			for i = 1, 5000 do many[i] = 'k' .. i .. ' = ""vk' .. i .. '""' end
			check('return { ' .. table.concat(many, ', ') .. ' }', 5000, 0)
			-- An element that is stored before the others are counted.
			for _, key in ipairs({ 3, 6, 9 }) do
			  local t = load('return { [' .. key .. '] = ""first"", ... }')(unpack(values, 1, 8))
			  if #t ~= (key == 9 and 9 or 8) or t[key] ~= (key == 9 and 'first' or 'v' .. key) then wrong[#wrong + 1] = 'key ' .. key end
			end
			return checked, table.concat(wrong, '\n')";

		[Lua52]
		[Test]
		public void Constructors_OfEverySizeListTheirFieldsInOrder()
		{
			DynValue r = new Script().AllowingDumps().DoString(ConstructorSizes);
			Assert.Greater(r.Tuple[0].Number, 1000);
			Assert.AreEqual("", r.Tuple[1].String);
		}

		[Test]
		public void Constructors_FieldOfALocalOrAConstantIsOneInstruction()
		{
			// Before InitFieldF: the key, the value and TblInitN. The others are ForLoop, NewTable and the store.
			Assert.AreEqual(3 + 2, InstructionsPerIteration("return function(n) for i = 1, n do local t = { x = i, y = 'a' } end end"));
		}

		[Test]
		public void Constructors_FieldsAreStoredAsAssignmentsStoreThem()
		{
			// The instructions of a constructor remember the hash of their key: a key that changes, one that comes
			// twice and a nil value must do what t[k] = v does.
			DynValue r = new Script().DoString(@"
				local function id(...) return ... end
				local function make(k, v)
					local a, b = 1, nil
					return { x = v, y = a, z = b, x = a, [k] = v, w = id(v, 2), n = nil, [id(k)] = id(k), s = 'text', t = true, u = v, [k .. 'x'] = a }
				end
				local function same(k, v)
					local a, b = 1, nil
					local t = {}
					t.x = v t.y = a t.z = b t.x = a t[k] = v t.w = id((v)) t.n = nil t[id(k)] = id(k) t.s = 'text' t.t = true t.u = v t[k .. 'x'] = a
					return t
				end
				local out = {}
				for round = 1, 2 do for _, k in ipairs({ 'x', 'k', 'n', 's', '' }) do for _, v in ipairs({ 'v', 5, false }) do
					local a, b = make(k, v), same(k, v)
					local n = 0
					for name, value in pairs(a) do n = n + 1 if b[name] ~= value then out[#out + 1] = k .. ' ' .. tostring(v) .. ': ' .. name end end
					for name in pairs(b) do n = n - 1 end
					if n ~= 0 then out[#out + 1] = k .. ' ' .. tostring(v) .. ' has other fields' end
				end end end
				return table.concat(out, '; '), make('k').u, (pcall(make))");

			Assert.AreEqual("\tnil\tfalse", r.ToPrintString());

			// A value of another script fails at the constructor.
			Table foreign = new Table(new Script());
			Script s = new Script();
			s.Globals["foreign"] = DynValue.NewCallback((ctx, args) => DynValue.NewTable(foreign));
			r = s.DoString("local v = foreign()\nreturn pcall(function() return {\ny = 1,\nx = v } end)", null, "init.lua");
			Assert.AreEqual("init.lua:(2,24-4,7): Attempt to perform operations with resources owned by different scripts.", r.Tuple[1].String);
		}

		[Lua52]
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

		[Lua52]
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

		[Lua52]
		[Test]
		public void Arithmetic_ErrorsReportTheirLine()
		{
			var ex = Assert.Throws<ScriptRuntimeException>(() => new Script().DoString("local x = {}\nlocal y = 0\ny = x + 1\nreturn y", null, "arith.lua"));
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

		[EveryLuaVersion]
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
			DynValue r = new Script().AllowingDumps().DoString(FoldingDifferential);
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

		// A dump of a format before the fused opcodes: it belongs to the version that wrote it.
		[Test]
		public void BinDump_RefusesAPreviousVersionDumpWithLoops()
		{
			using (MemoryStream ms = new MemoryStream(Convert.FromBase64String(LoopDump0x152)))
			{
				var ex = Assert.Throws<SyntaxErrorException>(() => new Script().LoadStream(ms, null, "old.lua"));
				Assert.AreEqual("bad binary format (the chunk was made by another version of MoonSharp: make this bytecode again with this version)", ex.Message);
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

		[Lua52]
		[Test]
		public void Loops_AnIteratorOfTheHostIsCalled()
		{
			// The step of a loop runs next and the iterator of ipairs in place. Another C# function that gets a table
			// and a number is neither.
			Script s = new Script();
			s.Globals["down"] = DynValue.NewCallback((ctx, args) =>
			{
				double i = args[1].Number - 1;
				return i < 1 ? DynValue.Nil : DynValue.NewTuple(DynValue.NewNumber(i), args[0].Table.Get(i));
			});
			DynValue r = s.DoString(@"
				local t, out = { 'a', 'b', 'c' }, ''
				for i, v in down, t, #t + 1 do out = out .. i .. v end
				for i, v in rawget, t, 0 do out = out .. tostring(i) end
				for v in rawget, t, 1 do out = out .. v break end
				return out");
			Assert.AreEqual("3c2b1aa", r.String);
		}
	}
}
