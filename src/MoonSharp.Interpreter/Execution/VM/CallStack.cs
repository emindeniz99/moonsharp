using System;
using System.Runtime.CompilerServices;
using MoonSharp.Interpreter.Debugging;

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
		int m_BeforeReserve, m_Reserve; // as in ValueStack
		readonly Script m_Script;

		public CallStack(int initialCapacity, int maxCapacity, Script script)
		{
			m_Script = script;
			m_Items = new CallStackItem[initialCapacity];
			m_MaxCapacity = maxCapacity;
		}

		/// <summary>
		/// A stack with the same frames and no room for more. Of more than twice <paramref name="edge"/> frames it has only
		/// so many of the first and of the last, and <see cref="Omitted"/> is the number of the others.
		/// <paramref name="afterGap"/> is then where the frame runs that comes after them.
		/// </summary>
		public CallStack Copy(int edge, SourceRef afterGap)
		{
			int count = Math.Min(m_Count, 2 * edge);
			var copy = new CallStack(count, m_MaxCapacity, m_Script) { m_Count = count, Omitted = m_Count - count };

			if (copy.Omitted == 0)
			{
				Array.Copy(m_Items, copy.m_Items, count);
				return copy;
			}

			Array.Copy(m_Items, copy.m_Items, edge);
			Array.Copy(m_Items, m_Count - edge, copy.m_Items, edge, edge);

			// Its caller is not there: the frame below it did not call it, and gives it no name.
			copy.m_Items[edge].CallingSourceRef = afterGap;
			copy.m_Items[edge].ReturnAddress = 0;
			return copy;
		}

		/// <summary>
		/// How many frames are missing in the middle of a copy.
		/// </summary>
		public int Omitted { get; private set; }

		/// <summary>
		/// The number of frames past which a call is a "stack overflow"; see <see cref="ValueStack.Limit"/>.
		/// </summary>
		public int Limit
		{
			get { return m_MaxCapacity; }
			set
			{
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
#if ENABLE_IL2CPP
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
		public ref CallStackItem Push()
		{
			if (m_Count == m_Items.Length)
				Grow();

			return ref m_Items[m_Count++];
		}

		private void Grow()
		{
			if (m_Count >= m_MaxCapacity)
				throw new ScriptRuntimeException("stack overflow");

			int newCapacity = Math.Max(m_Count + 1, Math.Min(m_Items.Length * 2, m_MaxCapacity));
			long bytes = (long)MemoryMeter.FrameBytes * newCapacity;

			if (m_Count < m_Reserve && bytes > m_Script.MemoryLeft)
				newCapacity = m_Reserve;
			else
				m_Script.Charge(bytes);

			Move(newCapacity);
		}

		private void Move(int capacity)
		{
			CallStackItem[] old = m_Items, items = new CallStackItem[capacity];
			Array.Copy(old, items, m_Count);
			m_Items = items;

			// As in ValueStack: a word that Mono or IL2CPP finds somewhere may still point into it, and would keep all functions.
			Array.Clear(old, 0, m_Count);
		}

		/// <summary>
		/// <see cref="ValueStack.BeginReserve"/> for frames.
		/// </summary>
		public void BeginReserve(int frames)
		{
			m_BeforeReserve = m_Items.Length;
			m_Reserve = m_Items.Length + frames;
		}

		public void EndReserve()
		{
			if (m_Items.Length == m_Reserve && m_Count <= m_BeforeReserve)
				Move(m_BeforeReserve);

			m_Reserve = 0;
		}

		/// <summary>
		/// Goes back to <paramref name="capacity"/> frames when the stack is empty and has grown to many times that.
		/// </summary>
		public void Shrink(int capacity)
		{
			if (m_Count == 0 && m_Items.Length > 16 * capacity)
				m_Items = new CallStackItem[capacity];
		}

		/// <summary>
		/// The same for a stack that is not empty, when a quarter of it would do.
		/// </summary>
		public void ShrinkToUsed(int capacity)
		{
			if (m_Items.Length > 16 * capacity && m_Count < m_Items.Length / 4)
				Array.Resize(ref m_Items, Math.Max(capacity, 2 * m_Count));
		}

		internal void Measure(MemoryMeter meter)
		{
			meter.Bytes += (long)MemoryMeter.FrameBytes * (m_Items.Length == m_Reserve ? m_BeforeReserve : m_Items.Length);

			for (int i = 0; i < m_Count; i++)
			{
				meter.Add(m_Items[i].Function);
				meter.Add(m_Items[i].ClrFunction); // that of coroutine.wrap holds a coroutine

				if (m_Items[i].Handlers != null)
				{
					meter.Add(m_Items[i].Handlers.Continuation);
					meter.Add(m_Items[i].Handlers.ErrorHandler);
					meter.Add(m_Items[i].Handlers.ErrorHandlerBeforeUnwind);
				}
			}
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
		/// Register code: removes the top frame, one that register code pushed. Only these fields are set.
		/// </summary>
#if ENABLE_IL2CPP
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
		public void RemoveRegisterCall()
		{
			ref CallStackItem frame = ref m_Items[--m_Count];
			frame.Function = null;
			frame.Flags = CallStackItemFlags.None;
			frame.CCalls = 0;
			frame.SavedPc = 0;
			frame.Debug_EntryPoint = 0;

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
			m_Count = count;
		}

		public void ClearUsed()
		{
			Array.Clear(m_Items, 0, m_Count);
			m_Count = 0;
		}
	}
}
