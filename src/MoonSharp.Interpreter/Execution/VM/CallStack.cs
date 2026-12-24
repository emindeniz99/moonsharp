using System;
using System.Runtime.CompilerServices;

namespace MoonSharp.Interpreter.Execution.VM
{
	/// <summary>
	/// The call frames of a processor: a growable array of <see cref="CallStackItem"/> structs, read and
	/// written through ref. A ref into it is valid only until the next push, which may move the array:
	/// never hold one across a push or a call that can run script code.
	/// </summary>
	internal sealed class CallStack
	{
		CallStackItem[] m_Items;
		int m_Count;
		int m_MaxCapacity;
		// Below this, frames above the count can hold what a register call set: its return clears nothing, and the next one sets it again.
		int m_Used;
		readonly Script m_Script;

		public CallStack(int initialCapacity, int maxCapacity, Script script)
		{
			m_Script = script;
			m_Items = new CallStackItem[initialCapacity];
			m_MaxCapacity = maxCapacity;
		}

		/// <summary>
		/// The number of frames past which a call is a "stack overflow"; see <see cref="ValueStack.Limit"/>.
		/// </summary>
		public int Limit
		{
			get { return m_MaxCapacity; }
			set
			{
				ClearUnused();
				m_MaxCapacity = value;

				if (m_Items.Length > value && m_Count <= value)
					Array.Resize(ref m_Items, value);
			}
		}

		public int Count
		{
			get { return m_Count; }
		}

		/// <summary>
		/// Adds a cleared frame on top and returns it.
		/// </summary>
		public ref CallStackItem Push()
		{
			if (m_Count < m_Used)
				ClearUnused();

			if (m_Count == m_Items.Length)
				Grow();

			return ref m_Items[m_Count++];
		}

		/// <summary>
		/// Register code: adds a frame for <see cref="RemoveRegisterCall"/> and returns it. The caller sets BasePointer, ArgCount,
		/// ReturnAddress and CCalls, which are those of an earlier call.
		/// </summary>
		public ref CallStackItem PushRegisterCall(Closure function)
		{
			if (m_Count == m_Items.Length)
				Grow();

			ref CallStackItem frame = ref m_Items[m_Count++];

			// A store of a reference costs more than this look, and a loop calls the same function again and again.
			if (!ReferenceEquals(frame.Function, function))
				frame.Function = function;

			frame.Debug_EntryPoint = function.EntryPointByteCodeLocation;
			frame.Flags = CallStackItemFlags.RegisterCall | CallStackItemFlags.RegisterFrame;
			frame.SavedPc = 0;

			if (m_Count > m_Used)
				m_Used = m_Count;

			return ref frame;
		}

		/// <summary>
		/// Clears what <see cref="RemoveRegisterCall"/> left: the functions there would stay alive.
		/// </summary>
		public void ClearUnused()
		{
			if (m_Used > m_Count)
				Array.Clear(m_Items, m_Count, m_Used - m_Count);

			m_Used = 0;
		}

		private void Grow()
		{
			if (m_Count >= m_MaxCapacity)
				throw new ScriptRuntimeException("stack overflow");

			int newCapacity = Math.Max(m_Count + 1, Math.Min(m_Items.Length * 2, m_MaxCapacity));
			m_Script.Charge((long)MemoryMeter.FrameBytes * newCapacity);
			Array.Resize(ref m_Items, newCapacity);
		}

		/// <summary>
		/// Goes back to <paramref name="capacity"/> frames when the stack is empty and has grown to many times that.
		/// </summary>
		public void Shrink(int capacity)
		{
			ClearUnused();

			if (m_Count == 0 && m_Items.Length > 16 * capacity)
				m_Items = new CallStackItem[capacity];
		}

		internal void Measure(MemoryMeter meter)
		{
			meter.Bytes += (long)MemoryMeter.FrameBytes * m_Items.Length;

			for (int i = 0; i < m_Count; i++)
				meter.Add(m_Items[i].Function);
		}

		/// <summary>
		/// The frame idx levels below the top (0 is the top).
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public ref CallStackItem Peek(int idx = 0)
		{
			return ref m_Items[m_Count - 1 - idx];
		}

		/// <summary>
		/// Removes the top frame and returns a copy of it.
		/// </summary>
		public CallStackItem Pop()
		{
			int top = --m_Count;
			CallStackItem item = m_Items[top];
			m_Items[top] = default(CallStackItem);
			return item;
		}

		/// <summary>
		/// Removes the top frame.
		/// </summary>
		public void RemoveLast()
		{
			m_Items[--m_Count].Clear();
		}

		/// <summary>
		/// Register code: removes the top frame, one of <see cref="PushRegisterCall"/>.
		/// </summary>
		public void RemoveRegisterCall()
		{
			ref CallStackItem frame = ref m_Items[--m_Count];

			if (frame.Debug_Symbols != 0)
				frame.Clear(); // Processor.CompleteFrame
		}

		public void CropAtCount(int count)
		{
			while (m_Count > count)
				m_Items[--m_Count] = default(CallStackItem);
		}

		/// <summary>After <see cref="CropAtCount"/>, for a count that fell below <paramref name="count"/>.</summary>
		public void RestoreCount(int count)
		{
			ClearUnused();
			m_Count = count;
		}

		public void ClearUsed()
		{
			ClearUnused();
			Array.Clear(m_Items, 0, m_Count);
			m_Count = 0;
		}
	}
}
