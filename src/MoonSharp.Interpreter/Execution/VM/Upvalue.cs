using System.Runtime.CompilerServices;

namespace MoonSharp.Interpreter.Execution.VM
{
	/// <summary>
	/// A variable captured by a closure, as in Lua (lfunc.c). While the function that declared the local
	/// runs, the upvalue is open: it points at the local's slot in that processor's value stack, so the
	/// function and every closure that captured the local see one variable. When the local goes out of
	/// scope (block exit, return, error unwinding) the processor closes the upvalue, which copies the
	/// value into the upvalue itself. Closures created in a loop body capture a new upvalue in every
	/// iteration, because the block exit at the end of each iteration closes the previous one.
	/// The idea follows WattleScript's Lua-style upvalues on MoonSharp's own code:
	/// https://github.com/WattleScript/wattlescript/commit/1daaff1215ffaf45e90b7d5d84ebbe7b20cb523d
	/// </summary>
	internal sealed class Upvalue
	{
		static int s_IdCounter = 0;

		ValueStack m_Stack;
		int m_Index;
		LuaValue m_Value;
		int m_Id;

		/// <summary>
		/// The next open upvalue of the same processor, at a lower stack index.
		/// </summary>
		internal Upvalue NextOpen;

		private Upvalue()
		{
		}

		/// <summary>
		/// An open upvalue for the stack slot at <paramref name="index"/>.
		/// </summary>
		internal Upvalue(ValueStack stack, int index)
		{
			m_Stack = stack;
			m_Index = index;
		}

		/// <summary>
		/// A closed upvalue that holds <paramref name="value"/>.
		/// </summary>
		internal static Upvalue CreateClosed(LuaValue value)
		{
			return new Upvalue() { m_Value = value };
		}

		/// <summary>
		/// The stack index of an open upvalue.
		/// </summary>
		internal int Index
		{
			get { return m_Index; }
		}

		/// <summary>
		/// The variable itself: valid until the next push on the value stack.
		/// </summary>
		internal ref LuaValue Slot
		{
#if ENABLE_IL2CPP // il2cpp compiles each file of C++ alone, so without this it is a call
			[MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
			get
			{
				if (m_Stack != null)
					return ref m_Stack.Items[m_Index];

				return ref m_Value;
			}
		}

		internal LuaValue Get()
		{
			return m_Stack != null ? m_Stack.Items[m_Index] : m_Value;
		}

		internal void Set(LuaValue value)
		{
			if (m_Stack != null)
				m_Stack.Items[m_Index].Set(ref value);
			else
				m_Value.Set(ref value);
		}

		internal void Measure(MemoryMeter meter)
		{
			// An open upvalue keeps the whole stack of its coroutine alive.
			if (m_Stack != null)
				meter.Add(m_Stack);
			else
				meter.Add(ref m_Value);
		}

		internal void Close()
		{
			m_Value = m_Stack.Items[m_Index];
			m_Stack = null;
		}

		/// <summary>
		/// A number that identifies this upvalue (debug.upvalueid), assigned on first use.
		/// </summary>
		internal int Id
		{
			get
			{
				if (m_Id == 0)
					m_Id = ++s_IdCounter;

				return m_Id;
			}
		}
	}
}
