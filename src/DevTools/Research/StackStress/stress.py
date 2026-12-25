#!/usr/bin/env python3
"""stress.py ROOT: changes the interpreter of a copy of the repository into a test build.

Every push that adds a slot moves the value stack of a processor to a new array, which in earnest happens only when the
array is full. The old array gets values that nothing else has, so code that reads it gives other results, and before each
instruction the last old arrays are looked at: a write there is a write that the script loses.

Before each instruction of register code the slots above the count of the stack get those values too, and the locals that are
not in use are dropped, as a checkpoint does it at a few instructions of a run."""
import re, sys
root = sys.argv[1] + "/src/MoonSharp.Interpreter/"

def edit(path, *pairs):
    text = open(root + path, encoding="utf-8", newline="").read()
    end = "\r\n" if "\r\n" in text else "\n"
    for old, new, count in pairs:
        old, new = old.replace("\n", end), new.replace("\n", end)
        if text.count(old) != count:
            sys.exit("%s has another form now, found %d times and not %d:\n%s" % (path, text.count(old), count, old))
        text = text.replace(old, new)
    open(root + path, "w", encoding="utf-8", newline="").write(text)

edit("Execution/VM/ValueStack.cs",
("""			m_MaxCapacity = maxCapacity;
		}
""", """			m_MaxCapacity = maxCapacity;
		}

		static readonly object s_Poison = new object();
		const DataType POISON = (DataType)77;
		internal bool Stress;
		readonly LuaValue[][] m_Old = new LuaValue[32][];
		int m_Moves, m_High, m_Look;
		string m_Last, m_Before;

		// A push makes the stack count slots high for the first time in this instruction.
		bool MustMove(int count)
		{
			if (!Stress || count <= m_High || (Items.Length > 4096 && count >= 2048)) // not in a deep recursion, where it would copy for hours
				return false;

			m_High = count;
			return true;
		}

		void Move(int capacity)
		{
			LuaValue[] old = Items;
			int length = Math.Max(capacity, old.Length);

			// A stack overflow is over: from here on the stack moves again.
			if (length > 4096 && capacity <= 4096 && Count < 2048)
				length = 4096;

			Items = new LuaValue[length];
			Array.Copy(old, Items, Math.Min(length, old.Length));

			for (int k = 0; k < old.Length; k++)
				old[k] = new LuaValue() { Object = s_Poison, Number = 7.7e77, Type = POISON };

			m_Old[m_Moves++ & 31] = old;
		}

		internal void NextInstruction(string name)
		{
			m_Before = m_Last;
			m_Last = name;
			m_High = Count;

			if (Items.Length > 4096)
				return;

			Check(m_Moves - 1 & 31);
			Check(m_Moves - 2 & 31);
			Check(m_Look++ & 31);
		}

		internal void PoisonFree(int to = int.MaxValue)
		{
			for (int k = Count; k < Math.Min(Math.Min(Items.Length, to), Count + 48); k++)
				Items[k] = new LuaValue() { Object = s_Poison, Number = 7.7e77, Type = POISON };
		}

		// Nobody clears what is above this: the registers that calls have used end before it.
		internal void CheckRest(int from)
		{
			for (int k = from; k < Items.Length; k++)
			{
				if (Items[k].Object != null && Items[k].Object != s_Poison)
				{
					string text = "STACK STRESS: nobody clears slot " + k + ": " + Items[k].Type + ", the registers end at " + from + ", after " + m_Before + ", before " + m_Last;
					Items[k].Object = null;
					Console.Error.WriteLine(text);
					throw new InvalidOperationException(text);
				}
			}
		}

		void Check(int index)
		{
			LuaValue[] old = m_Old[index];

			for (int k = 0; old != null && k < old.Length; k++)
			{
				if (old[k].Type != POISON || old[k].Object != s_Poison || old[k].Number != 7.7e77)
				{
					m_Old[index] = null;
					string text = "STACK STRESS: a write into an old array, slot " + k + ": " + old[k].Type + " " + old[k].Number + ", after " + m_Before + ", before " + m_Last;
					Console.Error.WriteLine(text);
					throw new InvalidOperationException(text);
				}
			}
		}
""", 1),
("if (head == Items.Length)", "if (head == Items.Length || MustMove(head + 1))", 2),
("if (head < Items.Length)", "if (!Stress && head < Items.Length)", 1),
("if (head + 1 < Items.Length)", "if (!Stress && head + 1 < Items.Length)", 1),
("if (size > Items.Length - head)", "if (size > Items.Length - head || MustMove(head + size))", 1),
("else if (count > Items.Length)", "else if (count > Items.Length || MustMove(count))", 1),
("			LuaValue[] old = Items;\n			LuaValue[] items = new LuaValue[newCapacity];", """			if (Stress)
			{
				Move(requiredCapacity > Items.Length ? newCapacity : requiredCapacity);
				return;
			}

			LuaValue[] old = Items;
			LuaValue[] items = new LuaValue[newCapacity];""", 1),
("		public void MoveBack(LuaValue[] items)\n		{\n", """		public void MoveBack(LuaValue[] items)
		{
			for (int k = 0; k < m_Old.Length; k++)
				if (m_Old[k] == items)
					m_Old[k] = null;

""", 1))
edit("Execution/VM/Processor/Processor.cs",
("			m_ValueStack = new ValueStack(INITIAL_VALUE_STACK_SIZE, STACK_SIZE, script);\n", "			m_ValueStack = new ValueStack(INITIAL_VALUE_STACK_SIZE, STACK_SIZE, script) { Stress = true };\n", 1),
("			m_ValueStack = new ValueStack(INITIAL_VALUE_STACK_SIZE, parentProcessor.m_ValueStack.Limit, parentProcessor.m_Script);\n", "			m_ValueStack = new ValueStack(INITIAL_VALUE_STACK_SIZE, parentProcessor.m_ValueStack.Limit, parentProcessor.m_Script) { Stress = true };\n", 1))
edit("Execution/VM/Processor/Processor_InstructionLoop.cs",
("			while (true)\n			{\n				// One countdown, shared", "			while (true)\n			{\n				stack.NextInstruction(s_OpNames[(int)i.OpCode]);\n\n				// One countdown, shared", 1),
("		// Instructions between two calls of ScriptOptions.InterruptHandler", "		static readonly string[] s_OpNames = Enum.GetNames(typeof(OpCode)), s_RegisterOpNames = Enum.GetNames(typeof(ROp));\n\n		// Instructions between two calls of ScriptOptions.InterruptHandler", 1))
edit("Execution/VM/Processor/Processor_Registers.cs",
("			while (true)\n			{\n				if (--debug.Countdown <= 0)\n				{\n					address = RegisterCheckpoint", "			while (true)\n			{\n				m_ValueStack.NextInstruction(s_RegisterOpNames[(int)code[pc].Op]);\n				RegisterStress(pc, open);\n\n				if (--debug.Countdown <= 0)\n				{\n					address = RegisterCheckpoint", 1),
("		private int RegisterCheckpoint(RegisterProto p, int pc, int open)\n", """		// What a checkpoint, a yield or a measurement of memory before this instruction may do with the stack: it drops the locals that
		// are not in use, and what is above the count is gone.
		readonly Random m_Bursts = new Random(1);
		int m_Burst;

		private void RegisterStress(int pc, int open)
		{
			if (m_ExecutionStack.Count > 40 || m_ValueStack.Items.Length > 4096)
				return;

			// In bursts: what a checkpoint in one function leaves for another to clear shows only when none comes there.
			if (--m_Burst == 0)
				m_Burst = -m_Bursts.Next(1, 60);
			else if (m_Burst < 0 && (m_Burst += 2) >= 0)
				m_Burst = m_Bursts.Next(2, 60);

			if (m_Burst < 0)
				return;

			ref CallStackItem frame = ref m_ExecutionStack.Peek();
			frame.SavedPc = pc;
			frame.Results = Math.Max(open, 0) + 1;
			ForgetDeadRegisters();
			m_ExecutionStack.Peek().Results = 0;
			m_ValueStack.PoisonFree();
			m_ValueStack.CheckRest(Math.Max(m_RegisterTop, m_ValueStack.Count));
		}

		private int RegisterCheckpoint(RegisterProto p, int pc, int open)
""", 1))
edit("Execution/VM/Processor/Processor.cs",
("			// Last: from here on another thread may be inside.\n", """			// The script rests: nothing is left of the calls.
			if (m_Debug.EntryDepth == 0 && m_ExecutionStack.Count == 0)
				m_ValueStack.CheckRest(m_ValueStack.Count);

			// Last: from here on another thread may be inside.
""", 1))
# Whatever charges memory can measure it, so every charge does. And every call replaces the call stack, which charges.
edit("Script.cs",
("		internal void Charge(long bytes)\n		{\n", "		internal void Charge(long bytes)\n		{\n			m_MainProcessor?.StressMeasure();\n\n", 1),
("		internal void ChargeString(string s)\n		{\n", "		internal void ChargeString(string s)\n		{\n			m_MainProcessor?.StressMeasure();\n\n", 1),
("		internal void CheckBuffer(int length)\n		{\n", "		internal void CheckBuffer(int length)\n		{\n			m_MainProcessor?.StressMeasure();\n\n", 1))
edit("Execution/VM/Processor/Processor_Registers.cs",
("		private int RegisterCheckpoint(RegisterProto p, int pc, int open)\n", """		internal void StressMeasure()
		{
			if (m_CoroutinesStack != null)
				for (int k = 0; k < m_CoroutinesStack.Count; k++)
					m_CoroutinesStack[k].StressMeasure();

			if (m_ExecutionStack.Count > 40 || m_ValueStack.Items.Length > 4096)
				return;

			int top = m_RegisterTop;
			ForgetDeadRegisters();
			m_ValueStack.PoisonFree(top);
		}

		private int RegisterCheckpoint(RegisterProto p, int pc, int open)
""", 1))
edit("Execution/VM/CallStack.cs",
("			if (m_Count == m_Items.Length)\n				Grow();\n", """			if (m_Count == m_Items.Length)
				Grow();
			else if (m_Count < 40)
			{
				CallStackItem[] old = m_Items;
				m_Items = (CallStackItem[])old.Clone();
				Array.Clear(old, 0, old.Length);
				m_Script.Charge(0);
			}
""", 1))
# The end of an instruction goes back to the registers of its function. They had their room when the function began, so the stack
# cannot grow there: it moves here, but nothing measures the memory. The results are in locals that the next instruction begins with.
edit("Execution/VM/Processor/Processor_Registers.cs",
("\n			m_ValueStack.Resize(top);\n", "\n			m_ValueStack.ResizeBack(top);\n", 2))
edit("Execution/VM/ValueStack.cs",
("			if (m_Script != null)\n				m_Script.Charge(", "			if (m_Script != null && !m_Back)\n				m_Script.Charge(", 1),
("		private void Grow(int requiredCapacity)\n", """		bool m_Back;

		public void ResizeBack(int count)
		{
			m_Back = true;
			Resize(count);
			m_Back = false;
		}

		private void Grow(int requiredCapacity)
""", 1))
# The two moves that are no push: the stack gives back what a message handler grew into, and it goes back to its old array when an
# interrupt handler has called Lua in the middle of an instruction.
edit("Execution/VM/ValueStack.cs",
("				m_MaxCapacity = value;\n", """				bool lower = value < m_MaxCapacity;
				m_MaxCapacity = value;

				if (Stress && lower && Items.Length <= 4096)
					Move(Items.Length);
""", 1),
("		public void MoveBack(LuaValue[] items)\n", """		internal void MoveNow()
		{
			if (Stress && Items.Length <= 4096)
				Move(Items.Length);
		}

		internal void MoveThereAndBack()
		{
			if (!Stress || Items.Length > 4096)
				return;

			LuaValue[] items = Items;
			Move(items.Length);
			MoveBack(items);
		}

		public void MoveBack(LuaValue[] items)
""", 1))
edit("Execution/VM/Processor/Processor_InstructionLoop.cs",
("			DebugContext debug = m_Debug;\n\n			if ((debug.LibraryWork += units) < INTERRUPT_INTERVAL)\n", "			DebugContext debug = m_Debug;\n			m_ValueStack.MoveThereAndBack();\n\n			if ((debug.LibraryWork += units) < INTERRUPT_INTERVAL)\n", 1),
("			if (length < 1024)\n				return;\n", "			if (length < 1024)\n			{\n				m_ValueStack.MoveThereAndBack(); // as for a long one\n				return;\n			}\n", 1),
("a != null && a.Length >= 1024 && b != null && b.Length >= 1024", "a != null && b != null", 1))
# '...' adds a slot only when it is longer than the frame has room for: here it moves the stack with any length.
edit("Execution/VM/Processor/Processor_Registers.cs",
("			if (count < 0)\n			{\n				count = available;\n", "			m_ValueStack.MoveNow();\n\n			if (count < 0)\n			{\n				count = available;\n", 1))
