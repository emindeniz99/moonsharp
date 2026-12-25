using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Interpreter.DataStructs;
using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Execution.Scopes;
using MoonSharp.Interpreter.Execution.VM;
using MoonSharp.Interpreter.Tree.Expressions;
using MoonSharp.Interpreter.Tree.Statements;

namespace MoonSharp.Interpreter.Tree
{
	/// <summary>
	/// A function that the stack compiler has compiled.
	/// </summary>
	internal sealed class RegisterCandidate
	{
		public Statement Body;
		public int Parameters;
		public int VarArgs = -1; // the local that holds '...'
		public bool IsChunk;
		public SymbolRef Env; // of Script.LoadFunction: the local after the parameters that gets the environment
		public SymbolRef VarArgTable; // Lua 5.5: t of function f(...t)
		public int VarArgTableAddress; // of the instruction that makes it
		public bool Closes; // Lua 5.5: a local with <close>
		public int Address; // of its Meta
	}

	/// <summary>
	/// Compiles functions to register code (RegisterProto.cs) after the stack
	/// compiler. A function with something in it that is not supported keeps only its stack code.
	///
	/// Register allocation follows Lua 5.2's lcode.c in spirit (ideas only, no code): temporaries are a stack
	/// above the locals, and a call has its function and arguments in consecutive registers at the top, so the
	/// frame of the callee starts at its first argument.
	/// </summary>
	internal sealed class RegisterCompiler
	{
		sealed class TooFar : Exception
		{
		}

		sealed class Unsupported : Exception
		{
			public Unsupported(string reason) : base(reason) { }
		}

		// Functions compiled, and why the others were not. The probe t1 reads them by reflection.
		internal static int s_Compiled;
		internal static readonly Dictionary<string, int> s_Fallbacks = new Dictionary<string, int>();

		const int ChainDepth = 100; // from here on a chain of operators is not a recursion any more
		const int MaxRegisters = 30000;
		const int Open = -1; // all the values of a call or '...'

		ByteCode m_Bc;
		bool m_Lua55;
		readonly GrowingArray<RInstr> m_Code = new GrowingArray<RInstr>();
		readonly List<int> m_Stack = new List<int>();
		readonly List<int> m_Sources = new List<int>();
		readonly GrowingArray<LuaValue> m_K = new GrowingArray<LuaValue>();
		// The constants by their hash: for each bucket the index of one, plus 1, and for each constant the index of the next.
		// Three dictionaries, for numbers, integers and strings, were 34 KB of code in an IL2CPP player.
		int[] m_Buckets = new int[32];
		readonly List<int> m_NextConstant = new List<int>();
		readonly GrowingArray<RStatement> m_Statements = new GrowingArray<RStatement>();
		int m_Nil, m_True, m_False;
		SymbolRef[] m_Symbols;
		int m_Locals;
		// The name of each access with a cache: the key that an error names.
		readonly List<string> m_Keys = new List<string>();
		int m_Next, m_Max; // registers
		int m_Depth;
		Expression m_Done; // the operand that Chain has compiled already, and where it is
		int m_DoneRegister;
		int m_Address; // of the stack instruction that the next register instruction stands for
		readonly GrowingArray<RScope> m_Scopes = new GrowingArray<RScope>();
		readonly GrowingArray<RNames> m_Names = new GrowingArray<RNames>();
		bool m_Far; // the function has a jump that goes further than C can say
		readonly GrowingArray<RInstr> m_FarJumps = new GrowingArray<RInstr>();
		const int InTable = 1 << 30; // for JumpAt
		int m_Breaks, m_Continues; // the lists of jumps out of the innermost loop, and to the end of its iteration

		/// <summary>
		/// Compiles the functions of the last load.
		/// </summary>
		internal static void CompileAll(ByteCode bc)
		{
			List<RegisterCandidate> candidates = bc.RegisterCandidates;

			if (candidates.Count > 0)
			{
				bc.Script.AllowRegisters();
				RegisterCompiler compiler = bc.Script.RegisterCompiler ?? new RegisterCompiler();
				bc.Script.RegisterCompiler = null; // the interrupt handler can load inside this load
				compiler.m_Bc = bc;
				compiler.m_Lua55 = bc.Script.Lua55;
				int work = 0;

				foreach (RegisterCandidate c in candidates)
				{
					try
					{
						RegisterProto code;

						try
						{
							code = compiler.Compile(c, false);
						}
						catch (TooFar)
						{
							code = compiler.Compile(c, true);
						}

						bc.AddRegisterCode(c.Address, code);
						System.Threading.Interlocked.Increment(ref s_Compiled);
						bc.Script.CountCode(bc); // the memory limit can end the load here
						work += compiler.m_Code.Count;

						if (work >= 4096)
						{
							bc.Script.MainProcessor.CountLoadWork(work / 4);
							work = 0;
						}
					}
					catch (Unsupported e)
					{
						InstructionFusion.FuseFunction(bc, c.Address);

						lock (s_Fallbacks)
						{
							int count;
							s_Fallbacks.TryGetValue(e.Message, out count);
							s_Fallbacks[e.Message] = count + 1;
						}
					}
				}

				// Not after a long function: nothing counts this memory.
				if (compiler.m_Code.Capacity <= 1024 && compiler.m_K.Capacity <= 1024)
				{
					compiler.Clear();
					compiler.m_Bc = null;
					bc.Script.RegisterCompiler = compiler;
				}
			}

			bc.SealRegisters();
		}

		void Clear()
		{
			m_Code.Clear();
			m_FarJumps.Clear();
			m_Stack.Clear();
			m_Sources.Clear();
			m_K.Clear();
			m_Keys.Clear();
			m_Statements.Clear();
			m_Scopes.Clear();
			m_Names.Clear();

			if (m_NextConstant.Count > 0)
				Array.Clear(m_Buckets, 0, m_Buckets.Length);

			m_NextConstant.Clear();
			m_Symbols = null;
			m_Done = null;
		}

		RegisterProto Compile(RegisterCandidate c, bool far)
		{
			m_Far = far;

			// BeginFn follows Meta.
			int symbols = m_Bc.Code[c.Address + 1].Ref;

			Clear();
			m_Nil = m_True = m_False = -1;
			m_Depth = 0;
			m_Breaks = m_Continues = -1;
			m_Symbols = m_Bc.SymbolLists[symbols];
			m_Next = m_Max = m_Locals = m_Symbols.Length;
			m_Address = c.Address;

			if (m_Locals > MaxRegisters)
				throw new Unsupported("too many locals");

			for (int k = 0; k < c.Parameters; k++)
				if (m_Symbols[k].i_Index != k)
					throw new Unsupported("order of the parameters");

			for (int k = 0; k < c.Parameters + (c.VarArgs >= 0 ? 1 : 0) + (c.IsChunk ? 1 : 0); k++)
				Declare(k);

			if (c.Env != null)
			{
				Emit(ROp.GetUpval, c.Env.i_Index, 0, 0);
				Declare(c.Env.i_Index);
			}

			if (c.VarArgTable != null)
			{
				Emit(c.VarArgTableAddress, ROp.VarArgTbl, c.VarArgTable.i_Index, c.VarArgs, 1, 1);
				Declare(c.VarArgTable.i_Index);
			}

			// The scopes stay open: a __close at the end still sees the locals, in a debugger.
			if (c.Body is CompositeStatement)
				Block(c.Body, false);
			else
				Statement(c.Body); // |x| x

			m_Address = c.Address + m_Bc.Code[c.Address].NumVal; // the last Ret

			if (c.Closes)
				Emit(ROp.CloseFrom, 0, 0, 0);

			Mark(m_Address); // a debugger stops at 'end'
			Emit(ROp.Ret0, 0, 0, 0);

			return new RegisterProto()
			{
				Code = m_Far ? PutFarJumps() : m_Code.ToArray(), // the first: it moves the others
				Stack = m_Stack.ToArray(),
				Sources = m_Sources.ToArray(),
				K = m_K.ToArray(),
				Caches = new FieldCache[m_Keys.Count],
				Keys = m_Keys.ToArray(),
				Statements = m_Statements.ToArray(),
				Scopes = m_Scopes.ToArray(),
				Names = m_Names.ToArray(),
				SymbolList = symbols,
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
			m_Stack.Add(m_Address);
			m_Sources.Add(m_Bc.SourceIndexOf(m_Address));
			return m_Code.Count - 1;
		}

		int Emit(int address, ROp op, int a, int b, int c, int n = 0)
		{
			int save = m_Address;
			m_Address = address;
			int pc = Emit(op, a, b, c, n);
			m_Address = save;
			return pc;
		}

		int Here
		{
			get { return m_Code.Count; }
		}

		/// <summary>
		/// Emits a jump and puts it at the head of the list <paramref name="jumps"/>, linked through where they go to.
		/// </summary>
		void Jump(ref int jumps, ROp op, int a, int b, int n = 0)
		{
			jumps = JumpTo(jumps, op, a, b, n);
		}

		/// <summary>
		/// Emits a jump to an instruction that is there already. Returns what says where it goes to (<see cref="JumpAt"/>).
		/// </summary>
		int JumpTo(int target, ROp op, int a, int b, int n = 0)
		{
			if (!m_Far)
				return Emit(op, a, b, Near(target), n);

			if (op == ROp.Jmp)
			{
				int jump = Emit(ROp.JmpFar, 0, 0, 0);
				m_Code[jump].Wide = target;
				return jump;
			}

			// C reaches the table that PutFarJumps puts before the code.
			if (m_FarJumps.Count >= short.MaxValue)
				throw new Unsupported("too many jumps");

			m_FarJumps.Add(new RInstr() { Op = ROp.JmpFar, Wide = target });
			Emit(op, a, b, m_FarJumps.Count, n);
			return InTable + m_FarJumps.Count - 1;
		}

		static int Near(int target)
		{
			if (target > short.MaxValue)
				throw new TooFar();

			return target;
		}

		ref RInstr JumpAt(int jump)
		{
			return ref jump >= InTable ? ref m_FarJumps[jump - InTable] : ref m_Code[jump];
		}

		void Patch(int jumps, int target)
		{
			while (jumps >= 0)
			{
				int next = NextJump(jumps);

				if (m_Far)
					JumpAt(jumps).Wide = target;
				else
					m_Code[jumps].C = (short)Near(target);

				jumps = next;
			}
		}

		// The one after jump in a list of Jump, or -1.
		int NextJump(int jump)
		{
			return m_Far ? JumpAt(jump).Wide : m_Code[jump].C;
		}

		/// <summary>
		/// The table of a function with far jumps: first a jump over it, then one for each conditional jump. All that is a place in
		/// the code moves by its length.
		/// </summary>
		RInstr[] PutFarJumps()
		{
			int first = m_FarJumps.Count + 1;
			var code = new RInstr[first + m_Code.Count];
			code[0].Op = ROp.JmpFar;

			for (int k = 1; k < code.Length; k++)
				code[k] = k < first ? m_FarJumps[k - 1] : m_Code[k - first];

			for (int k = 0; k < code.Length; k++)
				if (code[k].Op == ROp.JmpFar)
					code[k].Wide += first;

			m_Stack.InsertRange(0, new int[first]);
			m_Sources.InsertRange(0, new int[first]);

			for (int k = 0; k < m_Statements.Count; k++)
				m_Statements[k].Pc += first;

			for (int k = 0; k < m_Scopes.Count; k++)
			{
				ref RScope scope = ref m_Scopes[k];
				scope.From += first;
				scope.Written += first;

				if (scope.To != int.MaxValue)
					scope.To += first;
			}

			return code;
		}

		int Temporary(int count = 1)
		{
			int r = m_Next;
			m_Next += count;

			if (m_Next > m_Max)
				m_Max = m_Next;

			if (m_Next > MaxRegisters)
				throw new Unsupported("too many registers");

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
					throw new Unsupported("constant type");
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
			int k;

			if (v.Type == DataType.Nil)
				Emit(ROp.LoadNil, register, 0, 0);
			else if ((k = Constant(v)) <= short.MaxValue)
				Emit(v.Type == DataType.Number && !v.IsInteger ? ROp.LoadN : ROp.LoadK, register, k, 0);
			else
				m_Code[Emit(ROp.LoadKX, register, 0, 0)].Wide = k;
		}

		void Move(int to, int from)
		{
			if (to != from)
				Emit(ROp.Move, to, from, 0);
		}

		// ---- expressions, by kind ----

		static Expression Unwrap(Expression e)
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

		static SymbolRef LocalOf(Expression e)
		{
			SymbolRefExpression s = Unwrap(e) as SymbolRefExpression;
			return s != null && !s.IsVarArgs && s.m_Ref != null && s.m_Ref.i_Type == SymbolRefType.Local ? s.m_Ref : null;
		}

		/// <summary>
		/// Whether no script code can run when the expression is evaluated.
		/// </summary>
		static bool IsQuiet(Expression e)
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
			return IsNear(e) ? ~Constant(((LiteralExpression)e).Value) : Expr(e, -1);
		}

		/// <summary>
		/// A literal that an instruction can name. After 32,768 constants the others are loaded into a register first.
		/// </summary>
		bool IsNear(Expression e)
		{
			LiteralExpression literal = e as LiteralExpression;
			return literal != null && Constant(literal.Value) <= short.MaxValue;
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

		static string FieldName(IndexExpression e)
		{
			return e.m_Name ?? ConstantKey(e).String;
		}

		/// <summary>
		/// R(to) = table [name]; the table is in a register or, <paramref name="up"/>, an upvalue. After 32,768 of these in a function
		/// the others have no cache.
		/// </summary>
		void GetName(int address, int to, int table, bool up, string name)
		{
			if (m_Keys.Count <= short.MaxValue)
			{
				Emit(address, up ? ROp.GetTabUp : ROp.GetField, to, table, Cache(name));
				return;
			}

			int save = m_Next;
			int key = NameWithoutCache(ref table, up, to, name);
			Emit(address, m_Lua55 ? ROp.GetTableI : ROp.GetTable, to, table, key);
			m_Next = save;
		}

		void SetName(int address, int table, bool up, string name, int source)
		{
			if (m_Keys.Count <= short.MaxValue)
			{
				Emit(address, up ? ROp.SetTabUp : ROp.SetField, table, Cache(name), source);
				return;
			}

			int save = m_Next;
			int key = NameWithoutCache(ref table, up, source, name);
			Emit(address, m_Lua55 ? ROp.SetTableI : ROp.SetTable, table, key, source);
			m_Next = save;
		}

		// The registers of the table and the other operand can have been given back already.
		int NameWithoutCache(ref int table, bool up, int other, string name)
		{
			m_Next = Math.Max(m_Next, Math.Max(up ? 0 : table, other) + 1);

			if (up)
			{
				int upvalue = table;
				table = Temporary();
				Emit(ROp.GetUpval, table, upvalue, 0);
			}

			DynValue key = DynValue.NewString(name);
			int k = Constant(key);

			if (k <= short.MaxValue)
				return ~k;

			int register = Temporary();
			Load(register, key);
			return register;
		}

		int Cache(string name)
		{
			m_Keys.Add(name);
			return m_Keys.Count - 1;
		}

		static bool IsFieldName(IndexExpression e)
		{
			return e.m_Name != null || (ConstantKey(e) != null && ConstantKey(e).Type == DataType.String);
		}

		// ---- statements ----

		void Enter()
		{
			// The parser stops at 200 levels, which are up to three here.
			if ((++m_Depth & 15) == 0 && !Processor.HasStackLeft(true, m_Depth / 3))
				throw new SyntaxErrorException(default(Token), "chunk has too many syntax levels");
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
			m_Scopes.Add(new RScope() { Local = local, From = Here, To = int.MaxValue, Written = written >= 0 ? written : Here });
		}

		/// <summary>
		/// The address after the first instruction from <paramref name="start"/> on that writes the register. It can have parts of a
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
					s.To = Here;
			}
		}

		void Mark(int address)
		{
			m_Address = address;
			m_Statements.Add(new RStatement() { Pc = Here, Address = address, Temporaries = m_Next - m_Locals });
		}

		void Statement(Statement s)
		{
			if (s is EmptyStatement)
				return;

			if (s.Address >= 0)
				Mark(s.Address);

			int save = m_Next;

			if (s is AssignmentStatement)
			{
				AssignmentStatement assignment = (AssignmentStatement)s;
				int start = Here;
				Assignment(assignment);

				if (assignment.m_IsLocal)
				{
					foreach (IVariable v in assignment.m_LValues)
					{
						int local = ((SymbolRefExpression)v).m_Ref.i_Index;
						Declare(local, FirstWrite(start, local));
					}
				}

				if (assignment.ToCloseAddress >= 0)
				{
					foreach (IVariable v in assignment.m_LValues)
						if (((SymbolRefExpression)v).ToClose)
							Emit(assignment.ToCloseAddress, ROp.ToClose, ((SymbolRefExpression)v).m_Ref.i_Index, 0, 0);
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
				BlockAndClose(((ScopeBlockStatement)s).m_Block, ((ScopeBlockStatement)s).m_StackFrame);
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
				throw new Unsupported("statement: " + s.GetType().Name);

			m_Next = save;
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

			if (s.m_IsLocal)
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
						Store(target.m_Ref, Operand(values[0]), target.Address);

					return;
				}

				IndexExpression e = (IndexExpression)targets[0];
				SymbolRef value = LocalOf(values[0]);
				int single = value != null && value.i_Captured && !(IsQuiet(e.m_BaseExp) && (IsFieldName(e) || IsQuiet(e.m_IndexExp)))
					? Expr(values[0], Temporary()) : Operand(values[0]);
				int k0 = 0;
				int t0 = Table(e, ref k0, false);
				Store(e, t0, k0, single);
				return;
			}

			// t.x = a, b: the values, then the target.
			if (targets.Length == 1 && targets[0] is IndexExpression)
			{
				int source = Expr(values[0], Temporary());

				for (int k = 1; k < values.Length; k++)
					Discard(values[k]);

				int key = 0;
				int table = Table((IndexExpression)targets[0], ref key, false);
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
					tables[k] = Table((IndexExpression)targets[k], ref keys[k], true);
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
					Store(((SymbolRefExpression)targets[k]).m_Ref, from + k, ((SymbolRefExpression)targets[k]).Address);
			}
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
					Operator(s.OperatorAddress, op, result, result, value);
					return;
				}

				int before = local ? OperandBefore(symbol, value, false) : Symbol(symbol.m_Ref, Temporary(), s.ReadAddress);
				result = local ? symbol.m_Ref.i_Index : Temporary();
				Operator(s.OperatorAddress, op, result, before, value);

				if (!local)
					Store(symbol.m_Ref, result, symbol.Address);

				return;
			}

			// Locals are read again for the store.
			IndexExpression e = (IndexExpression)s.m_LValues[0];
			bool again = SymbolRefExpression.IsLocal(e.m_BaseExp) && (IsFieldName(e) || ConstantKey(e) != null || SymbolRefExpression.IsLocal(e.m_IndexExp));
			int key = 0;
			int table = Table(e, ref key, !again);
			int element = Temporary();

			if (IsFieldName(e))
				GetName(s.ReadAddress, element, table, false, FieldName(e));
			else
				Emit(s.ReadAddress, IsMany(e, !again) ? ROp.GetTableM : m_Lua55 ? ROp.GetTableI : ROp.GetTable, element, table, key);

			Operator(s.OperatorAddress, op, element, element, value);
			Store(e, table, key, element, !again);
		}

		/// <summary>
		/// R(result) = R(left) op value.
		/// </summary>
		void Operator(int address, int op, int result, int left, Expression value)
		{
			if (m_Lua55 && op >= 0)
			{
				Arithmetic55(address, op == 4 ? 4 : op == 5 ? -1 : op == 6 ? 5 : op, result, left, value);
				return;
			}

			bool constant = op >= 0 && IsNumber(value) && IsNear(value);
			int right = op < 0 ? Operand(value) : constant ? Constant(((LiteralExpression)value).Value) : Expr(value, -1);
			Emit(address, op < 0 ? ROp.Concat : (ROp)((int)(constant ? ROp.AddRK : ROp.AddRR) + op), result, left, right);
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
		int Table(IndexExpression e, ref int key, bool copy)
		{
			int table = copy ? Expr(e.m_BaseExp, Temporary()) : OperandBefore(e.m_BaseExp, e.m_IndexExp, false);

			if (e.m_IndexExp is ExprListExpression)
				key = Pack(((ExprListExpression)e.m_IndexExp).Expressions);
			else if (copy && IsMulti(e.m_IndexExp))
				key = Pack(new[] { e.m_IndexExp });
			else if (IsMulti(e.m_IndexExp))
				key = Multi(e.m_IndexExp, -1, Open); // a userdata gets all the values
			else if (!IsFieldName(e))
				key = copy && LocalOf(e.m_IndexExp) != null ? Expr(e.m_IndexExp, Temporary()) : Operand(e.m_IndexExp);

			return table;
		}

		/// <summary>
		/// The values of a list as one value in a register, as the stack code has them, for what is used after other code has run.
		/// </summary>
		int Pack(Expression[] list)
		{
			int register = m_Next;
			int count = List(list);
			Emit(ROp.Pack, register, count, 0);
			m_Next = register + 1;
			return register;
		}

		/// <summary>
		/// Whether the index can be more than one value: those that a call left, or the one of <see cref="Pack"/>.
		/// </summary>
		bool IsMany(IndexExpression e, bool copy)
		{
			bool isList = e.m_IndexExp is ExprListExpression, isMulti = IsMulti(e.m_IndexExp);

			if (isList || (copy && isMulti))
				Emit(ROp.Count, 0, 1, 0);

			return isList || isMulti;
		}

		/// <summary>
		/// Stores into what <see cref="Table"/> gave; <paramref name="copy"/> as there.
		/// </summary>
		void Store(IndexExpression e, int table, int key, int source, bool copy = false)
		{
			if (IsFieldName(e))
				SetName(e.Address, table, false, FieldName(e), source);
			else
				Emit(e.Address, IsMany(e, copy) ? ROp.SetTableM : m_Lua55 ? ROp.SetTableI : ROp.SetTable, table, key, source);
		}

		void Store(SymbolRef symbol, int source, int address)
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
					SetName(address, symbol.i_Env.i_Index, symbol.i_Env.i_Type == SymbolRefType.Upvalue, symbol.i_Name, source);
					break;
			}
		}

		void Function(FunctionDefinitionStatement s)
		{
			if (s.m_Local)
			{
				// The function can capture its own variable, which has a value already for the closure to share.
				Emit(ROp.LoadNil, s.m_FuncSymbol.i_Index, 0, 0);
				Declare(s.m_FuncSymbol.i_Index);
				Emit(s.m_FuncDef.Address, ROp.Closure, s.m_FuncSymbol.i_Index, 0, 0);
				return;
			}

			int f = Temporary();
			Emit(s.m_FuncDef.Address, ROp.Closure, f, 0, 0);

			if (s.m_MethodName == null)
			{
				Store(s.m_FuncSymbol, f, s.StoreAddress);
				return;
			}

			// The stack code: the load of the symbol, one or two instructions, an Index for each accessor and IndexSet.
			int address = s.StoreAddress + (s.m_FuncSymbol.i_Type == SymbolRefType.Global ? 1 : 0);
			int table = Symbol(s.m_FuncSymbol, -1, address);

			foreach (string accessor in s.m_TableAccessors)
			{
				int next = Temporary();
				GetName(++address, next, table, false, accessor);
				table = next;
			}

			SetName(address + 1, table, false, s.m_MethodName, f);
		}

		void If(IfStatement s)
		{
			int ends = -1;

			for (int k = 0; k < s.m_IfCount; k++)
			{
				int otherwise = -1;
				Condition(s.m_Ifs[k].Exp, false, ref otherwise);
				BlockAndClose(s.m_Ifs[k].Block, s.m_Ifs[k].StackFrame);

				if (k < s.m_IfCount - 1 || s.m_Else != null)
					Jump(ref ends, ROp.Jmp, 0, 0);

				Patch(otherwise, Here);
			}

			if (s.m_Else != null)
			{
				BlockAndClose(s.m_Else.Block, s.m_Else.StackFrame);
			}

			Patch(ends, Here);
		}

		void BlockAndClose(Statement s, RuntimeScopeBlock scope)
		{
			int scopes = m_Scopes.Count;
			Block(s, false);
			CloseBlock(scope); // the __close still sees the locals, in a debugger
			EndScopes(scopes);
		}

		/// <summary>
		/// The locals with &lt;close&gt; of a block that ends (ByteCode.Emit_CloseBlock).
		/// </summary>
		void CloseBlock(RuntimeScopeBlock scope)
		{
			if (scope != null && scope.HasToBeClosed)
				Emit(scope.CloseAddress, ROp.CloseFrom, 2 * scope.From + 1, 0, 0);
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
		void EndIteration(int address)
		{
			for (int jump = m_Continues; jump >= 0; jump = NextJump(jump))
				EndSkipped(jump);

			Patch(m_Continues, Here);
			Mark(address);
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

			EndIteration(s.EndAddress);
			Close(s.m_StackFrame);
			JumpTo(start, ROp.Jmp, 0, 0);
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
			EndIteration(s.EndAddress);

			if (s.m_StackFrame.HasToBeClosed || Captures(s.m_StackFrame, s.m_StackFrame.From))
			{
				int condition = Expr(s.m_Condition, Temporary());
				Close(s.m_StackFrame);
				JumpTo(start, ROp.JmpIfNot, condition, 0);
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

			int end = -1;
			Jump(ref end, m_Lua55 ? ROp.ForPrepI : ROp.ForPrep, b, s.m_VarName.i_Index);
			int body = Here;
			LoopJumps save = EnterLoop(s.m_StackFrame);
			int scopes = m_Scopes.Count;
			Declare(s.m_VarName.i_Index);
			Block(s.m_InnerBlock, false);

			EndIteration(s.EndAddress);
			Close(s.m_StackFrame);
			JumpTo(body, m_Lua55 ? ROp.ForLoopI : ROp.ForLoop, b, s.m_VarName.i_Index);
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

			for (int k = 1; k < variables; k++)
				if (s.m_Names[k].i_Index != first + k)
					throw new Unsupported("order of the variables of for");

			// The step over next and ipairs says 0, "no", when it is not asked for a number that it can have.
			int fast = variables <= sbyte.MaxValue ? variables : 0;

			int state = Temporary(6);
			int wanted = s.ToCloseAddress >= 0 ? 4 : 3; // Lua 5.5: and a value to close
			Expression[] values = s.m_RValues;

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

			if (s.ToCloseAddress >= 0)
				Emit(s.ToCloseAddress, ROp.ToClose, state + 3, 0, 0);

			Emit(s.PrepareAddress, ROp.ForEachPrep, state, 0, 0, s.m_Generalized ? 1 : 0);

			int end = -1;

			int start = Here;

			Jump(ref end, ROp.ForEach, state, first, fast);
			Emit(s.CallAddress, ROp.IterCall, state + 3, first, variables, 2);
			Jump(ref end, ROp.IterTest, state, first);
			m_Next = state + 3;
			LoopJumps save = EnterLoop(s.m_StackFrame);
			int scopes = m_Scopes.Count;

			// The IterCall writes them, and the IterTest reads the first.
			foreach (SymbolRef name in s.m_Names)
				Declare(name.i_Index, start + 2);

			Block(s.m_Block, false);

			EndIteration(s.EndAddress);
			Close(s.m_StackFrame);
			JumpTo(start, ROp.Jmp, 0, 0);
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
				JumpTo(s.RegisterLabel, ROp.Jmp, 0, 0);
			else
			{
				s.RegisterJump = -1; // not that of the first attempt, before the function had far jumps
				Jump(ref s.RegisterJump, ROp.Jmp, 0, 0);
			}
		}

		void Label(LabelStatement s)
		{
			foreach (GotoStatement jump in s.m_Gotos)
			{
				if (jump.RegisterJump >= 0)
				{
					EndSkipped(jump.RegisterJump);
					Patch(jump.RegisterJump, Here);
				}
				else
					jump.RegisterLabel = Here;
			}

			if (Captures(s.m_StackFrame, s.CleanFrom))
				Emit(ROp.Close, s.CleanFrom, 0, 0);
		}

		/// <summary>
		/// A return where a value waits to be closed: the results are there before the closing, so f() is no tail call.
		/// </summary>
		void ReturnAndClose(ReturnStatement s)
		{
			ExprListExpression list = s.m_Expression as ExprListExpression;
			int first = m_Next;
			int count = s.m_Expression == null ? 0 : List(list == null ? new Expression[] { s.m_Expression } : list.Expressions);
			int address = m_Address;
			m_Address = s.EndAddress;
			CloseFrom(0);
			Emit(count == 0 ? ROp.Ret0 : ROp.RetN, first, 0, count);
			m_Address = address;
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
				Store(s.m_Names[k], from + k, s.Addresses[3 * k + 2]);
			}
		}

		void CheckGlobal(GlobalStatement s, int name)
		{
			int save = m_Next;
			int value = Symbol(s.m_Names[name], Temporary(), s.Addresses[3 * name]);
			Emit(s.Addresses[3 * name + 1], ROp.GlobalDef, value, 0, 0);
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
				Emit(s.EndAddress, ROp.Ret0, 0, 0, 0);
				return;
			}

			ExprListExpression list = s.m_Expression as ExprListExpression;

			if (list == null || list.Expressions.Length == 1)
			{
				Expression e = list == null ? s.m_Expression : list.Expressions[0];

				if (e is FunctionCallExpression)
					Call((FunctionCallExpression)e, 0, 0, ROp.CallT);
				else if (IsVarArgs(e))
					Emit(s.EndAddress, ROp.RetN, Multi(e, -1, Open), 0, -1);
				else
					Emit(s.EndAddress, ROp.Ret1, Operand(e), 0, 0);

				return;
			}

			int first = m_Next;
			Emit(s.EndAddress, ROp.RetN, first, 0, List(list.Expressions));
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

			if (e == m_Done || (m_Depth >= ChainDepth && b != null && !IsComparison(b.m_Operator)))
				Jump(ref jumps, jumpIf ? ROp.JmpIf : ROp.JmpIfNot, Expr(e, -1), 0);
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

				int address = m_Address;
				m_Address = b.Address;
				Jump(ref jumps, op, l, r);
				m_Address = address;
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
			int r;

			if (e == m_Done)
			{
				r = to >= 0 ? to : m_DoneRegister;
				Move(r, m_DoneRegister);
				m_Done = null;
			}
			else if (m_Depth >= ChainDepth && FirstOperand(e) != null && FirstOperand(e) != m_Done && FirstOperand(FirstOperand(e)) != null)
			{
				r = Chain(e, to);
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
				r = Symbol(((SymbolRefExpression)e).m_Ref, to, e.Address);
			}
			else if (e is IndexExpression)
			{
				IndexExpression i = (IndexExpression)e;
				int save = m_Next;
				int key = 0;
				int table = Table(i, ref key, false);
				m_Next = save;
				r = to >= 0 ? to : Temporary();

				if (IsFieldName(i))
					GetName(i.Address, r, table, false, FieldName(i));
				else
					Emit(i.Address, IsMany(i, false) ? ROp.GetTableM : m_Lua55 ? ROp.GetTableI : ROp.GetTable, r, table, key);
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
				Emit(e.Address, u.m_OpText == "-" ? ROp.Unm : u.m_OpText == "#" ? (m_Lua55 ? ROp.LenI : ROp.Len) : u.m_OpText == "~" ? ROp.BitNot : ROp.Not, r, v, 0);
			}
			else if (e is FunctionCallExpression)
			{
				r = Call((FunctionCallExpression)e, to, 1);
			}
			else if (e is FunctionDefinitionExpression)
			{
				r = to >= 0 ? to : Temporary();
				Emit(e.Address, ROp.Closure, r, 0, 0);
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
				string[] names = Names(constructor);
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
				throw new Unsupported("expression: " + e.GetType().Name);
			}

			m_Depth--;
			return r;
		}

		/// <summary>
		/// What is evaluated first and only once in e, when e is one of many in a chain such as 1 + 2 + 3, x or y or z, a.b.c or f()():
		/// the parser makes those in a loop, as a tree that is as deep as the chain is long.
		/// </summary>
		static Expression FirstOperand(Expression e)
		{
			BinaryOperatorExpression b = e as BinaryOperatorExpression;
			IndexExpression i = e as IndexExpression;
			FunctionCallExpression f = e as FunctionCallExpression;
			Expression first = b != null ? b.m_Exp1 : i != null ? i.m_BaseExp : f != null ? f.m_Function : null;
			return first != null ? Unwrap(first) : null;
		}

		/// <summary>
		/// <see cref="Expr"/> for such a chain, from its first operand on, without a recursion.
		/// </summary>
		int Chain(Expression e, int to)
		{
			var chain = new List<Expression>();

			for (Expression x = e; x != null; x = FirstOperand(x))
				chain.Add(x);

			int register = Temporary();
			m_Done = null;

			// The last one is no operator, and the one before it needs no help.
			for (int k = chain.Count - 2; k >= 0; k--)
			{
				bool last = k == 0 && to >= 0;
				Expr(chain[k], last ? to : register);
				m_Next = register + (last ? 0 : 1);
				m_Done = chain[k];
				m_DoneRegister = register;
			}

			m_Done = null;
			return to >= 0 ? to : register;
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
					Emit(e.PartAddresses[k], ROp.ToStr, from + k, from + k, 0);
			}

			for (int k = 0; k < count && e.m_ConvertLast; k++)
			{
				if (!InterpolatedStringExpression.IsText(e.m_Parts[k]))
					Emit(e.PartAddresses[k], ROp.ToStr, from + k, from + k, 0);
			}

			Emit(e.Address, ROp.JoinStr, to, from, count);
			m_Next = save;
		}

		int Symbol(SymbolRef symbol, int to, int address)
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
			else
				GetName(address, r, symbol.i_Env.i_Index, symbol.i_Env.i_Type == SymbolRefType.Upvalue, symbol.i_Name);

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
					return Concat(e, to);
				case BinaryOperatorExpression.Operator.Add: op = 0; break;
				case BinaryOperatorExpression.Operator.Sub: op = 1; break;
				case BinaryOperatorExpression.Operator.Mul: op = 2; break;
				case BinaryOperatorExpression.Operator.Div: op = 3; break;
				case BinaryOperatorExpression.Operator.Mod: op = 4; break;
				case BinaryOperatorExpression.Operator.Power: op = 5; break;
				case BinaryOperatorExpression.Operator.FloorDiv:
				case BinaryOperatorExpression.Operator.IDiv: op = 6; break;
				case BinaryOperatorExpression.Operator.BAnd: return Bits(e, 0, to);
				case BinaryOperatorExpression.Operator.BOr: return Bits(e, 1, to);
				case BinaryOperatorExpression.Operator.BXor: return Bits(e, 2, to);
				case BinaryOperatorExpression.Operator.Shl: return Bits(e, 3, to);
				case BinaryOperatorExpression.Operator.Shr: return Bits(e, 4, to);
				default: throw new Unsupported("operator " + e.m_Operator);
			}

			if (m_Lua55)
			{
				left = OperandBefore(e.m_Exp1, e.m_Exp2, false);
				right = IsNumeral(e.m_Exp2) && op != 5 && IsNear(e.m_Exp2) ? -1 : Expr(e.m_Exp2, -1);
				m_Next = save;
				int r = to >= 0 ? to : Temporary();
				Arithmetic55(e.Address, op == 5 ? -1 : op == 6 ? 5 : op, r, left, e.m_Exp2, right);
				return r;
			}

			// Only a number is a constant operand, and one of the two.
			bool rightConstant = IsNumber(e.m_Exp2) && IsNear(e.m_Exp2);
			bool leftConstant = !rightConstant && IsNumber(e.m_Exp1) && IsNear(e.m_Exp1);
			left = leftConstant ? Constant(((LiteralExpression)e.m_Exp1).Value) : OperandBefore(e.m_Exp1, e.m_Exp2, false);
			right = rightConstant ? Constant(((LiteralExpression)e.m_Exp2).Value) : Expr(e.m_Exp2, -1);
			m_Next = save;
			int result = to >= 0 ? to : Temporary();
			Emit(e.Address, (ROp)((int)(leftConstant ? ROp.AddKR : rightConstant ? ROp.AddRK : ROp.AddRR) + op), result, left, right);
			return result;
		}

		/// <summary>
		/// a .. b .. c is a .. (b .. c): the operands from left to right, then the operators from the last one to the first. Each says
		/// how many follow, and the engine does them at once. Not a recursion, since a script can put a page of text together in one
		/// expression.
		/// </summary>
		int Concat(BinaryOperatorExpression e, int to)
		{
			var operators = new List<BinaryOperatorExpression>();
			var left = new List<int>();
			var before = new List<int>();
			Expression right = e;

			for (; e != null && e.m_Operator == BinaryOperatorExpression.Operator.StrConcat; e = right as BinaryOperatorExpression)
			{
				operators.Add(e);
				before.Add(m_Next);
				right = Unwrap(e.m_Exp2);
				left.Add(OperandBefore(e.m_Exp1, right));
			}

			int result = Operand(right);

			for (int k = operators.Count - 1; k >= 0; k--)
			{
				m_Next = before[k];
				int r = k == 0 && to >= 0 ? to : Temporary();
				Emit(operators[k].Address, ROp.Concat, r, left[k], result, Math.Min(k, Processor.MaxJoin - 2));
				result = r;
			}

			return result;
		}

		static bool IsNumeral(Expression e)
		{
			LiteralExpression literal = e as LiteralExpression;
			return literal != null && literal.Value.Type == DataType.Number;
		}

		/// <summary>
		/// R(result) = R(left) op value in a Lua 5.5 chunk; <paramref name="op"/> counts from ROp.AddI, -1 is '^', of
		/// floats. <paramref name="right"/> is the register of the value when it has one already.
		/// </summary>
		void Arithmetic55(int address, int op, int result, int left, Expression value, int right = -1)
		{
			bool constant = op >= 0 && IsNumeral(value) && IsNear(value);

			if (constant)
				right = Constant(((LiteralExpression)value).Value);
			else if (right < 0)
				right = Expr(value, Temporary());

			Emit(address, op < 0 ? ROp.PowI : (ROp)((int)(constant ? ROp.AddIK : ROp.AddI) + op), result, left, right);
		}

		int Bits(BinaryOperatorExpression e, int op, int to)
		{
			int save = m_Next;
			int left = OperandBefore(e.m_Exp1, e.m_Exp2, false);
			int right = Expr(e.m_Exp2, -1);
			m_Next = save;
			int r = to >= 0 ? to : Temporary();
			Emit(e.Address, ROp.Bits, r, left, right, op);
			return r;
		}

		int AndOr(BinaryOperatorExpression e, int to)
		{
			bool isOr = e.m_Operator == BinaryOperatorExpression.Operator.Or;
			Expression left = Unwrap(e.m_Exp1);
			BinaryOperatorExpression and = left as BinaryOperatorExpression;
			int save = m_Next;
			int end = -1;

			if (isOr && and != null && left != m_Done && and.m_Operator == BinaryOperatorExpression.Operator.And)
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
			else if (IsTest(e))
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
		string[] Names(TableConstructor e)
		{
			// More of them would make a large frame.
			if (e.m_EvaluateAsWritten || e.m_FieldCount == 0 || e.m_FieldCount > 32 || m_Names.Count > short.MaxValue)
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

			if (names != null)
			{
				int[] hashes = new int[names.Length];

				for (int k = 0; k < names.Length; k++)
				{
					hashes[k] = Interpreter.Table.StringHash(names[k]);
					Expr(e.m_Fields[k].Value, Temporary());
				}

				// The records of a file of data have the same names, one after the other or a few in turn.
				int same = m_Names.Count - 1, last = Math.Max(same - 8, -1), positional = e.m_PositionalValues.Length;

				while (same > last && !(m_Names[same].Positional == positional && names.SequenceEqual(m_Names[same].Keys)))
					same--;

				if (same == last)
				{
					same = m_Names.Count;
					m_Names.Add(new RNames() { Keys = names, Hashes = hashes, Positional = positional });
				}

				Emit(e.m_Fields[names.Length - 1].Address, ROp.NewObject, table, save, same, e.m_Shared ? 1 : 0);
				m_Next = save;
			}
			else
			{
				Emit(e.Address, ROp.NewTable, table, Math.Min(e.m_FieldCount, short.MaxValue), Math.Min(e.m_PositionalValues.Length, short.MaxValue), e.m_Shared ? 1 : 0);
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
				int value = Operand(e.m_Fields[k].Value);

				if (key < 0 && ~key <= sbyte.MaxValue && m_K[~key].Type == DataType.String && m_Keys.Count <= short.MaxValue)
					Emit(e.m_Fields[k].Address, ROp.InitName, table, Cache((string)m_K[~key].Object), value, ~key);
				else
					Emit(e.m_Fields[k].Address, ROp.InitField, table, key, value);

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

				Emit(e.Address, ROp.InitArray, table, first, count, k == values.Length ? 1 : 0);
				m_Next = save;
			}
		}

		void ConstructAsWritten(TableConstructor e, int table)
		{
			int named = e.m_FieldCount;
			Expression[] values = e.m_PositionalValues;
			int[] keys = new int[named], fields = new int[named];
			int positional = 0;
			int from = Temporary(values.Length);
			int count = values.Length;

			// All the values of a last call come after the registers of the others.
			for (int k = 0; k <= named; k++)
			{
				for (int before = k < named ? e.m_Fields[k].PositionalBefore : values.Length; positional < before; positional++)
				{
					if (positional == values.Length - 1 && IsMulti(values[positional]))
					{
						if (k < named)
						{
							// { f(), x = g() } in Lua 5.2: MoonSharp keeps all the values, which Lua does not.
							Emit(ROp.Move, from + positional, Pack(new[] { values[positional] }), 0);
							continue;
						}

						count = -1;
						break;
					}

					Expr(values[positional], from + positional);
				}

				if (k < named)
				{
					keys[k] = Expr(e.m_Fields[k].Key, Temporary());
					fields[k] = Expr(e.m_Fields[k].Value, Temporary());
				}
			}

			int open = count < 0 ? Multi(values[values.Length - 1], -1, Open) : 0;

			for (int k = 0; k < named; k++)
				Emit(e.m_Fields[k].Address, ROp.InitField, table, keys[k], fields[k]);

			if (count < 0)
			{
				if (values.Length > 1)
					Emit(e.Address, ROp.InitArray, table, from, values.Length - 1);

				Emit(e.Address, ROp.InitArray, table, open, -1, 1);
			}
			else if (count > 0)
			{
				Emit(e.Address, ROp.InitArray, table, from, count, 1);
			}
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
				Emit(varArgs.Address + 1, ROp.VarArgTbl, r, varArgs.m_Ref.i_Index, count);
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

				if (m_Keys.Count <= short.MaxValue)
				{
					Emit(e.SelfAddress, ROp.Self, function, o, Cache(e.m_Name));
				}
				else
				{
					Move(self, o);
					GetName(e.SelfAddress, function, self, false, e.m_Name);
				}

				count = 1;
			}

			int listed = List(arguments, true);
			count = listed < 0 ? listed - count : listed + count;

			if (count != (sbyte)count)
			{
				// As if a call had left all of them.
				Emit(ROp.Count, 0, count < 0 ? -1 - count : count, 0, count < 0 ? 1 : 0);
				count = -1;
			}

			if (op == ROp.Call && results == 1 && to < 0)
				to = function;

			if (results == Open)
				to = function;

			Emit(e.Address, op, function, to, results, count);
			m_Next = to == function ? function + 1 : function;
			return to;
		}
	}
}
