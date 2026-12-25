using System;
using System.Collections.Generic;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.DataStructs;
using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Execution.Scopes;
using MoonSharp.Interpreter.Execution.VM;
using MoonSharp.Interpreter.Tree.Expressions;
using MoonSharp.Interpreter.Tree.Statements;

namespace MoonSharp.Interpreter.Tree
{
	/// <summary>
	/// A function that waits to be compiled: what the parser knows of it.
	/// </summary>
	internal sealed class RegisterCandidate
	{
		public Statement Body;
		public SymbolRef[] Locals; // the parameters first
		public SymbolRef VarArgTable; // Lua 5.5: t of function f(...t)
		public int Parameters;
		public int VarArgs = -1; // the local that holds '...'
		public string Name; // null for one that a traceback names by its place
		public SourceRef Begin, End; // 'function' and its 'end', null for a chunk
		public int Env = -1; // Script.LoadFunction with an environment: the local _ENV, which the function reads from its first upvalue
		public bool IsChunk;
		public bool Closes; // Lua 5.5: a local with <close>
	}

	/// <summary>
	/// Compiles the functions of a chunk to register code (RegisterProto.cs), from the syntax tree: all of them, or none when one has more
	/// than MaxRegisters.
	///
	/// Register allocation follows Lua 5.2's lcode.c in spirit (ideas only, no code): temporaries are a stack
	/// above the locals, and a call has its function and arguments in consecutive registers at the top, so the
	/// frame of the callee starts at its first argument.
	/// </summary>
	internal sealed class RegisterCompiler
	{
		// The chunk gets stack code. Lua refuses the function: it has 255 registers, and 200 locals.
		sealed class TooManyRegisters : Exception
		{
		}

		// The calls of this class inside each other. The parser stops at 200 levels of blocks and expressions, of which one is two here
		// at most, but for operators of many priorities in each other. Chains are no levels (Shorten).
		const int MaxDepth = 450;
		const int MaxRegisters = 16000; // CloseFrom has twice a register in 16 bits
		const int Open = -1; // all the values of a call or '...'

		ByteCode m_Bc;
		bool m_Lua55;
		readonly GrowingArray<RInstr> m_Code = new GrowingArray<RInstr>();
		readonly GrowingArray<int> m_Sources = new GrowingArray<int>();
		readonly GrowingArray<RFunction> m_Functions = new GrowingArray<RFunction>();
		// The functions of the load in the order in which their register code follows: one after all those that were met before it. The
		// address of the first.
		readonly GrowingArray<RegisterCandidate> m_Candidates = new GrowingArray<RegisterCandidate>();
		int m_FirstAddress;
		readonly GrowingArray<LuaValue> m_K = new GrowingArray<LuaValue>();
		// The constants by their hash: for each bucket the index of one, plus 1, and for each constant the index of the next.
		// Three dictionaries, for numbers, integers and strings, were 34 KB of code in an IL2CPP player.
		int[] m_Buckets = new int[32];
		readonly GrowingArray<int> m_NextConstant = new GrowingArray<int>();
		readonly GrowingArray<RStatement> m_Statements = new GrowingArray<RStatement>();
		int m_Nil, m_True, m_False;
		SymbolRef[] m_Symbols;
		int m_Locals;
		// The name of each access with a cache: the key that an error names.
		readonly GrowingArray<string> m_Keys = new GrowingArray<string>();
		int m_Next, m_Max; // registers
		int m_Depth;
		// Where the statement that is compiled stands, and the number of that position (ByteCode.SourceAt), which each instruction
		// has that names no line.
		Place m_Place;
		int m_Position;
		readonly GrowingArray<RScope> m_Scopes = new GrowingArray<RScope>();
		readonly GrowingArray<RNames> m_Names = new GrowingArray<RNames>();
		int m_Breaks, m_Continues; // the lists of jumps out of the innermost loop, and to the end of its iteration

		/// <summary>
		/// Compiles a chunk, or the function of Script.LoadFunction, with the functions in it. Returns the address where it starts, or -1
		/// when one of them has more registers than an instruction can name.
		/// </summary>
		internal static int CompileAll(ByteCode bc, RegisterCandidate main)
		{
			Script script = bc.Script;
			RegisterCompiler compiler = script.RegisterCompiler ?? new RegisterCompiler();
			script.RegisterCompiler = null; // the interrupt handler can load inside this load
			compiler.m_Bc = bc;
			compiler.m_Lua55 = script.Lua55;
			int first = compiler.m_FirstAddress = bc.Count;
			GrowingArray<RegisterCandidate> candidates = compiler.m_Candidates;
			candidates.Add(main);

			try
			{
				for (int k = 0; k < candidates.Count; k++)
				{
					int count = candidates.Count;
					compiler.m_Far = compiler.m_TooFar = false;
					RegisterProto p = compiler.Compile(candidates[k]);

					if (compiler.m_TooFar)
					{
						candidates.Truncate(count);
						compiler.m_Far = true;
						compiler.m_TooFar = false;
						p = compiler.Compile(candidates[k]);
					}

					bc.AddRegisterCode(p);
					compiler.CountLoad(compiler.m_Code.Count % CountInterval, 0);
				}
			}
			catch (TooManyRegisters)
			{
				bc.DropRegisterCode();
				return -1;
			}

			candidates.Clear();

			// Not after a long function: nothing counts this memory.
			if (compiler.m_Code.Capacity <= 1024 && compiler.m_K.Capacity <= 1024 && candidates.Capacity <= 1024)
			{
				compiler.Clear();
				compiler.m_Bc = null;
				script.RegisterCompiler = compiler;
			}

			bc.SealRegisters();
			return first;
		}

		// The limits of the script see a long function while it is compiled.
		const int CountInterval = 1024;

		void CountLoad(int instructions, int unfinished)
		{
			m_Bc.UnfinishedBytes = (long)(MemoryMeter.ValueBytes + 4) * unfinished;
			m_Bc.Script.CountCode(m_Bc); // the memory limit can end the load here
			m_Bc.Script.MainProcessor.CountLoadWork(2 * instructions); // one stands for about two of stack code, in time too
		}

		void Clear()
		{
			m_Code.Clear();
			m_Sources.Clear();
			m_Functions.Clear();
			m_K.Clear();
			m_Keys.Clear();
			m_Statements.Clear();
			m_Scopes.Clear();
			m_Names.Clear();
			m_WaitingOperands.Clear();
			m_Known = null;

			if (m_NextConstant.Count > 0)
				Array.Clear(m_Buckets, 0, m_Buckets.Length);

			m_NextConstant.Clear();
			m_Symbols = null;
		}

		RegisterProto Compile(RegisterCandidate c)
		{
			Clear();
			m_Nil = m_True = m_False = -1;
			m_Depth = 0;
			m_Breaks = m_Continues = -1;
			m_LoopScope = null;
			m_Symbols = c.Locals;
			m_Next = m_Max = m_Locals = m_Symbols.Length;
			m_Place = new Place(c.Begin);
			int first = m_Position = NumberOf(0);

			for (int k = 0; k < c.Parameters + (c.VarArgs >= 0 ? 1 : 0) + (c.IsChunk ? 1 : 0); k++)
				Declare(k);

			if (c.Env >= 0)
			{
				Emit(ROp.GetUpval, c.Env, 0, 0);
				Declare(c.Env);
			}

			if (c.VarArgTable != null)
			{
				Emit(ROp.VarArgTbl, c.VarArgTable.i_Index, c.VarArgs, 1, 1);
				Declare(c.VarArgTable.i_Index);
			}

			// The scopes stay open: a __close at the end still sees the locals, in a debugger.
			if (c.Body is CompositeStatement)
				Block(c.Body, false);
			else
				Statement(c.Body); // |x| x

			m_Place = new Place(c.End);
			m_Position = NumberOf(0);

			if (c.Closes)
				Emit(ROp.CloseFrom, 0, 0, 0);

			Mark(); // a debugger stops at 'end'
			Emit(ROp.Ret0, 0, 0, 0);

			// A chunk stands where its first statement does.
			for (int pc = 0; c.IsChunk && pc < m_Sources.Count && m_Bc.SourceAt(first) == null; pc++)
				first = m_Sources[pc] < 0 ? ~m_Sources[pc] : m_Sources[pc];

			RInstr[] code = m_Code.ToArray();

			return new RegisterProto()
			{
				Code = code,
				Run = code,
				Sources = m_Sources.ToArray(),
				K = m_K.ToArray(),
				Caches = m_Keys.Count > 0 ? new FieldCache[m_Keys.Count] : NoItems<FieldCache>.Array,
				Keys = m_Keys.ToArray(),
				Functions = m_Functions.Count == 0 ? null : m_Functions.ToArray(),
				Statements = m_Statements.ToArray(),
				Scopes = m_Scopes.ToArray(),
				Names = m_Names.ToArray(),
				Name = c.Name,
				NameSource = c.Name == null && !c.IsChunk ? first : -1,
				FirstSource = first,
				LastSource = m_Position,
				SymbolList = m_Bc.AddSymbolList(m_Symbols),
				Parameters = c.Parameters,
				Locals = m_Locals,
				FrameSize = m_Max,
				VarArgs = c.VarArgs,
				IsChunk = c.IsChunk,
			};
		}

		// ---- emission ----

		int Emit(ROp op, int a, int b, int c, int n = 0)
		{
			m_Code.Add(new RInstr() { Op = op, A = (short)a, B = (short)b, C = (short)c, N = (sbyte)n });
			m_Sources.Add(m_Position);

			if (m_Code.Count % CountInterval == 0)
				CountLoad(CountInterval, m_Code.Count + m_K.Count);

			return m_Code.Count - 1;
		}

		struct Place
		{
			public SourceRef Source;
			public int Number, Line, LineNumber; // of Source, and of the last line of it that somebody asked for; -1 before that

			public Place(SourceRef source)
			{
				Source = source;
				Number = LineNumber = -1;
				Line = 0;
			}
		}

		int NumberOf(int line)
		{
			if (line == 0 || m_Place.Source == null || m_Place.Source.FromLine == line)
				return m_Place.Number >= 0 ? m_Place.Number : m_Place.Number = m_Bc.AddPosition(m_Place.Source);

			if (m_Place.Line != line)
			{
				m_Place.Line = line;
				m_Place.LineNumber = m_Bc.AddPosition(m_Place.Source, line);
			}

			return m_Place.LineNumber;
		}

		// The line where an assignment ends, which its stores have in Lua.
		int StoreLine
		{
			get { return m_Place.Source.ToLine; }
		}

		int Emit(int line, ROp op, int a, int b, int c, int n = 0)
		{
			int position = m_Position;
			m_Position = NumberOf(line);
			int pc = Emit(op, a, b, c, n);
			m_Position = position;
			return pc;
		}

		// Of the last instruction: RegisterProto.IsFlagged.
		void Flag(bool flag)
		{
			if (flag)
				m_Sources[m_Sources.Count - 1] = ~m_Sources[m_Sources.Count - 1];
		}

		int Here
		{
			get { return m_Code.Count; }
		}

		// A jump says how many instructions it goes on or back, in 16 bits. When one of a function goes farther, the function is compiled
		// once more with m_Far: each jump is a short one over a JmpX then, which has 32 bits. While a jump waits for its target it has the
		// way back to the one before it in its list there, 0 for none.
		bool m_Far, m_TooFar;

		void SetJump(int jump, int distance)
		{
			m_TooFar |= distance != (short)distance;
			m_Code[jump].C = m_TooFar ? (short)0 : (short)distance; // the lists of jumps end, and the function is compiled again
		}

		int NextJump(int jump)
		{
			ref RInstr i = ref m_Code[jump];
			int back = i.Op == ROp.JmpX ? i.Wide : i.C;
			return back == 0 ? -1 : jump - back;
		}

		/// <summary>
		/// Emits a jump and puts it at the head of the list <paramref name="jumps"/>.
		/// </summary>
		void Jump(ref int jumps, ROp op, int a, int b, int n = 0)
		{
			if (!m_Far)
			{
				NearJump(ref jumps, op, a, b, n);
				return;
			}

			int exits = -1;

			if (op != ROp.Jmp)
				NearJump(ref exits, op, a, b, n);

			FarJump(ref jumps, exits);
		}

		void NearJump(ref int jumps, ROp op, int a, int b, int n = 0)
		{
			int jump = Emit(op, a, b, 0, n);

			if (jumps >= 0)
				SetJump(jump, jump - jumps);

			jumps = jump;
		}

		/// <summary>
		/// Emits a JmpX for the list <paramref name="jumps"/> that the jumps of <paramref name="exits"/> go to and what comes from above
		/// goes past; without exits everything goes there.
		/// </summary>
		void FarJump(ref int jumps, int exits)
		{
			int past = -1;

			if (exits >= 0)
			{
				NearJump(ref past, ROp.Jmp, 0, 0);
				Patch(exits, Here);
			}

			int jump = Emit(ROp.JmpX, 0, 0, 0);
			m_Code[jump].Wide = jumps >= 0 ? jump - jumps : 0;
			jumps = jump;
			Patch(past, Here);
		}

		/// <summary>
		/// Emits a jump back to <paramref name="target"/>.
		/// </summary>
		void JumpBack(ROp op, int a, int b, int target)
		{
			int jump = -1;
			Jump(ref jump, op, a, b);
			Patch(jump, target);
		}

		void Patch(int jumps, int target)
		{
			// A statement without code is marked here, and these jumps go past it. An instruction of its own tells a
			// debugger which way the function came.
			if (jumps >= 0 && target == Here && m_Statements.Count > 0 && m_Statements[m_Statements.Count - 1].Pc == Here)
			{
				Emit(ROp.Jmp, 0, 0, 0); // to the next one
				target = Here;
			}

			while (jumps >= 0)
			{
				int next = NextJump(jumps);

				if (m_Code[jumps].Op == ROp.JmpX)
					m_Code[jumps].Wide = target;
				else
					SetJump(jumps, target - jumps - 1);

				jumps = next;
			}
		}

		int Temporary(int count = 1)
		{
			int r = m_Next;
			m_Next += count;

			if (m_Next > m_Max)
				m_Max = m_Next;

			if (m_Next > MaxRegisters)
				throw new TooManyRegisters();

			return r;
		}

		int Constant(DynValue v)
		{
			switch (v.Type)
			{
				case DataType.Number:
					LuaValue number = v.IsInteger ? LuaValue.FromInteger(v.Integer) : LuaValue.FromNumber(v.Number);
					return FindConstant(ref number);
				case DataType.String:
					LuaValue text = LuaValue.FromString(v.String);
					return FindConstant(ref text);
				case DataType.Nil:
					return m_Nil >= 0 ? m_Nil : m_Nil = AddConstant(LuaValue.Nil);
				case DataType.Boolean:
					if (v.Boolean)
						return m_True >= 0 ? m_True : m_True = AddConstant(LuaValue.True);

					return m_False >= 0 ? m_False : m_False = AddConstant(LuaValue.False);
				default:
					throw new InternalErrorException("Unsupported constant {0}", v.Type);
			}
		}

		int AddConstant(LuaValue v)
		{
			m_K.Add(v);
			m_NextConstant.Add(-1);
			return m_K.Count - 1;
		}

		// A number by its bits: 0 and -0 are two, and a nan is found again.
		int FindConstant(ref LuaValue v)
		{
			int bucket = Bucket(ref v);

			for (int k = m_Buckets[bucket] - 1; k >= 0; k = m_NextConstant[k])
			{
				ref LuaValue other = ref m_K[k];

				if (other.Type == v.Type && other.Integer == v.Integer && string.Equals((string)other.Object, (string)v.Object))
					return k;
			}

			m_Bc.AddString(v.Object as string);
			int added = AddConstant(v);

			if (added >= m_Buckets.Length)
			{
				m_Buckets = new int[2 * m_Buckets.Length];

				for (int k = 0; k < added; k++)
					if (m_K[k].Type == DataType.String || m_K[k].Type == DataType.Number || m_K[k].Type == LuaValue.IntegerType)
						Link(k, Bucket(ref m_K[k]));

				bucket = Bucket(ref v);
			}

			Link(added, bucket);
			return added;
		}

		int Bucket(ref LuaValue v)
		{
			int hash = v.Type == DataType.String ? Interpreter.Table.StringHash((string)v.Object) : (int)(((ulong)v.Integer * Interpreter.Table.HashSeed) >> 32);
			return hash & (m_Buckets.Length - 1);
		}

		void Link(int constant, int bucket)
		{
			m_NextConstant[constant] = m_Buckets[bucket] - 1;
			m_Buckets[bucket] = constant + 1;
		}

		void Load(int register, DynValue v)
		{
			if (v.Type == DataType.Nil)
				Emit(ROp.LoadNil, register, 0, 0);
			else
				LoadConstant(register, Constant(v), v.Type == DataType.Number && !v.IsInteger);
		}

		void LoadConstant(int register, int constant, bool number)
		{
			if (constant <= short.MaxValue)
				Emit(number ? ROp.LoadN : ROp.LoadK, register, constant, 0);
			else
				m_Code[Emit(ROp.LoadKX, register, 0, 0)].Wide = constant;
		}

		void Move(int to, int from)
		{
			if (to != from)
				Emit(ROp.Move, to, from, 0);
		}

		// ---- expressions, by kind ----

		internal static Expression Unwrap(Expression e)
		{
			while (e is AdjustmentExpression)
				e = ((AdjustmentExpression)e).expression;

			return e;
		}

		static bool IsVarArgs(Expression e)
		{
			SymbolRefExpression s = e as SymbolRefExpression;
			return s != null && s.IsVarArgs;
		}

		/// <summary>
		/// Whether the last expression of a list gives all its values.
		/// </summary>
		internal static bool IsMulti(Expression e)
		{
			return e is FunctionCallExpression || IsVarArgs(e);
		}

		internal static SymbolRef LocalOf(Expression e)
		{
			SymbolRefExpression s = Unwrap(e) as SymbolRefExpression;
			return s != null && !s.IsVarArgs && s.m_Ref != null && s.m_Ref.i_Type == SymbolRefType.Local ? s.m_Ref : null;
		}

		/// <summary>
		/// Whether no script code can run when the expression is evaluated.
		/// </summary>
		internal static bool IsQuiet(Expression e)
		{
			e = Unwrap(e);
			SymbolRefExpression s = e as SymbolRefExpression;
			return e is LiteralExpression || (s != null && s.m_Ref != null && s.m_Ref.i_Type != SymbolRefType.Global);
		}

		/// <summary>
		/// An operand that is read after <paramref name="later"/> was evaluated. The stack code reads it before, so a
		/// local that a closure can change in between is copied.
		/// </summary>
		int OperandBefore(Expression e, Expression later, bool constants = true)
		{
			SymbolRef local = LocalOf(e);

			if (local != null && local.i_Captured && later != null && !IsQuiet(later))
				return Expr(e, Temporary());

			return constants ? Operand(e) : Expr(e, -1);
		}

		/// <summary>
		/// A constant (~k) for a literal, otherwise a register.
		/// </summary>
		int Operand(Expression e)
		{
			LiteralExpression literal = e as LiteralExpression;
			return literal != null ? Operand(Constant(literal.Value)) : Expr(e, -1);
		}

		int Operand(int constant)
		{
			if (constant <= short.MaxValue)
				return ~constant;

			int register = Temporary();
			LoadConstant(register, constant, false);
			return register;
		}

		/// <summary>
		/// The number of the constant for an instruction that takes a number only as one, or -1 for any other operand: a function can have
		/// more constants than an instruction has room for.
		/// </summary>
		int NumberOperand(Expression e, bool integers)
		{
			if (!(integers ? IsNumeral(e) : IsNumber(e)))
				return -1;

			int constant = Constant(((LiteralExpression)e).Value);
			return constant <= short.MaxValue ? constant : -1;
		}

		static bool IsNumber(Expression e)
		{
			double number;
			return LiteralExpression.IsNumber(e, out number);
		}

		static DynValue ConstantKey(IndexExpression e)
		{
			LiteralExpression literal = e.m_IndexExp as LiteralExpression;
			return literal != null ? literal.Value : null;
		}

		internal static string FieldName(IndexExpression e)
		{
			return e.m_Name ?? ConstantKey(e).String;
		}

		void Closure(FunctionDefinitionExpression e, int register, string name = null)
		{
			m_Functions.Add(new RFunction() { Address = m_FirstAddress + m_Candidates.Count, Upvalues = e.Upvalues() });
			m_Candidates.Add(e.Candidate(name));

			if (m_Bc.Hot != null)
				m_Bc.Hot.Compiled(e, m_Functions[m_Functions.Count - 1].Address);

			Place place = m_Place;
			m_Place = new Place(e.m_Begin);
			m_Code[Emit(0, ROp.Closure, register, 0, 0)].Wide = m_Functions.Count - 1;
			m_Place = place;
		}

		int Cache(string name)
		{
			m_Bc.AddKey(name);
			m_Keys.Add(name);
			return m_Keys.Count - 1;
		}

		// An instruction has 16 bits for the number of its cache. A function with more accesses to fields has the others without one.
		bool HasCaches
		{
			get { return m_Keys.Count <= short.MaxValue; }
		}

		void GetField(int line, int to, int table, string name, bool brackets = false)
		{
			if (HasCaches)
			{
				Emit(line, ROp.GetField, to, table, Cache(name));
				Flag(brackets);
				return;
			}

			int save = m_Next;
			m_Next = Math.Max(m_Next, table + 1); // the caller may have given back the register of the table
			Emit(line, m_Lua55 ? ROp.GetTableI : ROp.GetTable, to, table, Operand(Constant(DynValue.NewString(name))));
			Flag(!brackets);
			m_Next = save;
		}

		void SetField(int line, int table, string name, int source, bool brackets = false)
		{
			if (HasCaches)
			{
				Emit(line, ROp.SetField, table, Cache(name), source);
				Flag(brackets);
				return;
			}

			int save = m_Next;
			Emit(line, m_Lua55 ? ROp.SetTableI : ROp.SetTable, table, Operand(Constant(DynValue.NewString(name))), source);
			Flag(!brackets);
			m_Next = save;
		}

		/// <summary>
		/// The register of a global's _ENV when that is a local, or when it has no instruction of its own.
		/// </summary>
		int EnvOf(SymbolRef global)
		{
			if (global.i_Env.i_Type != SymbolRefType.Upvalue)
				return global.i_Env.i_Index;

			int env = Temporary();
			Emit(ROp.GetUpval, env, global.i_Env.i_Index, 0);
			return env;
		}

		internal static bool IsFieldName(IndexExpression e)
		{
			return e.m_Name != null || (ConstantKey(e) != null && ConstantKey(e).Type == DataType.String);
		}

		// ---- statements ----

		void Enter()
		{
			// The parser left some stack when it was as deep; to look at every level would take longer than most functions do.
			if (++m_Depth > MaxDepth || (m_Depth > 100 && !Processor.HasStackLeft(m_Depth / 2)))
				throw new SyntaxErrorException(m_Bc.Script, m_Bc.SourceAt(m_Position), "chunk has too many syntax levels");
		}

		void Block(Statement s, bool endScopes = true)
		{
			Enter();
			int scopes = m_Scopes.Count;

			foreach (Statement x in ((CompositeStatement)s).m_Statements)
				Statement(x);

			if (endScopes)
				EndScopes(scopes);

			m_Depth--;
		}

		/// <summary>
		/// From here on names and the debugger find the local.
		/// </summary>
		void Declare(int local, int written = -1)
		{
			m_Scopes.Add(new RScope() { Local = local, From = Here, To = int.MaxValue, Written = written >= 0 ? written : Here, FromStatement = m_Statements.Count - 1 });
		}

		/// <summary>
		/// The instruction after the first one from <paramref name="start"/> on that writes the register. It can have parts of a
		/// value from there on: a table that is filled, an operand.
		/// </summary>
		int FirstWrite(int start, int register)
		{
			for (int pc = start; pc < Here; pc++)
			{
				RInstr i = m_Code[pc];
				int from = i.Op == ROp.Call ? i.B : i.A;

				if (register >= from && register < Processor.ResultEnd(ref i, 0))
					return pc + 1;
			}

			return Here;
		}

		/// <summary>
		/// Where a jump forward ends: the locals that it went over have no value on that way, and no code from here on can name
		/// them. A debugger that comes here showed what was in their registers.
		/// </summary>
		void EndSkipped(int jump)
		{
			int first = m_Scopes.Count;

			while (first > 0 && m_Scopes[first - 1].From > jump)
				first--;

			EndScopes(first);
		}

		void EndScopes(int first)
		{
			for (int k = first; k < m_Scopes.Count; k++)
			{
				ref RScope s = ref m_Scopes[k];

				if (s.To == int.MaxValue)
				{
					s.To = Here;
					s.ToStatement = m_Statements.Count - 1;
				}
			}
		}

		/// <summary>
		/// A statement starts here: a debugger can stop, with the locals that are in scope.
		/// </summary>
		void Mark()
		{
			m_Position = NumberOf(0);
			Temporary(0); // the locals alone can be too many
			m_Statements.Add(new RStatement() { Pc = Here, Source = m_Position, Temporaries = m_Next - m_Locals });
		}

		void Statement(Statement s)
		{
			if (s is EmptyStatement || (s is GlobalStatement && s.Place == null))
				return;

			Place outer = m_Place;

			if (s.Place != null)
				m_Place = new Place(s.Place);

			if (!(s is LabelStatement))
				Mark();

			int save = m_Next;

			if (s is AssignmentStatement)
			{
				AssignmentStatement assignment = (AssignmentStatement)s;
				int start = Here;
				Assignment(assignment);

				if (assignment.m_IsLocal && ((SymbolRefExpression)assignment.m_LValues[0]).m_Ref.i_Type == SymbolRefType.Local)
				{
					int toClose = -1; // of all the variables one can have <close>

					foreach (IVariable v in assignment.m_LValues)
					{
						int local = ((SymbolRefExpression)v).m_Ref.i_Index;
						Declare(local, FirstWrite(start, local));

						if (((SymbolRefExpression)v).ToClose)
							toClose = local;
					}

					if (toClose >= 0)
						Emit(ROp.ToClose, toClose, 2 * toClose + 1, 0);
				}
			}
			else if (s is FunctionCallStatement)
				Call(((FunctionCallStatement)s).m_FunctionCallExpression, 0, 0);
			else if (s is IfStatement)
				If((IfStatement)s);
			else if (s is ReturnStatement)
				Return((ReturnStatement)s);
			else if (s is ForLoopStatement)
				NumericFor((ForLoopStatement)s);
			else if (s is ForEachLoopStatement)
				GenericFor((ForEachLoopStatement)s);
			else if (s is WhileStatement)
				While((WhileStatement)s);
			else if (s is RepeatStatement)
				Repeat((RepeatStatement)s);
			else if (s is ScopeBlockStatement)
			{
				ScopeBlockStatement block = (ScopeBlockStatement)s;
				m_Place = outer;
				BlockAndClose(block.m_Block, block.m_StackFrame, block.m_End);
			}
			else if (s is GlobalStatement)
				Global((GlobalStatement)s);
			else if (s is FunctionDefinitionStatement)
				Function((FunctionDefinitionStatement)s);
			else if (s is BreakStatement)
			{
				if (m_LoopScope.HasToBeClosed)
					CloseFrom(2 * m_LoopScope.From + 1);

				Jump(ref m_Breaks, ROp.Jmp, 0, 0);
			}
			else if (s is ContinueStatement)
				Jump(ref m_Continues, ROp.Jmp, 0, 0);
			else if (s is GotoStatement)
				Goto((GotoStatement)s);
			else if (s is LabelStatement)
				Label((LabelStatement)s);
			else
				throw new InternalErrorException("Unsupported statement {0}", s);

			m_Next = save;
			m_Place = outer;
		}

		void Assignment(AssignmentStatement s)
		{
			IVariable[] targets = s.m_LValues;
			Expression[] values = s.m_RValues;

			if (s.m_CompoundOperator.HasValue)
			{
				CompoundAssignment(s, s.m_CompoundOperator.Text);
				return;
			}

			if (s.m_IsLocal && ((SymbolRefExpression)targets[0]).m_Ref.i_Type == SymbolRefType.Local) // else it is a variable of HotSource
			{
				// The new locals are in consecutive slots and no value can see them.
				int first = ((SymbolRefExpression)targets[0]).m_Ref.i_Index;
				bool consecutive = true;

				for (int k = 1; k < targets.Length; k++)
					consecutive &= ((SymbolRefExpression)targets[k]).m_Ref.i_Index == first + k;

				if (consecutive)
				{
					for (int k = 0; k < values.Length; k++)
					{
						if (k >= targets.Length)
							Discard(values[k]);
						else if (k == values.Length - 1 && k < targets.Length - 1 && IsMulti(values[k]))
						{
							Multi(values[k], first + k, targets.Length - k);
							return;
						}
						else
							Expr(values[k], first + k, true);
					}

					for (int k = values.Length; k < targets.Length; k++)
						Emit(ROp.LoadNil, first + k, 0, 0);

					return;
				}
			}

			if (targets.Length == 1 && values.Length == 1)
			{
				SymbolRefExpression target = targets[0] as SymbolRefExpression;

				if (target != null)
				{
					if (target.m_Ref.i_Type == SymbolRefType.Local)
						Expr(values[0], target.m_Ref.i_Index);
					else
						Store(target.m_Ref, Operand(values[0]), StoreLine);

					return;
				}

				IndexExpression e = (IndexExpression)targets[0];

				if (e.ComesBefore(values, m_Lua55))
				{
					TargetFirst(e, values);
					return;
				}

				SymbolRef value = LocalOf(values[0]);
				int single = value != null && value.i_Captured && !(IsQuiet(e.m_BaseExp) && (IsFieldName(e) || IsQuiet(e.m_IndexExp)))
					? Expr(values[0], Temporary()) : Operand(values[0]);
				int k0 = 0;
				int t0 = Table(e, ref k0, false, StoreLine);
				Store(e, t0, k0, single);
				return;
			}

			// t.x = a, b: the values, then the target.
			if (targets.Length == 1 && targets[0] is IndexExpression)
			{
				if (((IndexExpression)targets[0]).ComesBefore(values, m_Lua55))
				{
					TargetFirst((IndexExpression)targets[0], values);
					return;
				}

				int source = Expr(values[0], Temporary());

				for (int k = 1; k < values.Length; k++)
					Discard(values[k]);

				int key = 0;
				int table = Table((IndexExpression)targets[0], ref key, false, StoreLine);
				Store((IndexExpression)targets[0], table, key, source);
				return;
			}

			// a, b = f() with consecutive locals: the call has read all it needs when it stores its results.
			if (values.Length == 1 && IsMulti(values[0]))
			{
				SymbolRef first = LocalOf(targets[0] as Expression);
				bool consecutive = first != null;

				for (int k = 1; consecutive && k < targets.Length; k++)
				{
					SymbolRef local = LocalOf(targets[k] as Expression);
					consecutive = local != null && local.i_Index == first.i_Index + k;
				}

				if (consecutive)
				{
					Multi(values[0], first.i_Index, targets.Length);
					return;
				}
			}

			// The tables and keys of the targets, the values, then the stores from the last target to the first.
			int[] tables = new int[targets.Length];
			int[] keys = new int[targets.Length];

			for (int k = 0; k < targets.Length; k++)
			{
				if (targets[k] is IndexExpression)
					tables[k] = Table((IndexExpression)targets[k], ref keys[k], true, StoreLine);
			}

			int from = Temporary(targets.Length);

			for (int k = 0; k < values.Length; k++)
			{
				if (k >= targets.Length)
					Discard(values[k]);
				else if (k == values.Length - 1 && k < targets.Length - 1 && IsMulti(values[k]))
					Multi(values[k], from + k, targets.Length - k);
				else
					Expr(values[k], from + k);
			}

			if (values.Length < targets.Length && !IsMulti(values[values.Length - 1]))
				for (int k = values.Length; k < targets.Length; k++)
					Emit(ROp.LoadNil, from + k, 0, 0);

			for (int k = targets.Length - 1; k >= 0; k--)
			{
				if (targets[k] is IndexExpression)
					Store((IndexExpression)targets[k], tables[k], keys[k], from + k, true);
				else
					Store(((SymbolRefExpression)targets[k]).m_Ref, from + k, StoreLine);
			}
		}

		/// <summary>
		/// One target whose table or key the values can change (<see cref="IndexExpression.ComesBefore"/>).
		/// </summary>
		void TargetFirst(IndexExpression e, Expression[] values)
		{
			bool tableLate = e.IsTableLate(m_Lua55), keyLate = e.IsKeyLate;
			int table = tableLate ? 0 : Expr(e.m_BaseExp, -1);
			int key = keyLate ? 0 : Expr(e.m_IndexExp, -1);
			int value = values.Length == 1 ? Operand(values[0]) : Expr(values[0], Temporary());

			for (int k = 1; k < values.Length; k++)
				Discard(values[k]);

			if (tableLate)
				table = Expr(e.m_BaseExp, -1);

			if (keyLate && !IsFieldName(e))
				key = Operand(e.m_IndexExp);

			if (IsFieldName(e))
				SetField(StoreLine, table, FieldName(e), value, e.m_Name == null);
			else
				Emit(StoreLine, m_Lua55 ? ROp.SetTableI : ROp.SetTable, table, key, value);
		}

		void CompoundAssignment(AssignmentStatement s, string name)
		{
			// In the order of ROp; -1 is '..='.
			// A Lua 5.5 script has the operators of its own.
			int op = name == "..=" ? -1 : Array.IndexOf(new[] { "+=", "-=", "*=", "/=", "%=", "^=", "//=" }, name);
			Expression value = s.m_RValues[0];
			SymbolRefExpression symbol = s.m_LValues[0] as SymbolRefExpression;

			if (symbol != null)
			{
				bool local = symbol.m_Ref.i_Type == SymbolRefType.Local;
				int result;

				if (local && op >= 0)
				{
					// Read after the value, as in the stack code.
					result = symbol.m_Ref.i_Index;
					Operator(s.m_CompoundOperator.FromLine, op, result, result, value);
					return;
				}

				int before = local ? OperandBefore(symbol, value, false) : Symbol(symbol.m_Ref, Temporary(), 0);
				result = local ? symbol.m_Ref.i_Index : Temporary();
				Operator(s.m_CompoundOperator.FromLine, op, result, before, value);

				if (!local)
					Store(symbol.m_Ref, result, StoreLine);

				return;
			}

			// Locals are read again for the store.
			IndexExpression e = (IndexExpression)s.m_LValues[0];
			bool again = SymbolRefExpression.IsLocal(e.m_BaseExp) && (IsFieldName(e) || ConstantKey(e) != null || SymbolRefExpression.IsLocal(e.m_IndexExp));
			int key = 0;
			int table = Table(e, ref key, !again, StoreLine);
			int element = Temporary();

			if (IsFieldName(e))
				GetField(e.m_Line, element, table, FieldName(e), e.m_Name == null);
			else
			{
				Emit(e.m_Line, HasOpenKey(e) ? ROp.GetTableM : m_Lua55 ? ROp.GetTableI : ROp.GetTable, element, table, key, HasOpenKey(e) ? 1 : 0);
				Flag(e.m_IndexExp is ExprListExpression);
			}

			Operator(s.m_CompoundOperator.FromLine, op, element, element, value);
			Store(e, table, key, element, !again);
		}

		/// <summary>
		/// R(result) = R(left) op value.
		/// </summary>
		void Operator(int line, int op, int result, int left, Expression value)
		{
			if (m_Lua55 && op >= 0)
			{
				int number = op == 5 ? -1 : NumberOperand(value, true);
				Arithmetic55(line, op == 5 ? -1 : op == 6 ? 5 : op, result, left, number, number >= 0 ? -1 : Expr(value, Temporary()));
				return;
			}

			int constant = op >= 0 ? NumberOperand(value, false) : -1;
			int right = op < 0 ? Operand(value) : constant >= 0 ? constant : Expr(value, -1);
			Emit(line, op < 0 ? ROp.Concat : (ROp)((int)(constant >= 0 ? ROp.AddRK : ROp.AddRR) + op), result, left, right);
		}

		void Discard(Expression e)
		{
			int save = m_Next;

			if (e is FunctionCallExpression)
				Call((FunctionCallExpression)e, 0, 0);
			else
				Expr(e, -1);

			m_Next = save;
		}

		/// <summary>
		/// The registers of the table and the key of an assignment. With <paramref name="copy"/> they are no locals:
		/// the assignment has other targets.
		/// </summary>
		int Table(IndexExpression e, ref int key, bool copy, int line)
		{
			int table = copy ? Expr(e.m_BaseExp, Temporary()) : OperandBefore(e.m_BaseExp, e.m_IndexExp, false);

			if (HasOpenKey(e))
			{
				int packed = copy ? Temporary() : 0;
				int save = m_Next;
				key = OpenKey(e.m_IndexExp, line);

				// The other targets and the values need registers, so all the values of the key become one.
				if (copy)
				{
					Emit(line, ROp.Pack, packed, key, 0);
					key = packed;
					m_Next = save;
				}
			}
			else if (!IsFieldName(e))
				key = copy && LocalOf(e.m_IndexExp) != null ? Expr(e.m_IndexExp, Temporary()) : Operand(e.m_IndexExp);

			return table;
		}

		/// <summary>
		/// t[f()] and t[a, b]: a userdata gets all the values.
		/// </summary>
		static bool HasOpenKey(IndexExpression e)
		{
			return IsMulti(e.m_IndexExp) || e.m_IndexExp is ExprListExpression;
		}

		int OpenKey(Expression e, int line)
		{
			if (IsMulti(e))
				return Multi(e, -1, Open);

			int first = m_Next;
			AllOpen(line, first, List(((ExprListExpression)e).Expressions));
			return first;
		}

		/// <summary>
		/// The values from <paramref name="first"/> on, <paramref name="count"/> of them as <see cref="List"/> counts, are the open values
		/// of the next instruction.
		/// </summary>
		void AllOpen(int line, int first, int count)
		{
			Emit(line, ROp.Open, first, count < 0 ? -1 - count : count, 0, count < 0 ? 1 : 0);
		}

		void Store(IndexExpression e, int table, int key, int source, bool copy = false)
		{
			if (IsFieldName(e))
				SetField(StoreLine, table, FieldName(e), source, e.m_Name == null);
			else
			{
				Emit(StoreLine, HasOpenKey(e) ? ROp.SetTableM : m_Lua55 ? ROp.SetTableI : ROp.SetTable, table, key, source, copy && HasOpenKey(e) ? 1 : 0);
				Flag(e.m_IndexExp is ExprListExpression);
			}
		}

		void Store(SymbolRef symbol, int source, int line)
		{
			switch (symbol.i_Type)
			{
				case SymbolRefType.Local:
					Move(symbol.i_Index, source);
					break;
				case SymbolRefType.Upvalue:
					Emit(ROp.SetUpval, source, symbol.i_Index, 0);
					break;
				default:
					if (symbol.i_Env.i_Type == SymbolRefType.Upvalue && HasCaches)
					{
						Emit(line, ROp.SetTabUp, symbol.i_Env.i_Index, Cache(symbol.i_Name), source);
						Flag(true);
					}
					else
					{
						int save = m_Next;
						SetField(line, EnvOf(symbol), symbol.i_Name, source, true);
						m_Next = save;
					}
					break;
			}
		}

		void Function(FunctionDefinitionStatement s)
		{
			if (s.m_Local && s.m_FuncSymbol.i_Type == SymbolRefType.Local)
			{
				// The function can capture its own variable, which has a value already for the closure to share.
				Emit(ROp.LoadNil, s.m_FuncSymbol.i_Index, 0, 0);
				Declare(s.m_FuncSymbol.i_Index);
				Closure(s.m_FuncDef, s.m_FuncSymbol.i_Index, s.m_FriendlyName);
				return;
			}

			int f = Temporary();
			Closure(s.m_FuncDef, f, s.m_FriendlyName);
			m_Place = new Place(s.m_FuncDef.m_Begin);

			if (s.m_MethodName == null)
			{
				Store(s.m_FuncSymbol, f, 0);
				return;
			}

			int table = Symbol(s.m_FuncSymbol, -1, 0);

			foreach (string accessor in s.m_TableAccessors)
			{
				int next = table < m_Locals ? Temporary() : table;
				GetField(0, next, table, accessor);
				table = next;
			}

			SetField(0, table, s.m_MethodName, f);
		}

		void If(IfStatement s)
		{
			int ends = -1;

			for (int k = 0; k < s.m_IfCount; k++)
			{
				int otherwise = -1;

				if (k > 0)
				{
					m_Place = new Place(s.m_Ifs[k].Source);
					Mark(); // a debugger stops at 'elseif'
				}

				Condition(s.m_Ifs[k].Exp, false, ref otherwise);
				BlockAndClose(s.m_Ifs[k].Block, s.m_Ifs[k].StackFrame, s.m_End);

				if (k < s.m_IfCount - 1 || s.m_Else != null)
					Jump(ref ends, ROp.Jmp, 0, 0);

				Patch(otherwise, Here);
			}

			if (s.m_Else != null)
			{
				m_Place = new Place(s.m_Else.Source);
				BlockAndClose(s.m_Else.Block, s.m_Else.StackFrame, s.m_End);
			}

			Patch(ends, Here);
		}

		void BlockAndClose(Statement s, RuntimeScopeBlock scope, SourceRef end)
		{
			int scopes = m_Scopes.Count;
			Block(s, false);
			m_Place = new Place(end);
			CloseBlock(scope); // the __close still sees the locals, in a debugger
			EndScopes(scopes);
		}

		/// <summary>
		/// The locals with &lt;close&gt; of a block that ends (ByteCode.Emit_CloseBlock).
		/// </summary>
		void CloseBlock(RuntimeScopeBlock scope)
		{
			if (scope != null && scope.HasToBeClosed)
				Emit(0, ROp.CloseFrom, 2 * scope.From + 1, 0, 0);
		}

		void CloseFrom(int key)
		{
			Emit(ROp.CloseFrom, key, 0, 0);
		}

		bool Captures(RuntimeScopeBlock scope, int from)
		{
			for (int k = from; k <= scope.ToInclusive; k++)
				if (m_Symbols[k].i_Captured)
					return true;

			return false;
		}

		/// <summary>
		/// The end of an iteration, and of a loop: closures keep the values of the locals. The slots of a block are
		/// not used again before the innermost loop around it starts again, so other blocks need no Close.
		/// </summary>
		void Close(RuntimeScopeBlock scope)
		{
			CloseBlock(scope);

			if (Captures(scope, scope.From))
				Emit(ROp.Close, scope.From, 0, 0);
		}

		struct LoopJumps
		{
			public int Breaks, Continues;
			public RuntimeScopeBlock Scope;
		}

		RuntimeScopeBlock m_LoopScope; // of the innermost loop

		LoopJumps EnterLoop(RuntimeScopeBlock scope)
		{
			LoopJumps save = new LoopJumps() { Breaks = m_Breaks, Continues = m_Continues, Scope = m_LoopScope };
			m_LoopScope = scope;
			m_Breaks = m_Continues = -1;
			return save;
		}

		/// <summary>
		/// The end of an iteration, where 'continue' goes. A debugger stops there, and the locals of the body still have
		/// their values, but for those that a jump there went over: their scopes end after the jump back.
		/// </summary>
		void EndIteration(SourceRef end)
		{
			for (int jump = m_Continues; jump >= 0; jump = NextJump(jump))
				EndSkipped(jump);

			Patch(m_Continues, Here);
			m_Place = new Place(end);
			Mark();
		}

		void LeaveLoop(LoopJumps save, RuntimeScopeBlock scope)
		{
			if (m_Breaks >= 0)
			{
				Patch(m_Breaks, Here);

				if (Captures(scope, scope.From))
					Emit(ROp.Close, scope.From, 0, 0);
			}

			m_LoopScope = save.Scope;
			m_Breaks = save.Breaks;
			m_Continues = save.Continues;
		}

		void While(WhileStatement s)
		{
			int start = Here;
			int end = -1;
			Condition(s.m_Condition, false, ref end);

			LoopJumps save = EnterLoop(s.m_StackFrame);
			int scopes = m_Scopes.Count;
			Block(s.m_Block, false);

			EndIteration(s.m_End);
			Close(s.m_StackFrame);
			JumpBack(ROp.Jmp, 0, 0, start);
			EndScopes(scopes);
			LeaveLoop(save, s.m_StackFrame);
			Patch(end, Here);
		}

		void Repeat(RepeatStatement s)
		{
			int start = Here;
			LoopJumps save = EnterLoop(s.m_StackFrame);

			// The loop comes back to where it began. A debugger that attaches there is in the body, not before the loop.
			while (m_Statements.Count > 0 && m_Statements[m_Statements.Count - 1].Pc == start)
				m_Statements.RemoveLast();

			// The condition sees the locals of the block.
			int scopes = m_Scopes.Count;
			Block(s.m_Block, false);
			EndIteration(s.m_Until);

			if (s.m_StackFrame.HasToBeClosed || Captures(s.m_StackFrame, s.m_StackFrame.From))
			{
				int condition = Expr(s.m_Condition, Temporary());
				Close(s.m_StackFrame);
				JumpBack(ROp.JmpIfNot, condition, 0, start);
			}
			else
			{
				int again = -1;
				Condition(s.m_Condition, false, ref again);
				Patch(again, start);
			}

			EndScopes(scopes);
			LeaveLoop(save, s.m_StackFrame);
		}

		void NumericFor(ForLoopStatement s)
		{
			// limit, step, counter, as the stack code has them.
			int b = Temporary(3);

			if (m_Lua55)
			{
				Expr(s.m_Start, b);
				Expr(s.m_End, b + 1);
				Expr(s.m_Step, b + 2);
			}
			else if (s.m_EvaluateAsWritten)
			{
				Expr(s.m_Start, b + 2);
				Expr(s.m_End, b);
				Expr(s.m_Step, b + 1);
				ToNumber(s.m_Start, b + 2, 1);
				ToNumber(s.m_End, b, 3);
				ToNumber(s.m_Step, b + 1, 2);
			}
			else
			{
				Expr(s.m_End, b);
				ToNumber(s.m_End, b, 3);
				Expr(s.m_Step, b + 1);
				ToNumber(s.m_Step, b + 1, 2);
				Expr(s.m_Start, b + 2);
				ToNumber(s.m_Start, b + 2, 1);
			}

			int end = -1, prepare = Here;
			Jump(ref end, m_Lua55 ? ROp.ForPrepI : ROp.ForPrep, b, s.m_VarName.i_Index);
			int body = Here;
			LoopJumps save = EnterLoop(s.m_StackFrame);
			int scopes = m_Scopes.Count;
			Declare(s.m_VarName.i_Index, prepare + 1);
			Block(s.m_InnerBlock, false);

			EndIteration(s.m_RefEnd);
			Close(s.m_StackFrame);
			JumpBack(m_Lua55 ? ROp.ForLoopI : ROp.ForLoop, b, s.m_VarName.i_Index, body);
			EndScopes(scopes);
			LeaveLoop(save, s.m_StackFrame);
			Patch(end, Here);
		}

		void ToNumber(Expression e, int register, int stage)
		{
			if (!IsNumber(e))
				Emit(ROp.ForNum, register, stage, 0);
		}

		void GenericFor(ForEachLoopStatement s)
		{
			int variables = s.m_Names.Length;
			int first = s.m_Names[0].i_Index;

			int state = Temporary(6);
			Expression[] values = s.m_RValues;
			// Lua 5.5: and a value to close, the fourth one, or what __iter gives.
			bool closes = m_Lua55 && (s.m_Generalized || values.Length == 1 || values.Length > 3 || (values.Length == 2 && IsMulti(values[1])));
			int wanted = closes ? 4 : 3;

			for (int k = 0; k < values.Length; k++)
			{
				if (k >= wanted)
					Discard(values[k]);
				else if (k == values.Length - 1 && k < wanted - 1 && IsMulti(values[k]))
					Multi(values[k], state + k, wanted - k);
				else
					Expr(values[k], state + k);
			}

			if (!IsMulti(values[values.Length - 1]))
				for (int k = values.Length; k < wanted; k++)
					Emit(ROp.LoadNil, state + k, 0, 0);

			int closeKey = 2 * s.m_StackFrame.From;

			if (closes)
				Emit(0, ROp.ToClose, state + 3, closeKey, 0);

			Emit(0, ROp.ForEachPrep, state, m_Lua55 && s.m_Generalized ? closeKey : 0, 0, s.m_Generalized ? 1 : 0);

			int start = Here;
			int end = -1;

			// A debugger stops at 'for' in each round. Stack code has the three values of the loop there and nothing else.
			m_Next = state + 3;
			Mark();
			m_Next = state + 6;
			// The three instructions have to lie side by side.
			NearJump(ref end, ROp.ForEach, state, first, Math.Min(variables, RInstr.ManyVariables));
			Emit(s.m_Line, ROp.IterCall, state + 3, first, variables, 2);
			NearJump(ref end, ROp.IterTest, state, first);

			if (m_Far)
			{
				int exits = end;
				end = -1;
				FarJump(ref end, exits);
			}

			m_Next = state + 3;
			LoopJumps save = EnterLoop(s.m_StackFrame);
			int scopes = m_Scopes.Count;

			// The IterCall writes them, and the IterTest reads the first.
			foreach (SymbolRef name in s.m_Names)
				Declare(name.i_Index, start + 2);

			Block(s.m_Block, false);

			EndIteration(s.m_RefEnd);
			Close(s.m_StackFrame);
			JumpBack(ROp.Jmp, 0, 0, start);
			EndScopes(scopes);
			LeaveLoop(save, s.m_StackFrame);
			Patch(end, Here);

			// Lua 5.5: the closing value, and after a break what the body left to close.
			if (m_Lua55)
				CloseFrom(2 * s.m_StackFrame.From);
		}

		void Goto(GotoStatement s)
		{
			if (s.Closes)
				CloseFrom(s.m_CloseFromKey);

			if (s.RegisterLabel >= 0)
			{
				JumpBack(ROp.Jmp, 0, 0, s.RegisterLabel);
			}
			else
			{
				s.RegisterJump = -1;
				Jump(ref s.RegisterJump, ROp.Jmp, 0, 0);
			}
		}

		void Label(LabelStatement s)
		{
			// A goto lands on the label, past a statement without code before it (see Patch).
			if (m_Statements.Count > 0 && m_Statements[m_Statements.Count - 1].Pc == Here)
				Emit(ROp.Jmp, 0, 0, 0); // to the next one

			foreach (GotoStatement jump in s.m_Gotos)
			{
				if (jump.RegisterJump >= 0)
				{
					EndSkipped(jump.RegisterJump);
					Patch(jump.RegisterJump, Here);
				}
			}

			Mark();
			bool jumpedBackTo = false;

			foreach (GotoStatement jump in s.m_Gotos)
			{
				if (jump.RegisterJump < 0)
				{
					jump.RegisterLabel = Here;
					jumpedBackTo = true;
				}
			}

			// The locals of the block after the label start again, so a closure that captured one keeps it (lparser.c, movegotosout: a
			// pending close at the label's level).
			int from = s.m_StackFrame.From + s.DefinedVarsCount;

			if (jumpedBackTo && Captures(s.m_StackFrame, from))
				Emit(ROp.Close, from, 0, 0);
		}

		/// <summary>
		/// A return where a value waits to be closed: the results are there before the closing, so f() is no tail call.
		/// </summary>
		void ReturnAndClose(ReturnStatement s)
		{
			ExprListExpression list = s.m_Expression as ExprListExpression;
			int first = m_Next;
			int count = s.m_Expression == null ? 0 : List(list == null ? new Expression[] { s.m_Expression } : list.Expressions);
			CloseFrom(0);
			Emit(count == 0 ? ROp.Ret0 : ROp.RetN, first, 0, count);
		}

		/// <summary>
		/// global x, y = 1, 2: the names have to be nil. The last name is checked and set first.
		/// </summary>
		void Global(GlobalStatement s)
		{
			if (s.m_Function != null)
			{
				CheckGlobal(s, 0);
				Function(s.m_Function);
				return;
			}

			if (s.m_Values == null)
				return;

			int count = s.m_Names.Count;
			int from = Temporary(count);

			for (int k = 0; k < s.m_Values.Length; k++)
			{
				if (k >= count)
					Discard(s.m_Values[k]);
				else if (k == s.m_Values.Length - 1 && k < count - 1 && IsMulti(s.m_Values[k]))
					Multi(s.m_Values[k], from + k, count - k);
				else
					Expr(s.m_Values[k], from + k);
			}

			if (!IsMulti(s.m_Values[s.m_Values.Length - 1]))
				for (int k = s.m_Values.Length; k < count; k++)
					Emit(ROp.LoadNil, from + k, 0, 0);

			for (int k = count - 1; k >= 0; k--)
			{
				CheckGlobal(s, k);
				Store(s.m_Names[k], from + k, 0);
			}
		}

		void CheckGlobal(GlobalStatement s, int name)
		{
			int save = m_Next;
			int value = Symbol(s.m_Names[name], Temporary(), 0);
			Emit(0, ROp.GlobalDef, value, Operand(Constant(DynValue.NewString(s.m_Names[name].i_Name))), 0);
			m_Next = save;
		}

		void Return(ReturnStatement s)
		{
			if (s.m_Closes)
			{
				ReturnAndClose(s);
				return;
			}

			if (s.m_Expression == null)
			{
				Emit(0, ROp.Ret0, 0, 0, 0);
				return;
			}

			ExprListExpression list = s.m_Expression as ExprListExpression;

			if (list == null || list.Expressions.Length == 1)
			{
				Expression e = list == null ? s.m_Expression : list.Expressions[0];

				if (e is FunctionCallExpression)
					Call((FunctionCallExpression)e, 0, 0, ROp.CallT);
				else if (IsVarArgs(e))
					Emit(0, ROp.RetN, Multi(e, -1, Open), 0, -1);
				else
					Emit(0, ROp.Ret1, Operand(e), 0, 0);

				return;
			}

			int first = m_Next;
			Emit(0, ROp.RetN, first, 0, List(list.Expressions));
		}

		/// <summary>
		/// Compiles a list into consecutive new registers and returns its count, as the instructions have it.
		/// </summary>
		int List(Expression[] list, bool arguments = false)
		{
			for (int k = 0; k < list.Length; k++)
			{
				if (k == list.Length - 1 && IsMulti(list[k]))
				{
					if (arguments && IsVarArgs(list[k]) && !((SymbolRefExpression)list[k]).m_FromVarArgTable)
						Emit(ROp.LastArgs, Temporary(), ((SymbolRefExpression)list[k]).m_Ref.i_Index, 0);
					else
						Multi(list[k], -1, Open);

					return -1 - k;
				}

				Expr(list[k], Temporary());
			}

			return list.Length;
		}

		// ---- conditions ----

		/// <summary>
		/// Jumps when the truth of e is <paramref name="jumpIf"/>, else goes on.
		/// </summary>
		void Condition(Expression e, bool jumpIf, ref int jumps)
		{
			Enter();
			int save = m_Next;
			e = Unwrap(e);
			UnaryOperatorExpression u = e as UnaryOperatorExpression;
			BinaryOperatorExpression b = e as BinaryOperatorExpression;
			LiteralExpression literal = e as LiteralExpression;
			Shorten(e);

			if (ReferenceEquals(e, m_Known))
			{
				Jump(ref jumps, jumpIf ? ROp.JmpIf : ROp.JmpIfNot, Expr(e, -1), 0);
			}
			else if (u != null && u.m_OpText == "not")
			{
				Condition(u.m_Exp, !jumpIf, ref jumps);
			}
			else if (literal != null)
			{
				if (literal.Value.CastToBool() == jumpIf)
					Jump(ref jumps, ROp.Jmp, 0, 0);
			}
			else if (b != null && IsComparison(b.m_Operator))
			{
				int l = OperandBefore(b.m_Exp1, b.m_Exp2);
				int r = Operand(b.m_Exp2);
				ROp op;

				switch (b.m_Operator)
				{
					case BinaryOperatorExpression.Operator.Less: op = ROp.LtJf; break;
					case BinaryOperatorExpression.Operator.LessOrEqual: op = ROp.LeJf; break;
					// a > b is b < a, as in the stack code.
					case BinaryOperatorExpression.Operator.Greater: op = ROp.LtJf; Swap(ref l, ref r); break;
					case BinaryOperatorExpression.Operator.GreaterOrEqual: op = ROp.LeJf; Swap(ref l, ref r); break;
					default: op = ROp.EqJf; break;
				}

				if (m_Lua55)
					op = (ROp)((int)op + (int)ROp.LtIJf - (int)ROp.LtJf);

				if (jumpIf != (b.m_Operator == BinaryOperatorExpression.Operator.NotEqual))
					op++;

				int position = m_Position;
				m_Position = NumberOf(b.m_Line);
				Jump(ref jumps, op, l, r);
				m_Position = position;
			}
			else if (b != null && (b.m_Operator == BinaryOperatorExpression.Operator.And || b.m_Operator == BinaryOperatorExpression.Operator.Or))
			{
				// 'and' is false, 'or' is true as soon as its left operand is.
				bool decides = b.m_Operator == BinaryOperatorExpression.Operator.Or;

				if (decides == jumpIf)
				{
					Condition(b.m_Exp1, jumpIf, ref jumps);
					Condition(b.m_Exp2, jumpIf, ref jumps);
				}
				else
				{
					int skip = -1;
					Condition(b.m_Exp1, decides, ref skip);
					Condition(b.m_Exp2, jumpIf, ref jumps);
					Patch(skip, Here);
				}
			}
			else
			{
				Jump(ref jumps, jumpIf ? ROp.JmpIf : ROp.JmpIfNot, Expr(e, -1), 0);
			}

			m_Next = save;
			m_Depth--;
		}

		// How much of a chain is compiled as a tree.
		const int ChainStep = 32;
		// A part of a chain that has its value in a register already: the next expression that asks for it takes it there.
		Expression m_Known;
		int m_KnownRegister;

		/// <summary>
		/// a + b + c, a or b or c, a.b.c and f()()() parse in a loop into a tree as deep as the chain is long. The calls of this class
		/// go down such a tree: at every 32nd level, what lies more than 32 operands deeper gets its value first.
		/// </summary>
		void Shorten(Expression e)
		{
			if (m_Depth % ChainStep != 0 || ReferenceEquals(e, m_Known))
				return;

			int length = 0;

			for (Expression x = FirstOperand(e); x != null && !ReferenceEquals(x, m_Known); x = FirstOperand(x))
				length++;

			if (length <= ChainStep)
				return;

			Expression[] chain = new Expression[length];

			for (int k = 0; k < length; k++)
				chain[k] = e = FirstOperand(e);

			int register = Temporary();

			for (int k = length - 1; k > 0; k -= ChainStep)
			{
				Expr(chain[k], register);
				m_Known = chain[k];
				m_KnownRegister = register;
			}
		}

		/// <summary>
		/// The operand of e that is evaluated before all others, or null when e has none or it is no chain.
		/// </summary>
		static Expression FirstOperand(Expression e)
		{
			BinaryOperatorExpression b = e as BinaryOperatorExpression;
			IndexExpression i = e as IndexExpression;
			FunctionCallExpression f = e as FunctionCallExpression;
			e = b != null ? b.m_Exp1 : i != null ? i.m_BaseExp : f != null ? f.m_Function : null;
			return e == null ? null : Unwrap(e);
		}

		static void Swap(ref int a, ref int b)
		{
			int t = a;
			a = b;
			b = t;
		}

		static bool IsComparison(BinaryOperatorExpression.Operator op)
		{
			const BinaryOperatorExpression.Operator comparisons = BinaryOperatorExpression.Operator.Less | BinaryOperatorExpression.Operator.LessOrEqual
				| BinaryOperatorExpression.Operator.Greater | BinaryOperatorExpression.Operator.GreaterOrEqual
				| BinaryOperatorExpression.Operator.Equal | BinaryOperatorExpression.Operator.NotEqual;
			return (op & comparisons) != 0;
		}

		/// <summary>
		/// Whether the value of e is a boolean that a condition finds without making it.
		/// </summary>
		static bool IsTest(Expression e)
		{
			e = Unwrap(e);
			UnaryOperatorExpression u = e as UnaryOperatorExpression;
			BinaryOperatorExpression b = e as BinaryOperatorExpression;
			return (u != null && u.m_OpText == "not") || (b != null && IsComparison(b.m_Operator));
		}

		// ---- expressions ----

		/// <summary>
		/// Compiles e and returns the register of its one value: <paramref name="to"/>, or with -1 a new temporary or
		/// the register of a local. Nothing but the value is ever stored in <paramref name="to"/>, and only when e is
		/// evaluated, unless it is <paramref name="fresh"/>: a new variable that e cannot see.
		/// </summary>
		int Expr(Expression e, int to, bool fresh = false)
		{
			Enter();
			e = Unwrap(e);
			int r, start = m_Next;
			Shorten(e);

			if (ReferenceEquals(e, m_Known))
			{
				r = to >= 0 ? to : m_KnownRegister;
				m_Known = null;
				Move(r, m_KnownRegister);
			}
			else if (e is LiteralExpression)
			{
				r = to >= 0 ? to : Temporary();
				Load(r, ((LiteralExpression)e).Value);
			}
			else if (IsVarArgs(e))
			{
				r = Multi(e, to >= 0 ? to : Temporary(), 1);
			}
			else if (e is SymbolRefExpression)
			{
				r = Symbol(((SymbolRefExpression)e).m_Ref, to, 0);
			}
			else if (e is IndexExpression)
			{
				IndexExpression i = (IndexExpression)e;
				int save = m_Next;
				int key = 0;
				int table = Table(i, ref key, false, i.m_Line);
				m_Next = save;
				r = to >= 0 ? to : Temporary();

				if (IsFieldName(i))
					GetField(i.m_Line, r, table, FieldName(i), i.m_Name == null);
				else
				{
					Emit(i.m_Line, HasOpenKey(i) ? ROp.GetTableM : m_Lua55 ? ROp.GetTableI : ROp.GetTable, r, table, key);
					Flag(i.m_IndexExp is ExprListExpression);
				}
			}
			else if (e is BinaryOperatorExpression)
			{
				r = Binary((BinaryOperatorExpression)e, to);
			}
			else if (e is UnaryOperatorExpression)
			{
				UnaryOperatorExpression u = (UnaryOperatorExpression)e;
				int save = m_Next;
				int v = Expr(u.m_Exp, -1);
				m_Next = save;
				r = to >= 0 ? to : Temporary();
				Emit(u.m_Line, u.m_OpText == "-" ? ROp.Unm : u.m_OpText == "#" ? (m_Lua55 ? ROp.LenI : ROp.Len) : u.m_OpText == "~" ? ROp.BitNot : ROp.Not, r, v, 0);
			}
			else if (e is FunctionCallExpression)
			{
				r = Call((FunctionCallExpression)e, to, 1);
			}
			else if (e is FunctionDefinitionExpression)
			{
				r = to >= 0 ? to : Temporary();
				Closure((FunctionDefinitionExpression)e, r);
			}
			else if (e is IfExpression)
			{
				r = to >= 0 ? to : Temporary();
				If((IfExpression)e, r);
			}
			else if (e is InterpolatedStringExpression)
			{
				r = to >= 0 ? to : Temporary();
				Interpolated((InterpolatedStringExpression)e, r);
			}
			else if (e is TableConstructor)
			{
				int save = m_Next;
				TableConstructor constructor = (TableConstructor)e;
				string[] names = m_Names.Count <= short.MaxValue ? Names(constructor) : null;
				bool whole = names != null && constructor.m_PositionalValues.Length == 0; // stored when the values are there
				r = to >= m_Locals || (to >= 0 && (fresh || whole)) ? to : Temporary();
				Constructor(constructor, r, names);

				if (to >= 0)
				{
					Move(to, r);
					r = to;
					m_Next = save;
				}
				else
				{
					m_Next = r + 1;
				}
			}
			else
			{
				throw new InternalErrorException("Unsupported expression {0}", e);
			}

			if (to >= 0)
				m_Next = start;

			m_Depth--;
			return r;
		}

		void If(IfExpression e, int to)
		{
			int save = m_Next;
			int ends = -1;

			for (int k = 0; k + 1 < e.m_Parts.Count; k += 2)
			{
				int otherwise = -1;
				Condition(e.m_Parts[k], false, ref otherwise);
				Expr(e.m_Parts[k + 1], to);
				m_Next = save;
				Jump(ref ends, ROp.Jmp, 0, 0);
				Patch(otherwise, Here);
			}

			Expr(e.m_Parts[e.m_Parts.Count - 1], to);
			m_Next = save;
			Patch(ends, Here);
		}

		void Interpolated(InterpolatedStringExpression e, int to)
		{
			int save = m_Next;
			int count = e.m_Parts.Count;
			int from = m_Next;

			for (int k = 0; k < count; k++)
			{
				Expr(e.m_Parts[k], Temporary());

				if (!e.m_ConvertLast && !InterpolatedStringExpression.IsText(e.m_Parts[k]))
					Emit(e.m_Lines[k], ROp.ToStr, from + k, from + k, 0);
			}

			for (int k = 0; k < count && e.m_ConvertLast; k++)
			{
				if (!InterpolatedStringExpression.IsText(e.m_Parts[k]))
					Emit(e.m_Lines[k], ROp.ToStr, from + k, from + k, 0);
			}

			Emit(e.m_Line, ROp.JoinStr, to, from, count);
			m_Next = save;
		}

		int Symbol(SymbolRef symbol, int to, int line)
		{
			if (symbol.i_Type == SymbolRefType.Local)
			{
				if (to < 0)
					return symbol.i_Index;

				Move(to, symbol.i_Index);
				return to;
			}

			int r = to >= 0 ? to : Temporary();

			if (symbol.i_Type == SymbolRefType.Upvalue)
				Emit(ROp.GetUpval, r, symbol.i_Index, 0);
			else if (symbol.i_Env.i_Type == SymbolRefType.Upvalue && HasCaches)
			{
				Emit(line, ROp.GetTabUp, r, symbol.i_Env.i_Index, Cache(symbol.i_Name));
				Flag(true);
			}
			else
			{
				int save = m_Next;
				GetField(line, r, EnvOf(symbol), symbol.i_Name, true);
				m_Next = save;
			}

			return r;
		}

		int Binary(BinaryOperatorExpression e, int to)
		{
			int save = m_Next;

			if (e.m_Operator == BinaryOperatorExpression.Operator.And || e.m_Operator == BinaryOperatorExpression.Operator.Or)
				return AndOr(e, to >= 0 ? to : Temporary());

			if (IsComparison(e.m_Operator))
			{
				int r = to >= 0 ? to : Temporary();
				int otherwise = -1, end = -1;
				Condition(e, false, ref otherwise);
				Load(r, DynValue.True);
				Jump(ref end, ROp.Jmp, 0, 0);
				Patch(otherwise, Here);
				Load(r, DynValue.False);
				Patch(end, Here);
				return r;
			}

			int left, right;
			int op = 0;

			switch (e.m_Operator)
			{
				case BinaryOperatorExpression.Operator.StrConcat:
					return RightToLeft(e, to);
				case BinaryOperatorExpression.Operator.Add: op = 0; break;
				case BinaryOperatorExpression.Operator.Sub: op = 1; break;
				case BinaryOperatorExpression.Operator.Mul: op = 2; break;
				case BinaryOperatorExpression.Operator.Div: op = 3; break;
				case BinaryOperatorExpression.Operator.Mod: op = 4; break;
				case BinaryOperatorExpression.Operator.Power:
					if (Is(e.m_Exp2, BinaryOperatorExpression.Operator.Power))
						return RightToLeft(e, to);

					op = 5;
					break;
				case BinaryOperatorExpression.Operator.FloorDiv:
				case BinaryOperatorExpression.Operator.IDiv: op = 6; break;
				case BinaryOperatorExpression.Operator.BAnd: return Bits(e, 0, to);
				case BinaryOperatorExpression.Operator.BOr: return Bits(e, 1, to);
				case BinaryOperatorExpression.Operator.BXor: return Bits(e, 2, to);
				case BinaryOperatorExpression.Operator.Shl: return Bits(e, 3, to);
				case BinaryOperatorExpression.Operator.Shr: return Bits(e, 4, to);
				default: throw new InternalErrorException("Unsupported operator {0}", e.m_Operator);
			}

			if (m_Lua55)
			{
				left = OperandBefore(e.m_Exp1, e.m_Exp2, false);
				int number = op == 5 ? -1 : NumberOperand(e.m_Exp2, true);
				right = number >= 0 ? -1 : Expr(e.m_Exp2, -1);
				m_Next = save;
				int r = to >= 0 ? to : Temporary();
				Arithmetic55(e.m_Line, op == 5 ? -1 : op == 6 ? 5 : op, r, left, number, right);
				return r;
			}

			// Only a number is a constant operand, and one of the two.
			int leftConstant = IsNumber(e.m_Exp2) ? -1 : NumberOperand(e.m_Exp1, false);
			left = leftConstant >= 0 ? leftConstant : OperandBefore(e.m_Exp1, e.m_Exp2, false);
			int rightConstant = NumberOperand(e.m_Exp2, false);
			right = rightConstant >= 0 ? rightConstant : Expr(e.m_Exp2, -1);
			m_Next = save;
			int result = to >= 0 ? to : Temporary();
			Emit(e.m_Line, (ROp)((int)(leftConstant >= 0 ? ROp.AddKR : rightConstant >= 0 ? ROp.AddRK : ROp.AddRR) + op), result, left, right);
			return result;
		}

		struct WaitingOperand
		{
			public BinaryOperatorExpression Node;
			public int Left, Next; // its left operand, and the first free register before it
		}

		readonly GrowingArray<WaitingOperand> m_WaitingOperands = new GrowingArray<WaitingOperand>(); // of those that are compiled, a stack

		static bool Is(Expression e, BinaryOperatorExpression.Operator op)
		{
			BinaryOperatorExpression b = e as BinaryOperatorExpression;
			return b != null && b.m_Operator == op;
		}

		/// <summary>
		/// a .. (b .. (c .. d)), and '^': the operands from the left to the right, then the instructions from the right to the left. No
		/// calls inside each other, however long it is.
		/// </summary>
		int RightToLeft(BinaryOperatorExpression e, int to)
		{
			BinaryOperatorExpression.Operator op = e.m_Operator;
			bool concat = op == BinaryOperatorExpression.Operator.StrConcat;
			int first = m_WaitingOperands.Count;
			Expression last = e;

			// The last '^' has no other in its right operand and is compiled as any operator.
			while (Is(last, op) && (concat || Is(((BinaryOperatorExpression)last).m_Exp2, op)))
			{
				BinaryOperatorExpression x = (BinaryOperatorExpression)last;
				int next = m_Next;
				bool constant = concat || (!m_Lua55 && IsNumber(x.m_Exp1));
				m_WaitingOperands.Add(new WaitingOperand() { Node = x, Left = OperandBefore(x.m_Exp1, x.m_Exp2, constant), Next = next });
				last = x.m_Exp2;
			}

			int right = concat ? Operand(last) : Expr(last, -1);

			while (m_WaitingOperands.Count > first)
			{
				WaitingOperand part = m_WaitingOperands.RemoveLast();
				m_Next = part.Next;
				int result = part.Node == e && to >= 0 ? to : Temporary();

				if (concat)
				{
					Emit(part.Node.m_Line, ROp.Concat, result, part.Left, right);
					JoinAfter(part.Node.m_Exp2 as BinaryOperatorExpression);
				}
				else
				{
					Emit(part.Node.m_Line, m_Lua55 ? ROp.PowI : part.Left < 0 ? ROp.PowKR : ROp.PowRR, result, part.Left < 0 ? ~part.Left : part.Left, right);
				}

				right = result;
			}

			return right;
		}

		// a .. (b .. c): the instruction of b .. c, just before that of the whole, says how many follow, and the engine does
		// them at once.
		void JoinAfter(BinaryOperatorExpression inner)
		{
			for (int pc = Here - 2; inner != null && inner.m_Operator == BinaryOperatorExpression.Operator.StrConcat && Here - 1 - pc <= Processor.MaxJoin - 2; pc--)
			{
				RInstr join = m_Code[pc];
				join.N++;
				m_Code[pc] = join;
				inner = inner.m_Exp2 as BinaryOperatorExpression;
			}
		}

		static bool IsNumeral(Expression e)
		{
			LiteralExpression literal = e as LiteralExpression;
			return literal != null && literal.Value.Type == DataType.Number;
		}

		/// <summary>
		/// R(result) = R(left) op value in a Lua 5.5 chunk; <paramref name="op"/> counts from ROp.AddI, -1 is '^', of
		/// floats. The value is the constant <paramref name="number"/>, or with -1 in the register <paramref name="right"/>.
		/// </summary>
		void Arithmetic55(int line, int op, int result, int left, int number, int right)
		{
			Emit(line, op < 0 ? ROp.PowI : (ROp)((int)(number >= 0 ? ROp.AddIK : ROp.AddI) + op), result, left, number >= 0 ? number : right);
		}

		int Bits(BinaryOperatorExpression e, int op, int to)
		{
			int save = m_Next;
			int left = OperandBefore(e.m_Exp1, e.m_Exp2, false);
			int right = Expr(e.m_Exp2, -1);
			m_Next = save;
			int r = to >= 0 ? to : Temporary();
			Emit(e.m_Line, ROp.Bits, r, left, right, op);
			return r;
		}

		int AndOr(BinaryOperatorExpression e, int to)
		{
			bool isOr = e.m_Operator == BinaryOperatorExpression.Operator.Or;
			Expression left = Unwrap(e.m_Exp1);
			BinaryOperatorExpression and = left as BinaryOperatorExpression;
			int save = m_Next;
			int end = -1;

			if (isOr && and != null && and.m_Operator == BinaryOperatorExpression.Operator.And && !ReferenceEquals(and, m_Known))
			{
				// c and x or y: y when c is false, whatever c is.
				int otherwise = -1;
				Condition(and.m_Exp1, false, ref otherwise);
				Value(and.m_Exp2, true, to, ref end);
				Patch(otherwise, Here);
			}
			else
			{
				Value(left, isOr, to, ref end);
			}

			m_Next = save;
			Expr(e.m_Exp2, to);
			m_Next = save;
			Patch(end, Here);
			return to;
		}

		/// <summary>
		/// The left operand of 'and' and 'or': when its truth is <paramref name="decides"/> it is the value, and a jump
		/// of <paramref name="end"/> leaves.
		/// </summary>
		void Value(Expression e, bool decides, int to, ref int end)
		{
			LiteralExpression literal = Unwrap(e) as LiteralExpression;
			int save = m_Next;

			if (literal != null)
			{
				if (literal.Value.CastToBool() == decides)
				{
					Load(to, literal.Value);
					Jump(ref end, ROp.Jmp, 0, 0);
				}
			}
			else if (IsTest(e) && !ReferenceEquals(Unwrap(e), m_Known))
			{
				int otherwise = -1;
				Condition(e, !decides, ref otherwise);
				Load(to, DynValue.NewBoolean(decides));
				Jump(ref end, ROp.Jmp, 0, 0);
				Patch(otherwise, Here);
			}
			else
			{
				int v = Expr(e, -1);

				if (v == to)
					Jump(ref end, decides ? ROp.JmpIf : ROp.JmpIfNot, v, 0);
				else
					Jump(ref end, ROp.TestSet, to, v, decides ? 1 : 0);
			}

			m_Next = save;
		}

		/// <summary>
		/// The names of a constructor whose named fields can be stored in one step, or null.
		/// </summary>
		static string[] Names(TableConstructor e)
		{
			// More of them would make a large frame.
			if (e.m_EvaluateAsWritten || e.m_FieldCount == 0 || e.m_FieldCount > 32)
				return null;

			string[] names = new string[e.m_FieldCount];

			for (int k = 0; k < names.Length; k++)
			{
				LiteralExpression key = e.m_Fields[k].Key as LiteralExpression;

				if (key == null || key.Value.Type != DataType.String || Array.IndexOf(names, key.Value.String) >= 0)
					return null;

				names[k] = key.Value.String;
			}

			return names;
		}

		void Constructor(TableConstructor e, int table, string[] names)
		{
			int save = m_Next;
			int positional = Math.Min(e.m_PositionalValues.Length, short.MaxValue); // how much room to make, no more

			if (names != null)
			{
				int[] hashes = new int[names.Length];

				for (int k = 0; k < names.Length; k++)
				{
					hashes[k] = Interpreter.Table.StringHash(names[k]);
					m_Bc.AddKey(names[k]);
					Expr(e.m_Fields[k].Value, Temporary());
				}

				Emit(e.m_Fields[names.Length - 1].Line, ROp.NewObject, table, save, m_Names.Count, e.m_Shared ? 1 : 0);
				m_Names.Add(new RNames() { Keys = names, Hashes = hashes, Positional = positional });
				m_Next = save;
			}
			else
			{
				Emit(0, ROp.NewTable, table, Math.Min(e.m_FieldCount, short.MaxValue), positional, e.m_Shared ? 1 : 0);
			}

			if (e.m_EvaluateAsWritten)
			{
				ConstructAsWritten(e, table);
				m_Next = save;
				return;
			}

			for (int k = 0; k < e.m_FieldCount && names == null; k++)
			{
				int key = OperandBefore(e.m_Fields[k].Key, e.m_Fields[k].Value);
				InitField(e.m_Fields[k].Line, table, key, Operand(e.m_Fields[k].Value));
				m_Next = save;
			}

			// 50 at a time, as in Lua.
			Expression[] values = e.m_PositionalValues;

			for (int k = 0; k < values.Length;)
			{
				int first = m_Next;
				int count = 0;

				for (; k < values.Length && count < 50; k++, count++)
				{
					if (k == values.Length - 1 && IsMulti(values[k]))
					{
						Multi(values[k], -1, Open);
						count = -2 - count;
					}
					else
					{
						Expr(values[k], Temporary());
					}
				}

				Emit(0, ROp.InitArray, table, first, count, k == values.Length ? 1 : 0);
				m_Next = save;
			}
		}

		// The most registers that the values of a constructor wait in. Only one with thousands of calls and named fields has more.
		const int MaxWaiting = 2000;

		/// <summary>
		/// Compiles the fields and the positional values in the order of the source, each into the next registers. Then the table gets
		/// the fields first, as in every constructor.
		/// </summary>
		void ConstructAsWritten(TableConstructor e, int table)
		{
			int named = e.m_FieldCount;
			Expression[] values = e.m_PositionalValues;
			int[] keys = new int[named], fields = new int[named];
			int first = m_Next, positional = 0, stored = 0;
			bool open = false;
			// Of positional values side by side: the first register and how many there are, but for the open ones.
			GrowingArray<int> runs = new GrowingArray<int>();

			for (int k = 0; k <= named; k++)
			{
				int before = k < named ? e.m_Fields[k].PositionalBefore : values.Length;

				for (bool begins = true; positional < before; begins = false)
				{
					Expression value = values[positional++];

					if (begins || runs.Count == 0)
					{
						runs.Add(m_Next);
						runs.Add(0);
					}

					if (positional == values.Length && IsMulti(value))
					{
						if (k == named)
						{
							Multi(value, -1, Open);
							open = true;
							break;
						}

						// { f(), x = g() }: the fields that follow need registers, so all the values become one.
						int packed = Temporary();
						int next = m_Next;
						Emit(0, ROp.Pack, packed, Multi(value, -1, Open), 0);
						m_Next = next;
					}
					else
					{
						Expr(value, Temporary());
					}

					runs[runs.Count - 1]++;

					if (m_Next - first > MaxWaiting)
					{
						StoreWaiting(e, table, keys, fields, stored, k, runs, positional == values.Length);
						stored = k;
						m_Next = first;
					}
				}

				if (k < named)
				{
					keys[k] = Waiting(e.m_Fields[k].Key);
					fields[k] = Waiting(e.m_Fields[k].Value);
				}
			}

			if (open)
				runs[runs.Count - 1] = -1 - runs[runs.Count - 1];

			StoreWaiting(e, table, keys, fields, stored, named, runs, true);
		}

		void StoreWaiting(TableConstructor e, int table, int[] keys, int[] fields, int from, int to, GrowingArray<int> runs, bool last)
		{
			for (int k = from; k < to; k++)
				InitField(e.m_Fields[k].Line, table, keys[k], fields[k]);

			for (int k = 0; k < runs.Count; k += 2)
				Emit(0, ROp.InitArray, table, runs[k], runs[k + 1], last && k == runs.Count - 2 ? 1 : 0);

			runs.Clear();
		}

		/// <summary>
		/// The operand for a value that nothing between here and its use can change.
		/// </summary>
		int Waiting(Expression e)
		{
			return e is LiteralExpression ? Operand(e) : Expr(e, Temporary());
		}

		void InitField(int line, int table, int key, int value)
		{
			if (key < 0 && m_K[~key].Type == DataType.String && HasCaches)
				Emit(line, ROp.InitName, table, Cache((string)m_K[~key].Object), value);
			else
				Emit(line, ROp.InitField, table, key, value);
		}

		/// <summary>
		/// Several values of a call or '...': <paramref name="count"/> of them into <paramref name="to"/> .., or all of
		/// them into the registers from the returned one on.
		/// </summary>
		int Multi(Expression e, int to, int count)
		{
			if (e is FunctionCallExpression)
				return Call((FunctionCallExpression)e, to, count);

			SymbolRefExpression varArgs = (SymbolRefExpression)e;
			int r = to >= 0 ? to : Temporary();

			if (varArgs.m_FromVarArgTable)
				Emit(0, ROp.VarArgTbl, r, varArgs.m_Ref.i_Index, count);
			else
				Emit(ROp.VarArg, r, varArgs.m_Ref.i_Index, count);

			return r;
		}

		int Call(FunctionCallExpression e, int to, int results, ROp op = ROp.Call)
		{
			Expression[] arguments = e.m_Arguments;
			int function = Temporary();
			int count = 0;

			if (string.IsNullOrEmpty(e.m_Name))
			{
				Expr(e.m_Function, function);
			}
			else
			{
				int self = Temporary();
				int o = LocalOf(e.m_Function) != null ? LocalOf(e.m_Function).i_Index : Expr(e.m_Function, self);
				count = 1;

				if (HasCaches)
				{
					Emit(e.SourceRef.FromLine, ROp.Self, function, o, Cache(e.m_Name));
				}
				else
				{
					Move(self, o);
					GetField(e.SourceRef.FromLine, function, self, e.m_Name);
				}
			}

			// The count of a call is a byte. More arguments than it holds are open values, as those of a call in the last place.
			bool many = arguments.Length + count > 120;
			int listed = List(arguments, !many);
			count = listed < 0 ? listed - count : listed + count;

			if (many)
			{
				AllOpen(e.m_Line, function + 1, count);
				count = -1;
			}

			if (op == ROp.Call && results == 1 && to < 0)
				to = function;

			if (results == Open)
				to = function;

			Emit(e.m_Line, op, function, to, results, count);
			Flag(e.m_Name != null);
			m_Next = to == function ? function + 1 : function;
			return to;
		}
	}
}
