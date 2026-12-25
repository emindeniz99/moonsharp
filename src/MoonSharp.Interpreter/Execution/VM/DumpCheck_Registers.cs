using System;
using System.Collections.Generic;

namespace MoonSharp.Interpreter.Execution.VM
{
	// The register code of a dump (RegisterProto.cs), checked like its stack code and after it: a function's register
	// code is taken only when it keeps what Processor_Registers.cs relies on and Tree/RegisterCompiler.cs always keeps.
	//
	// - Every register, constant, upvalue, cache, list of names and jump is one of the function, and every instruction
	//   has the stack instruction of this function that the loop reads for it: the same kind, and not one of a
	//   function inside.
	// - A register is read only when every way to the instruction has written it: a frame is not cleared when a call
	//   starts, so what was never written is what another function left there. A call takes the registers from its
	//   function on; a local is read only between the instructions that its scope names, where a measurement of
	//   the memory keeps it.
	// - What an instruction changes or reads without looking is what it needs: the three numbers of a numeric for,
	//   the table that a constructor made and no instruction has read since, '...' only where it is named, the
	//   iterator of a Luau loop only by the loop, and all the values of a call or '...' only by the instruction
	//   that the compiler puts behind them.
	// - Where a debugger can take a frame over into the stack code (the start of a statement), the frame is what the
	//   check of the stack code found there: as many values above the locals, of the kinds it needs, every local in
	//   scope with a value, and nothing waiting to be closed that the stack code does not know of.
	// - A function that makes a value wait to be closed closes it on every way to a return.
	//
	// One walk over the instructions that a way reaches, and one more from each jump whose target another way had
	// reached with more known: the walks are counted, and a function that needs too many is refused.
	sealed partial class DumpCheck
	{
		// What is known of a register that is not just a value: register << 3 | kind, in the order of the registers.
		const int RUndef = 1;   // no value on some way, or one that must not be read
		const int RNum = 2;     // a number of a numeric for
		const int RTbl = 3;     // the table of a constructor, which nothing has read
		const int RHidden = 4;  // the iterator that ForEachPrep makes for a table
		const int RPacked = 5;  // all the values of a call or '...' as one, which only the instruction it is for can take

		const int OpenValues = 1, OpenLastArgs = 2;

		// What is saved of a way at a jump target, before the marks.
		const int SavedHeader = 4;

		RegisterProto m_P;
		RInstr[] m_R;
		int m_F, m_RLocals, m_RFrame;

		// The way that is walked: the registers from the locals to m_Top have values; m_OpenAt is where all the values of the
		// last instruction start; m_Waits is m_OpenNow for register code.
		int m_Top, m_OpenAt, m_OpenKind, m_Waits;
		int[] m_Marks = new int[16];
		int m_MarkCount;

		// What the edge from the instruction writes: two ranges of registers.
		int m_W1, m_W1End, m_W2, m_W2End;

		int[][] m_Seen;         // per instruction that a jump can reach: the way before it, null when none has come
		bool[] m_IsTarget, m_Dirty;
		bool[] m_ForNumbers;    // per register: one of the three numbers of some numeric for
		int[] m_ScopeOf;        // per local: its scope, or -1
		int[] m_ScopeTop;       // per instruction: the innermost scope that holds it, or -1
		int[] m_ScopeBelow;     // per scope: the scope around it
		int[] m_StatementAt;    // per instruction: the first statement that starts there, or -1
		int[] m_LiveTo;         // per instruction: Processor.LiveRegisters
		int[] m_SiteOf;         // per cache: the field of the stack code that it is for, or -1
		long m_RWork, m_RSaved;
		int[] m_Scratch = new int[32], m_Kept = new int[16];

		Exception RBad(int pc, string message)
		{
			return new ArgumentException(string.Format("register code: {0} at instruction {1} of the function at {2}", message, pc, m_Functions[m_F].Start - m_First));
		}

		Exception RBad(int pc, string message, ROp op)
		{
			return RBad(pc, op.ToString().ToUpperInvariant() + ": " + message);
		}

		// The work and the memory for a function are limited by its length. A function that needs more is refused, with
		// these words: it is never run unchecked, and never without a word as other code than the dump holds.
		Exception TooMuch(int pc)
		{
			string name = null;

			try
			{
				name = m_ByteCode.NameOf(ref m_Code[m_Functions[m_F].Start]);
			}
			catch (Exception)
			{
				// The name is whatever the file says: it can point at nothing.
			}

			return new ArgumentException(string.Format("register code: the function {0} at {1} is too costly to check (instruction {2}); send this script as source",
				name ?? "?", m_Functions[m_F].Start - m_First, pc));
		}

		void RWork(int pc, long units)
		{
			if ((m_RWork -= units) < 0)
				throw TooMuch(pc);
		}

		/// <summary>
		/// Checks the register code that a dump has for the function at <paramref name="meta"/>.
		/// </summary>
		internal void CheckRegisterCode(int meta, RegisterProto p)
		{
			m_F = FunctionAt(meta);
			m_P = p;
			m_R = p.Code;
			m_RLocals = p.Locals;
			m_RFrame = p.FrameSize;

			int n = m_R.Length;
			ref Function fn = ref m_Functions[m_F];

			if (fn.Registers)
				throw RBad(0, "a second one for the function");

			fn.Registers = true;

			// The frame of the register code is the frame of the stack code: a debugger goes from one to the other.
			if (n == 0 || p.Locals != fn.Locals || p.VarArgs != fn.VarArgs || (p.VarArgs >= 0 && p.VarArgs < p.Parameters))
				throw RBad(0, "not the locals of the function");

			// _ENV comes from the first upvalue, where the arguments are put in place (RegisterStart): the short way
			// into a function without '...' does not do it.
			if (p.IsChunk && (fn.Upvalues < 1 || p.VarArgs < 0 || p.Parameters != 0))
				throw RBad(0, "a chunk without _ENV or '...'");

			m_RWork = 64L * (n + p.Scopes.Length + p.Statements.Length) + 4096;
			// What is held at one time, in ints. The most that 234,000 compiled functions needed is 12 for an instruction
			// (long chains of 'or' with calls, where a third of the instructions are the target of a jump).
			m_RSaved = 32L * n + 1024;
			m_ByteCode.Script.ChargeLoad(28L * (n + 1) + 8L * p.Scopes.Length + 4L * (p.Locals + p.Caches.Length) + p.FrameSize);

			m_Seen = new int[n][];
			m_IsTarget = new bool[n];
			m_Dirty = new bool[n];
			m_SiteOf = new int[p.Caches.Length];

			for (int k = 0; k < m_SiteOf.Length; k++)
				m_SiteOf[k] = -1;

			foreach (LuaValue k in p.K)
				if (k.Type == LuaValue.IntegerType && !m_Lua55)
					throw RBad(0, "a constant that no script of this format writes");

			foreach (RNames names in p.Names)
			{
				// The table is made with one entry for each: twice the same name would be two entries.
				var keys = new DataStructs.KeySet<string>();
				RWork(0, names.Keys.Length);

				foreach (string key in names.Keys)
					if (!keys.Add(key))
						throw RBad(0, "a name twice in a constructor");
			}

			// Which registers a for has its three numbers in. Only there is it kept that a constant is a number: a
			// constructor of 6,000 numbers with a condition between them was 6,000 marks at every target of a jump, and
			// its check took 0.7 s where the compiler takes 0.04.
			m_ForNumbers = new bool[m_RFrame + 3];

			foreach (RInstr i in m_R)
				if ((i.Op == ROp.ForPrep || i.Op == ROp.ForLoop || i.Op == ROp.ForLoopI) && i.A >= 0 && i.A < m_RFrame)
					m_ForNumbers[i.A] = m_ForNumbers[i.A + 1] = m_ForNumbers[i.A + 2] = true;

			CheckRegisterJumps(ref fn, n);
			CheckRegisterScopes(n);
			CheckRegisterStatements(ref fn, n);

			// The way into the function: the parameters have their values, '...' its own, a chunk _ENV.
			m_Top = m_RLocals;
			m_OpenAt = m_OpenKind = m_Waits = m_MarkCount = 0;

			for (int s = m_ScopeTop[0]; s >= 0; s = m_ScopeBelow[s])
			{
				int local = p.Scopes[s].Local;

				if (local >= p.Parameters && local != p.VarArgs && !(p.IsChunk && local == 0))
					SetMark(local, RUndef);
			}

			m_Seen[0] = Save(0);
			m_IsTarget[0] = m_Dirty[0] = true;

			List<int> pending = new List<int>();
			pending.Add(0);

			while (pending.Count > 0)
			{
				int pc = pending[pending.Count - 1];
				pending.RemoveAt(pending.Count - 1);

				if (!m_Dirty[pc])
					continue;

				m_Dirty[pc] = false;
				Load(m_Seen[pc]);

				while (true)
				{
					RWork(pc, 1);
					Looked();

					// A checkpoint before the instruction clears what no register code reads any more (ForgetDeadTemporaries).
					CutAt(m_LiveTo[pc]);

					if (m_StatementAt[pc] >= 0)
						CheckHandOver(ref fn, pc, ref p.Statements[m_StatementAt[pc]]);

					m_W1 = m_W1End = m_W2 = m_W2End = 0;

					if (!RegisterStep(ref fn, pc, pending))
						break;

					if (pc + 1 >= n)
						throw RBad(pc, "code that runs past its end");

					Enter(pc, pc + 1);
					pc++;

					if (m_IsTarget[pc])
					{
						if (!Join(pc))
							break;

						m_Dirty[pc] = false;
						Load(m_Seen[pc]);
					}
				}
			}

			m_P = null;
			m_R = null;
			m_Seen = null;
		}

		// ---- what does not depend on the way ----

		void CheckRegisterJumps(ref Function fn, int n)
		{
			for (int pc = 0; pc < n; pc++)
			{
				ROp op = m_R[pc].Op;
				int address = m_P.Stack[pc];

				if (op >= ROp.Trap)
					throw RBad(pc, "an unknown instruction");

				// Errors, tracebacks and what the loop reads for the instruction: its own function's stack code. The body of
				// a lambda starts at the first instruction of its function; what reads an instruction asks for its kind.
				if (address < fn.Start || address > fn.End || m_FunctionOf[address - m_First] != m_F)
					throw RBad(pc, "stack code of another function", op);

				switch (op)
				{
					case ROp.JmpX:
						Target(pc, m_R[pc].Wide, n);
						break;
					case ROp.ForEach:
						Target(pc, pc + 3, n);
						Target(pc, pc + 1 + m_R[pc].C, n);
						break;
					case ROp.Jmp:
					case ROp.JmpIf:
					case ROp.JmpIfNot:
					case ROp.TestSet:
					case ROp.LtJf:
					case ROp.LtJt:
					case ROp.LeJf:
					case ROp.LeJt:
					case ROp.EqJf:
					case ROp.EqJt:
					case ROp.LtIJf:
					case ROp.LtIJt:
					case ROp.LeIJf:
					case ROp.LeIJt:
					case ROp.EqIJf:
					case ROp.EqIJt:
					case ROp.ForPrep:
					case ROp.ForLoop:
					case ROp.ForPrepI:
					case ROp.ForLoopI:
					case ROp.IterTest:
						Target(pc, pc + 1 + m_R[pc].C, n);
						break;
				}
			}
		}

		void Target(int pc, int target, int n)
		{
			if ((uint)target >= (uint)n)
				throw RBad(pc, "a jump out of the function", m_R[pc].Op);

			m_IsTarget[target] = true;
		}

		// The scopes say where a measurement of the memory keeps a local and where a debugger finds it. They lie inside
		// each other and come in the order in which they start, as blocks do.
		void CheckRegisterScopes(int n)
		{
			RScope[] scopes = m_P.Scopes;
			m_ScopeOf = new int[m_RLocals];
			m_ScopeTop = new int[n];
			m_ScopeBelow = new int[scopes.Length];

			for (int k = 0; k < m_RLocals; k++)
				m_ScopeOf[k] = -1;

			int written = 0;

			for (int s = 0; s < scopes.Length; s++)
			{
				RScope scope = scopes[s];

				if (scope.Written < written || scope.Written > scope.From || scope.From > scope.To || scope.From > n || m_ScopeOf[scope.Local] >= 0)
					throw RBad(0, "the scopes of the locals");

				written = scope.Written;
				m_ScopeOf[scope.Local] = s;
				m_ScopeBelow[s] = -1;
			}

			// '...' names a part of the value stack: the stack code must find it wherever a debugger takes over.
			if (m_P.VarArgs >= 0 && (m_ScopeOf[m_P.VarArgs] < 0 || scopes[m_ScopeOf[m_P.VarArgs]].From != 0 || scopes[m_ScopeOf[m_P.VarArgs]].To < n))
				throw RBad(0, "'...' without its scope");

			int next = 0, top = -1;

			for (int pc = 0; pc < n; pc++)
			{
				while (top >= 0 && scopes[top].To <= pc)
					top = m_ScopeBelow[top];

				for (; next < scopes.Length && scopes[next].Written <= pc; next++)
				{
					if (scopes[next].To <= pc)
						continue;

					if (top >= 0 && scopes[next].To > scopes[top].To)
						throw RBad(0, "the scopes of the locals");

					m_ScopeBelow[next] = top;
					top = next;
				}

				m_ScopeTop[pc] = top;
			}
		}

		void CheckRegisterStatements(ref Function fn, int n)
		{
			RStatement[] statements = m_P.Statements;
			m_StatementAt = new int[n];

			for (int pc = 0; pc < n; pc++)
				m_StatementAt[pc] = -1;

			int last = 0;

			for (int k = 0; k < statements.Length; k++)
			{
				int pc = statements[k].Pc, address = statements[k].Address;

				if (pc < last || pc >= n || address <= fn.Start + 1 || address > fn.End || m_FunctionOf[address - m_First] != m_F)
					throw RBad(0, "the starts of the statements");

				last = pc;

				// The loop takes the first one that starts at an instruction.
				if (m_StatementAt[pc] < 0)
					m_StatementAt[pc] = k;
			}

			// Processor.LiveRegisters for each instruction, which would look at the statements anew.
			m_LiveTo = new int[n];

			for (int pc = 0, next = 0, live = m_RLocals; pc < n; pc++)
			{
				for (; next < statements.Length && statements[next].Pc == pc; next++)
					live = m_RLocals + statements[next].Temporaries;

				m_LiveTo[pc] = live;
				live = Math.Max(live, Processor.ResultEnd(ref m_R[pc], m_RFrame));
			}
		}

		bool IsKept(int local, int pc)
		{
			int s = m_ScopeOf[local];
			return s >= 0 && m_P.Scopes[s].Written <= pc && pc < m_P.Scopes[s].To;
		}

		// ---- the way ----

		int FindMark(int register)
		{
			int low = 0, high = m_MarkCount - 1;

			while (low <= high)
			{
				int middle = (low + high) >> 1;
				int r = m_Marks[middle] >> 3;

				if (r == register)
					return middle;

				if (r < register)
					low = middle + 1;
				else
					high = middle - 1;
			}

			return -1;
		}

		int KindOf(int register)
		{
			int k = FindMark(register);
			return k < 0 ? 0 : m_Marks[k] & 7;
		}

		void SetMark(int register, int kind)
		{
			int k = 0;

			while (k < m_MarkCount && (m_Marks[k] >> 3) < register)
				k++;

			bool found = k < m_MarkCount && (m_Marks[k] >> 3) == register;

			if (kind == 0)
			{
				if (found)
				{
					Array.Copy(m_Marks, k + 1, m_Marks, k, m_MarkCount - k - 1);
					m_MarkCount--;
				}

				return;
			}

			if (!found)
			{
				if (m_MarkCount == m_Marks.Length)
				{
					m_ByteCode.Script.ChargeLoad(4L * m_MarkCount);
					Array.Resize(ref m_Marks, m_MarkCount * 2);
				}

				Array.Copy(m_Marks, k, m_Marks, k + 1, m_MarkCount - k);
				m_MarkCount++;
			}

			m_Marks[k] = register << 3 | kind;
		}

		// The registers from one on have no value any more: a call has its frame there.
		void CutAt(int register)
		{
			if (m_Top > register)
				m_Top = register;

			while (m_MarkCount > 0 && (m_Marks[m_MarkCount - 1] >> 3) >= register)
				m_MarkCount--;
		}

		int[] Save(int pc)
		{
			if ((m_RSaved -= SavedHeader + m_MarkCount) < 0)
				throw TooMuch(pc);

			m_ByteCode.Script.ChargeLoad(24 + 4L * (SavedHeader + m_MarkCount));
			int[] saved = new int[SavedHeader + m_MarkCount];
			saved[0] = m_Top;
			saved[1] = m_OpenAt;
			saved[2] = m_OpenKind;
			saved[3] = m_Waits;
			Array.Copy(m_Marks, 0, saved, SavedHeader, m_MarkCount);
			return saved;
		}

		void Load(int[] saved)
		{
			m_Top = saved[0];
			m_OpenAt = saved[1];
			m_OpenKind = saved[2];
			m_Waits = saved[3];
			m_MarkCount = saved.Length - SavedHeader;

			if (m_MarkCount > m_Marks.Length)
			{
				m_ByteCode.Script.ChargeLoad(4L * m_MarkCount);
				m_Marks = new int[m_MarkCount * 2];
			}

			Array.Copy(saved, SavedHeader, m_Marks, 0, m_MarkCount);
		}

		bool Writes(int register)
		{
			return (register >= m_W1 && register < m_W1End) || (register >= m_W2 && register < m_W2End);
		}

		// The way goes from one instruction to another: a local whose scope starts between them has the value that
		// the first one wrote, or none, and a mark of a local that is out of scope there goes.
		void Enter(int from, int to)
		{
			if (m_ScopeTop[to] == m_ScopeTop[from])
				return;

			RWork(from, 1 + (m_MarkCount >> 4));

			for (int k = m_MarkCount - 1; k >= 0; k--)
			{
				int local = m_Marks[k] >> 3;

				if (local >= m_RLocals)
					continue;

				if (!IsKept(local, to))
					SetMark(local, 0);
				else if (!IsKept(local, from) && !Writes(local))
					m_Marks[k] = local << 3 | RUndef;
			}

			for (int s = m_ScopeTop[to]; s >= 0; s = m_ScopeBelow[s])
			{
				RScope scope = m_P.Scopes[s];

				if (scope.Written <= from && from < scope.To)
					break;

				RWork(from, 1);

				if (!Writes(scope.Local))
					SetMark(scope.Local, RUndef);
			}
		}

		// What two ways leave of a register that both know something of.
		static int Both(int a, int b)
		{
			if (a == b)
				return a;

			return a == RUndef || b == RUndef || a >= RHidden || b >= RHidden ? RUndef : 0;
		}

		// The way arrives at a jump target. False when what is known there stays as it was.
		bool Join(int pc)
		{
			int[] seen = m_Seen[pc];

			if (seen == null)
			{
				m_Seen[pc] = Save(pc);
				return true;
			}

			RWork(pc, 1 + ((m_MarkCount + seen.Length) >> 4));

			// What both ways know: the fewer registers, the values of the last instruction only where both have the same,
			// and what waits to be closed on either.
			int top = Math.Min(m_Top, seen[0]);
			bool open = m_OpenKind == seen[2] && m_OpenAt == seen[1];
			int waits = m_Waits == 0 ? seen[3] : seen[3] == 0 ? m_Waits : Math.Min(m_Waits, seen[3]);

			if (m_Scratch.Length < m_MarkCount + seen.Length)
				m_Scratch = new int[2 * (m_MarkCount + seen.Length)];

			int[] merged = m_Scratch;
			int count = 0, a = 0, b = SavedHeader;

			while (a < m_MarkCount || b < seen.Length)
			{
				int ra = a < m_MarkCount ? m_Marks[a] >> 3 : int.MaxValue;
				int rb = b < seen.Length ? seen[b] >> 3 : int.MaxValue;
				int register = Math.Min(ra, rb);
				int kind = Both(ra == register ? m_Marks[a++] & 7 : 0, rb == register ? seen[b++] & 7 : 0);

				if (kind != 0 && (register < m_RLocals || register < top))
					merged[count++] = register << 3 | kind;
			}

			bool same = top == seen[0] && (open || seen[2] == 0) && waits == seen[3] && count == seen.Length - SavedHeader;

			for (int k = 0; same && k < count; k++)
				same = merged[k] == seen[SavedHeader + k];

			if (same)
				return false;

			m_Top = top;
			m_OpenKind = open ? m_OpenKind : 0;
			m_OpenAt = open ? m_OpenAt : 0;
			m_Waits = waits;

			if (count > m_Marks.Length)
				m_Marks = new int[count * 2];

			Array.Copy(merged, 0, m_Marks, 0, count);
			m_MarkCount = count;

			// One state is kept for an instruction: the budget is for what is held, the work has its own.
			m_RSaved += seen.Length;
			m_Seen[pc] = Save(pc);
			return true;
		}

		// The way of a jump: what the instruction writes when it jumps is written, the rest of the way stays as it is.
		void Jump(int pc, int target, List<int> pending, int wrote = 0, int count = 0)
		{
			RWork(pc, 1 + (m_MarkCount >> 4));

			if (m_Kept.Length < m_MarkCount)
				m_Kept = new int[m_MarkCount * 2];

			int top = m_Top, openAt = m_OpenAt, openKind = m_OpenKind, waits = m_Waits, marks = m_MarkCount;
			int w1 = m_W1, w1End = m_W1End, w2 = m_W2, w2End = m_W2End;
			Array.Copy(m_Marks, 0, m_Kept, 0, marks);
			m_W1 = m_W1End = m_W2 = m_W2End = 0;

			for (int k = 0; k < count; k++)
				Write(pc, wrote + k);

			Enter(pc, target);

			if (Join(target))
			{
				m_Dirty[target] = true;
				pending.Add(target);
			}

			if (m_Marks.Length < marks)
				m_Marks = new int[marks * 2];

			Array.Copy(m_Kept, 0, m_Marks, 0, marks);
			m_MarkCount = marks;
			m_Top = top;
			m_OpenAt = openAt;
			m_OpenKind = openKind;
			m_Waits = waits;
			m_W1 = w1;
			m_W1End = w1End;
			m_W2 = w2;
			m_W2End = w2End;
		}

		int Register(int pc, int register)
		{
			if ((uint)register >= (uint)m_RFrame)
				throw RBad(pc, "a register the function does not have", m_R[pc].Op);

			return register;
		}

		// A register whose value the instruction takes. With <paramref name="hidden"/> it can be the iterator of a loop.
		void Read(int pc, int register, bool hidden = false)
		{
			Register(pc, register);

			if (register < m_RLocals)
			{
				if (register == m_P.VarArgs)
					throw RBad(pc, "'...' as one value", m_R[pc].Op);

				if (!IsKept(register, pc))
					throw RBad(pc, "a local outside its scope", m_R[pc].Op);
			}
			else if (register >= m_Top)
			{
				throw RBad(pc, "a register without a value", m_R[pc].Op);
			}

			int k = FindMark(register);

			if (k < 0)
				return;

			int kind = m_Marks[k] & 7;

			if (kind == RUndef || kind == RPacked || (kind == RHidden && !hidden))
				throw RBad(pc, kind == RUndef ? "a register without a value" : kind == RPacked ? "takes several values as one" : "takes the iterator of a loop", m_R[pc].Op);

			// A table that an instruction has seen can have a metatable: a constructor writes past it.
			if (kind == RTbl)
				SetMark(register, 0);
		}

		void ReadMany(int pc, int first, int count)
		{
			if (count < 0 || first < 0 || first + count > m_RFrame)
				throw RBad(pc, "registers the function does not have", m_R[pc].Op);

			RWork(pc, count);

			for (int k = 0; k < count; k++)
				Read(pc, first + k);
		}

		// A register, or the constant ~x.
		void ReadRK(int pc, int x)
		{
			if (x >= 0)
				Read(pc, x);
			else if (~x >= m_P.K.Length)
				throw RBad(pc, "a constant the function does not have", m_R[pc].Op);
		}

		void Constant(int pc, int index, bool number = false)
		{
			if ((uint)index >= (uint)m_P.K.Length || (number && m_P.K[index].Type != DataType.Number))
				throw RBad(pc, number ? "not a number of the function" : "a constant the function does not have", m_R[pc].Op);
		}

		void Upvalue(ref Function fn, int pc, int index)
		{
			if ((uint)index >= (uint)fn.Upvalues)
				throw RBad(pc, "an upvalue the function does not have", m_R[pc].Op);
		}

		void Write(int pc, int register, int kind = 0)
		{
			Register(pc, register);

			if (register == m_P.VarArgs)
				throw RBad(pc, "a store into '...'", m_R[pc].Op);

			if (register >= m_RLocals && register >= m_Top)
			{
				RWork(pc, register - m_Top);

				for (int k = m_Top; k < register; k++)
					SetMark(k, RUndef);

				m_Top = register + 1;
			}

			SetMark(register, kind);

			if (m_W1End == m_W1)
			{
				m_W1 = register;
				m_W1End = register + 1;
			}
			else if (register == m_W1End)
			{
				m_W1End++;
			}
			else if (m_W2End == m_W2)
			{
				m_W2 = register;
				m_W2End = register + 1;
			}
			else if (register == m_W2End)
			{
				m_W2End++;
			}
			else
			{
				throw RBad(pc, "writes more than the check follows", m_R[pc].Op);
			}
		}

		void WriteMany(int pc, int first, int count)
		{
			if (count < 0 || first < 0 || first + count > m_RFrame)
				throw RBad(pc, "registers the function does not have", m_R[pc].Op);

			RWork(pc, count);

			for (int k = 0; k < count; k++)
				Write(pc, first + k);
		}

		void Require(int pc, int register, int kind, string message)
		{
			Register(pc, register);

			if ((register < m_RLocals ? !IsKept(register, pc) : register >= m_Top) || KindOf(register) != kind)
				throw RBad(pc, message, m_R[pc].Op);
		}

		// The instruction leaves all its values from a register on, above everything that is in use.
		void Leaves(int pc, int register, int kind)
		{
			if (register < m_RLocals || register >= m_RFrame)
				throw RBad(pc, "values where the locals are", m_R[pc].Op);

			CutAt(register);
			m_OpenAt = register;
			m_OpenKind = kind;
		}

		void Takes(int pc, int register, int openAt, int openKind, bool lastArgs = false)
		{
			if (openAt != register || (openKind != OpenValues && !(lastArgs && openKind == OpenLastArgs)))
				throw RBad(pc, "takes values that the instruction before it did not leave there", m_R[pc].Op);
		}

		// The key t[f()]: the values where they are, or with N = 1 as one.
		void ReadKeys(int pc, int register, int openAt, int openKind)
		{
			if ((uint)m_R[pc].N > 1u)
				throw RBad(pc, "unknown kind", m_R[pc].Op);

			if (m_R[pc].N == 0)
				Takes(pc, register, openAt, openKind);
			else
				Require(pc, register, RPacked, "not several values as one");
		}

		void Opened(int key)
		{
			m_Waits = m_Waits == 0 ? key + 1 : Math.Min(m_Waits, key + 1);
		}

		// The stack instruction that the loop reads for the register instruction.
		OpCode StackOp(ref Function fn, int pc, int step = 0)
		{
			int address = m_P.Stack[pc] + step;

			if (address > m_Last)
				return OpCode.Invalid;

			return m_FunctionOf[address - m_First] == m_F ? Op(ref fn, address) : OpCode.Invalid;
		}

		static bool IsIndex(OpCode op)
		{
			return op == OpCode.Index || op == OpCode.IndexN || op == OpCode.IndexL;
		}

		static bool IsIndexSet(OpCode op)
		{
			return op == OpCode.IndexSet || op == OpCode.IndexSetN || op == OpCode.IndexSetL;
		}

		// The instruction reads or writes a field: the stack instruction that does it for a value that is no plain table.
		void Field(ref Function fn, int pc, bool sets, int cache = int.MinValue)
		{
			OpCode op = StackOp(ref fn, pc);

			if (sets ? !IsIndexSet(op) : !IsIndex(op))
				throw RBad(pc, "not the stack instruction that does the same", m_R[pc].Op);

			if (cache != int.MinValue)
				Cache(pc, cache, true);
		}

		// A cache is for one field of the stack code, whose name it takes.
		void Cache(int pc, int cache, bool named)
		{
			int site = m_Code[m_P.Stack[pc]].Ref;

			if ((uint)cache >= (uint)m_SiteOf.Length || m_ByteCode.Fields == null || (uint)site >= (uint)m_ByteCode.Fields.Length
				|| (named && (m_ByteCode.Fields[site].Key == null || m_ByteCode.Fields[site].Key.Type != DataType.String))
				|| (m_SiteOf[cache] >= 0 && m_SiteOf[cache] != site))
				throw RBad(pc, "not the field of the stack code", m_R[pc].Op);

			m_SiteOf[cache] = site;
		}

		void Returns(ref Function fn, int pc)
		{
			if (m_Waits != 0)
				throw RBad(pc, "a value still waits to be closed", m_R[pc].Op);

			// The loop looks for the Ret of the stack code at the instruction, or behind its call.
			if (StackOp(ref fn, pc) != OpCode.Ret && !(IsCall(StackOp(ref fn, pc)) && StackOp(ref fn, pc, 1) == OpCode.Ret))
				throw RBad(pc, "not a return of the stack code", m_R[pc].Op);
		}

		// The function and the arguments of a call. Its frame takes the registers from the function on.
		void CallOf(ref Function fn, int pc, int openAt, int openKind)
		{
			ref RInstr i = ref m_R[pc];

			if (i.A < m_RLocals)
				throw RBad(pc, "a call where the locals are", i.Op);

			Read(pc, i.A, i.Op == ROp.IterCall);

			if (i.N >= 0)
			{
				ReadMany(pc, i.A + 1, i.N);
			}
			else
			{
				ReadMany(pc, i.A + 1, -1 - i.N);
				Takes(pc, i.A - i.N, openAt, openKind, true);
			}

			OpCode op = StackOp(ref fn, pc);

			if (i.Op == ROp.IterCall ? op != OpCode.IterCall : op != OpCode.Call && op != OpCode.ThisCall)
				throw RBad(pc, "not a call of the stack code", i.Op);

			CutAt(i.A);
		}

		// One instruction: what it reads and writes on the way to the next one. False when the next one does not follow it.
		bool RegisterStep(ref Function fn, int pc, List<int> pending)
		{
			ref RInstr i = ref m_R[pc];
			ROp op = i.Op;
			int to = pc + 1 + i.C; // of a jump
			int openAt = m_OpenAt, openKind = m_OpenKind;
			m_OpenAt = m_OpenKind = 0;

			if (op >= ROp.AddI && op <= ROp.GlobalDef ? !m_Lua55 : m_Lua55 && (op == ROp.ForPrep || op == ROp.ForLoop))
				throw RBad(pc, "not an instruction of this format", op);

			if ((op == ROp.FloorDivRR || op == ROp.FloorDivRK || op == ROp.FloorDivKR || op == ROp.ToStr || op == ROp.JoinStr) && !m_Luau)
				throw RBad(pc, "not an instruction of this format", op);

			switch (op)
			{
				case ROp.Move:
				case ROp.Unm:
				case ROp.Not:
				case ROp.Len:
				case ROp.LenI:
				case ROp.BitNot:
				case ROp.ToStr:
					Read(pc, i.B);
					Write(pc, i.A);
					return true;
				case ROp.LoadK:
					Constant(pc, i.B);
					Write(pc, i.A);
					return true;
				case ROp.LoadN:
				case ROp.LoadKX:
					{
						int constant = op == ROp.LoadN ? i.B : i.Wide;
						Constant(pc, constant, op == ROp.LoadN);

						// The limit, the step or the first value of a for: a temporary. Anywhere else, and in a local, it is
						// just a value.
						Write(pc, i.A, m_P.K[constant].Type == DataType.Number && i.A >= m_RLocals && i.A < m_ForNumbers.Length && m_ForNumbers[i.A] ? RNum : 0);
					}
					return true;
				case ROp.LoadNil:
					Write(pc, i.A);
					return true;
				case ROp.GetUpval:
					Upvalue(ref fn, pc, i.B);
					Write(pc, i.A);
					return true;
				case ROp.SetUpval:
					ReadRK(pc, i.A);
					Upvalue(ref fn, pc, i.B);
					return true;
				case ROp.GetTabUp:
					Upvalue(ref fn, pc, i.B);
					Field(ref fn, pc, false, i.C);
					Write(pc, i.A);
					return true;
				case ROp.SetTabUp:
					Upvalue(ref fn, pc, i.A);
					ReadRK(pc, i.C);
					Field(ref fn, pc, true, i.B);
					return true;
				case ROp.GetField:
					Read(pc, i.B);
					Field(ref fn, pc, false, i.C);
					Write(pc, i.A);
					return true;
				case ROp.SetField:
					Read(pc, i.A);
					ReadRK(pc, i.C);
					Field(ref fn, pc, true, i.B);
					return true;
				case ROp.GetTable:
				case ROp.GetTableI:
					Read(pc, i.B);
					ReadRK(pc, i.C);
					Field(ref fn, pc, false);
					Write(pc, i.A);
					return true;
				case ROp.SetTable:
				case ROp.SetTableI:
					Read(pc, i.A);
					ReadRK(pc, i.B);
					ReadRK(pc, i.C);
					Field(ref fn, pc, true);
					return true;
				case ROp.GetTableM:
					Read(pc, i.B);
					ReadKeys(pc, i.C, openAt, openKind);
					Field(ref fn, pc, false);
					Write(pc, i.A);
					return true;
				case ROp.SetTableM:
					Read(pc, i.A);
					ReadRK(pc, i.C);
					ReadKeys(pc, i.B, openAt, openKind);
					Field(ref fn, pc, true);
					return true;
				case ROp.Self:
					Read(pc, i.B);
					Field(ref fn, pc, false, i.C);
					Write(pc, i.A);
					Write(pc, i.A + 1);
					return true;

				case ROp.AddRR:
				case ROp.SubRR:
				case ROp.MulRR:
				case ROp.DivRR:
				case ROp.ModRR:
				case ROp.PowRR:
				case ROp.FloorDivRR:
				case ROp.AddI:
				case ROp.SubI:
				case ROp.MulI:
				case ROp.DivI:
				case ROp.ModI:
				case ROp.FloorDivI:
				case ROp.PowI:
					Read(pc, i.B);
					Read(pc, i.C);
					Write(pc, i.A);
					return true;
				case ROp.Bits:
					if ((uint)i.N > 4u)
						throw RBad(pc, "unknown kind", op);

					goto case ROp.PowI;
				case ROp.AddRK:
				case ROp.SubRK:
				case ROp.MulRK:
				case ROp.DivRK:
				case ROp.ModRK:
				case ROp.PowRK:
				case ROp.FloorDivRK:
					// The loop adds the number of the constant without a look at what it is.
					Read(pc, i.B);
					Constant(pc, i.C, true);
					Write(pc, i.A);
					return true;
				case ROp.AddKR:
				case ROp.SubKR:
				case ROp.MulKR:
				case ROp.DivKR:
				case ROp.ModKR:
				case ROp.PowKR:
				case ROp.FloorDivKR:
					Constant(pc, i.B, true);
					Read(pc, i.C);
					Write(pc, i.A);
					return true;
				case ROp.AddIK:
				case ROp.SubIK:
				case ROp.MulIK:
				case ROp.DivIK:
				case ROp.ModIK:
				case ROp.FloorDivIK:
					Read(pc, i.B);
					Constant(pc, i.C);
					Write(pc, i.A);
					return true;
				case ROp.Concat:
					ReadRK(pc, i.B);
					ReadRK(pc, i.C);

					// With N the loop joins this and the next N at once: it takes their left operands now, reads no opcode
					// and writes the last result alone. So they are Concats that pass on the result of the one before, their
					// left operands have values here and are no result of the join. Their own N is for a join that starts
					// at them, and is proved when the way comes to them.
					if (i.N != 0)
					{
						if ((uint)i.N > Processor.MaxJoin - 2 || pc + i.N >= m_R.Length)
							throw RBad(pc, "a join of more than it has", i.Op);

						for (int k = 1; k <= i.N; k++)
						{
							RInstr next = m_R[pc + k];

							if (next.Op != ROp.Concat || next.C != m_R[pc + k - 1].A)
								throw RBad(pc, "a join with what is no part of it", i.Op);

							for (int before = 0; before < k; before++)
							{
								if (next.B == m_R[pc + before].A)
									throw RBad(pc, "a join that reads its own result", i.Op);
							}

							ReadRK(pc, next.B);
						}
					}

					Write(pc, i.A);

					// The result of the part before is written only when the join is done piece by piece.
					if (pc > 0 && m_R[pc - 1].Op == ROp.Concat && m_R[pc - 1].N != 0 && m_R[pc - 1].A != i.A
						&& (m_R[pc - 1].A < m_RLocals || m_R[pc - 1].A < m_Top))
						SetMark(m_R[pc - 1].A, RUndef);

					return true;
				case ROp.JoinStr:
					// Without values the loop would make a string of whatever lies on top of the value stack.
					if (i.C < 1)
						throw RBad(pc, "no values", i.Op);

					ReadMany(pc, i.B, i.C);
					Write(pc, i.A);
					return true;

				case ROp.Jmp:
					Jump(pc, to, pending);
					return false;
				case ROp.JmpX:
					Jump(pc, i.Wide, pending);
					return false;
				case ROp.JmpIf:
				case ROp.JmpIfNot:
					Read(pc, i.A);
					Jump(pc, to, pending);
					return true;
				case ROp.TestSet:
					Read(pc, i.B);
					Register(pc, i.A);
					Jump(pc, to, pending, i.A, 1);
					return true;
				case ROp.LtJf:
				case ROp.LtJt:
				case ROp.LeJf:
				case ROp.LeJt:
				case ROp.EqJf:
				case ROp.EqJt:
				case ROp.LtIJf:
				case ROp.LtIJt:
				case ROp.LeIJf:
				case ROp.LeIJt:
				case ROp.EqIJf:
				case ROp.EqIJt:
					ReadRK(pc, i.A);
					ReadRK(pc, i.B);
					Jump(pc, to, pending);
					return true;

				case ROp.ForNum:
					if (i.B < 1 || i.B > 3)
						throw RBad(pc, "unknown kind", op);

					// To a number where it is.
					Read(pc, i.A);
					Write(pc, i.A, RNum);
					return true;
				case ROp.ForPrep:
					// The loop compares and adds the three without a look at what they are.
					for (int k = 0; k < 3; k++)
						Require(pc, i.A + k, RNum, "not the three numbers of a for");

					Register(pc, i.B);
					Jump(pc, to, pending);
					Write(pc, i.B);
					return true;
				case ROp.ForLoop:
				case ROp.ForLoopI:
					for (int k = 0; k < 3; k++)
						Require(pc, i.A + k, RNum, "not the three numbers of a for");

					Register(pc, i.B);
					Jump(pc, to, pending, i.B, 1);
					return true;
				case ROp.ForPrepI:
					// ExecForPrep makes the three what ForLoopI changes where they are.
					ReadMany(pc, i.A, 3);
					Register(pc, i.B);

					for (int k = 0; k < 3; k++)
						Write(pc, i.A + k, RNum);

					Jump(pc, to, pending);
					Write(pc, i.B);
					return true;

				case ROp.ForEachPrep:
					{
						if ((uint)i.N > 1u || (i.N == 1 && !m_Luau))
							throw RBad(pc, "not an instruction of this format", op);

						if (StackOp(ref fn, pc) != (i.N == 1 ? OpCode.IterPrepLuau : OpCode.IterPrep))
							throw RBad(pc, "not the stack instruction that does the same", op);

						ReadMany(pc, i.A, 3);
						Write(pc, i.A, i.N == 1 ? RHidden : 0);
						Write(pc, i.A + 1);
						Write(pc, i.A + 2);

						// What __iter gives to close waits under the key of the ToClose before the stack instruction.
						if (m_Lua55 && StackOp(ref fn, pc, -1) == OpCode.ToClose)
							Opened(m_Code[m_P.Stack[pc] - 1].NumVal);
					}
					return true;
				case ROp.ForEach:
					{
						// The short way of a step goes past the two instructions that call any other iterator.
						int variables = m_R[pc + 1].C;

						if (i.N < 1 || i.N != Math.Min(variables, RInstr.ManyVariables) || m_R[pc + 1].Op != ROp.IterCall || m_R[pc + 1].A != i.A + 3 || m_R[pc + 1].B != i.B
							|| m_R[pc + 1].N != 2 || m_R[pc + 2].Op != ROp.IterTest || m_R[pc + 2].A != i.A || m_R[pc + 2].B != i.B)
							throw RBad(pc, "without the call of its iterator", op);

						Read(pc, i.A, true);
						Read(pc, i.A + 1);
						Read(pc, i.A + 2);
						Register(pc, i.A + 5);

						bool hidden = KindOf(i.A) == RHidden;

						if (i.B < 0 || i.B + variables > m_RFrame)
							throw RBad(pc, "registers the function does not have", op);

						RWork(pc, variables);
						Jump(pc, pc + 3, pending, i.B, variables);
						Jump(pc, to, pending);
						Write(pc, i.A + 3, hidden ? RHidden : 0);
						Write(pc, i.A + 4);
						Write(pc, i.A + 5);
					}
					return true;
				case ROp.IterCall:
					if (pc == 0 || m_R[pc - 1].Op != ROp.ForEach || m_R[pc - 1].A + 3 != i.A || m_R[pc - 1].B != i.B || m_R[pc - 1].N != Math.Min(i.C, RInstr.ManyVariables) || i.N != 2)
						throw RBad(pc, "the call of an iterator outside its loop", op);

					CallOf(ref fn, pc, openAt, openKind);
					WriteMany(pc, i.B, i.C);
					return true;
				case ROp.IterTest:
					Read(pc, i.B);
					Register(pc, i.A + 2);
					Jump(pc, to, pending);
					Write(pc, i.A + 2);
					return true;

				case ROp.Call:
					CallOf(ref fn, pc, openAt, openKind);

					if (i.C >= 0)
						WriteMany(pc, i.B, i.C);
					else if (i.C == -1)
						Leaves(pc, i.A, OpenValues);
					else
						throw RBad(pc, "a negative count", op);

					return true;
				case ROp.CallT:
					CallOf(ref fn, pc, openAt, openKind);
					Returns(ref fn, pc);

					if (StackOp(ref fn, pc, 1) != OpCode.Ret)
						throw RBad(pc, "not a return of the stack code", op);

					return false;
				case ROp.Ret0:
					Returns(ref fn, pc);
					return false;
				case ROp.Ret1:
					ReadRK(pc, i.A);
					Returns(ref fn, pc);
					return false;
				case ROp.RetN:
					if (i.C >= 0)
					{
						ReadMany(pc, i.A, i.C);
					}
					else
					{
						ReadMany(pc, i.A, -1 - i.C);
						Takes(pc, i.A - 1 - i.C, openAt, openKind);
					}

					Returns(ref fn, pc);
					return false;

				case ROp.Closure:
					{
						if (StackOp(ref fn, pc) != OpCode.Closure)
							throw RBad(pc, "not the stack instruction that does the same", op);

						// The function shares the locals that it names: each has a value, its own.
						SymbolRef[] upvalues = m_ByteCode.SymbolLists[m_Code[m_P.Stack[pc]].Ref];
						RWork(pc, upvalues.Length);

						foreach (SymbolRef s in upvalues)
							if (s.i_Type == SymbolRefType.Local)
								Read(pc, s.i_Index);

						Write(pc, i.A);
					}
					return true;
				case ROp.Close:
					if (i.A < 0 || i.A > m_RFrame)
						throw RBad(pc, "a register the function does not have", op);

					return true;
				case ROp.NewTable:
					if (i.B < 0 || i.C < 0 || (uint)i.N > 1u)
						throw RBad(pc, "a negative count", op);

					Write(pc, i.A, RTbl);
					return true;
				case ROp.NewObject:
					if ((uint)i.C >= (uint)m_P.Names.Length || (uint)i.N > 1u)
						throw RBad(pc, "names the function does not have", op);

					ReadMany(pc, i.B, m_P.Names[i.C].Keys.Length);
					Write(pc, i.A, RTbl);
					return true;
				case ROp.InitField:
					// Without metamethods: only into the table that the constructor made.
					Require(pc, i.A, RTbl, "not the table of a constructor");
					ReadRK(pc, i.B);
					ReadRK(pc, i.C);

					if (StackOp(ref fn, pc) != OpCode.TblInitN || m_ByteCode.Fields == null || (uint)m_Code[m_P.Stack[pc]].Ref >= (uint)m_ByteCode.Fields.Length)
						throw RBad(pc, "not the stack instruction that does the same", op);

					m_OpenAt = openAt;
					m_OpenKind = openKind;
					return true;
				case ROp.InitName:
					Require(pc, i.A, RTbl, "not the table of a constructor");
					ReadRK(pc, i.C);

					if (i.N < 0 || i.N >= m_P.K.Length || m_P.K[i.N].Type != DataType.String || StackOp(ref fn, pc) != OpCode.TblInitN)
						throw RBad(pc, "not a name of the function", op);

					Cache(pc, i.B, false);
					m_OpenAt = openAt;
					m_OpenKind = openKind;
					return true;
				case ROp.InitArray:
					Require(pc, i.A, RTbl, "not the table of a constructor");

					if ((uint)i.N > 1u)
						throw RBad(pc, "unknown kind", op);

					if (i.C >= 0)
					{
						// { f(), x = g() }: the last of the last ones can be a Pack.
						bool packed = i.N == 1 && i.C > 0 && KindOf(i.B + i.C - 1) == RPacked;

						ReadMany(pc, i.B, packed ? i.C - 1 : i.C);
						m_OpenAt = openAt;
						m_OpenKind = openKind;
					}
					else
					{
						ReadMany(pc, i.B, -1 - i.C);
						Takes(pc, i.B - 1 - i.C, openAt, openKind);
					}

					return true;

				case ROp.VarArg:
					if (i.B != m_P.VarArgs)
						throw RBad(pc, "not '...'", op);

					if (i.C >= 0)
						WriteMany(pc, i.A, i.C);
					else if (i.C == -1)
						Leaves(pc, i.A, OpenValues);
					else
						throw RBad(pc, "a negative count", op);

					return true;
				case ROp.Open:
					if (i.B < 0 || (uint)i.N > 1u)
						throw RBad(pc, "a negative count", op);

					ReadMany(pc, i.A, i.B);

					if (i.N == 1)
						Takes(pc, i.A + i.B, openAt, openKind);

					Leaves(pc, i.A, OpenValues);
					return true;
				case ROp.Pack:
					Takes(pc, i.B, openAt, openKind);

					if (i.A < m_RLocals)
						throw RBad(pc, "values where the locals are", op);

					Write(pc, i.A, RPacked);
					return true;
				case ROp.LastArgs:
					if (i.B != m_P.VarArgs)
						throw RBad(pc, "not '...'", op);

					// '...' itself, for the call that follows and for nothing else.
					Leaves(pc, i.A, OpenLastArgs);
					return true;
				case ROp.VarArgTbl:
					{
						// The stack instruction says which of the two it is.
						if (StackOp(ref fn, pc) != OpCode.VarArgTbl || m_Code[m_P.Stack[pc]].NumVal != i.N || (uint)i.N > 1u)
							throw RBad(pc, "not the stack instruction that does the same", op);

						if (i.N == 1 && i.B != m_P.VarArgs)
							throw RBad(pc, "not '...'", op);

						if (i.N == 0)
							Read(pc, i.B);

						if (i.C >= 0)
							WriteMany(pc, i.A, i.C);
						else if (i.C == -1)
							Leaves(pc, i.A, OpenValues);
						else
							throw RBad(pc, "a negative count", op);
					}
					return true;
				case ROp.GlobalDef:
					Read(pc, i.A);

					if (StackOp(ref fn, pc) != OpCode.GlobalDef)
						throw RBad(pc, "not the stack instruction that does the same", op);

					return true;
				case ROp.ToClose:
					Read(pc, i.A);

					// It has the key and the name.
					if (StackOp(ref fn, pc) != OpCode.ToClose)
						throw RBad(pc, "not the stack instruction that does the same", op);

					Opened(m_Code[m_P.Stack[pc]].NumVal);
					return true;
				case ROp.CloseFrom:
					if (i.A < 0)
						throw RBad(pc, "a negative key", op);

					if (m_Waits != 0 && i.A < m_Waits)
						m_Waits = 0;

					// The values that a return has ready stay: the calls run above them.
					m_OpenAt = openAt;
					m_OpenKind = openKind;
					return true;
				default:
					throw RBad(pc, "an unknown instruction");
			}
		}

		// ---- from register code to stack code ----

		// A debugger that is attached takes the frame over where a statement starts (RegisterCheckpoint): the stack code
		// goes on at the address of the statement with the locals that are in scope and the values above them.
		void CheckHandOver(ref Function fn, int pc, ref RStatement statement)
		{
			int temporaries = statement.Temporaries;
			int state = m_State[statement.Address - m_First];

			m_OpenAt = m_OpenKind = 0;

			if (state == 0)
				throw RBad(pc, "a statement whose stack code no way reaches");

			if (m_Depth[state - 1] != temporaries || m_Top < m_RLocals + temporaries)
				throw RBad(pc, "a statement that does not start with the values of the stack code");

			CutAt(m_RLocals + temporaries);
			RWork(pc, 1 + temporaries + (m_MarkCount >> 4));

			int shape = state - 1;

			for (int k = temporaries - 1; k >= 0; k--, shape = m_Parent[shape])
			{
				int kind = KindOf(m_RLocals + k);
				byte needs = m_Kind[shape];

				if (kind == RUndef
					|| (needs == Any && kind >= RHidden)
					|| (needs == Num && kind != RNum)
					|| (needs == Tbl && kind != RTbl)
					|| needs == VarArgs || needs == LeFlag)
					throw RBad(pc, "a statement that does not start with the values of the stack code");
			}

			for (int k = 0; k < m_MarkCount && (m_Marks[k] >> 3) < m_RLocals; k++)
			{
				int s = m_ScopeOf[m_Marks[k] >> 3];
				int kind = m_Marks[k] & 7;

				if ((kind == RUndef || kind == RHidden) && s >= 0 && m_P.Scopes[s].From <= pc && pc < m_P.Scopes[s].To)
					throw RBad(pc, "a statement that starts with a local without a value");
			}

			if (m_Waits != 0)
			{
				int open = m_Open == null ? 0 : m_Open[statement.Address - m_First];

				if (open == 0 || open > m_Waits)
					throw RBad(pc, "a statement where a value waits that the stack code does not close");
			}
		}
	}
}
