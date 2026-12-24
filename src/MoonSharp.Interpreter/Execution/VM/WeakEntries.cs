using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace MoonSharp.Interpreter.Execution.VM
{
	/// <summary>
	/// Lets go of the entries of weak tables (__mode) whose key or value nothing else holds (<see cref="Script.CollectWeakTablesBlocking"/>).
	/// A weak table is a table like any other: it holds what is in it until then. A walk finds the entries that are in question; they are taken
	/// out for one collection, and those whose object lived go back into their places. So a get, a set and a table without __mode pay nothing.
	/// The walk need not be right about what C# holds: it only decides which entries the collector is asked about.
	/// </summary>
	internal sealed class WeakEntries
	{
		/// <summary>
		/// The place of an object that is in question (<see cref="Table.WeakPlace"/>).
		/// </summary>
		internal struct Part
		{
			internal int Slot;
			internal bool IsKey;
		}

		// What was in the place. It lives as long as the owner: ConditionalWeakTable holds it, also when it refers to the owner.
		sealed class Box
		{
			internal object Object;
			internal object Value;
			internal Box Next; // of the same owner
		}

		struct TakenTable
		{
			// Weak: the table can be in an entry that is in question, and hold the object that decides about it.
			internal WeakReference Table;
			internal int End;
		}

#pragma warning disable 649 // never assigned
		struct Words8
		{
			internal long A, B, C, D, E, F, G, H;
		}

		struct Words64
		{
			internal Words8 A, B, C, D, E, F, G, H;
		}

		struct Words512
		{
			internal Words64 A, B, C, D, E, F, G, H;
		}

		/// <summary>
		/// Overwrites 8 KB of the native stack below the caller, where the loops of the VM were. The collectors of Mono and IL2CPP take
		/// an old word on the stack for a reference, and the next loop has its frame in the same place without writing to all of it: the
		/// last table that a script dropped stayed, with all that it held, until some other code came by.
		/// </summary>
		[MethodImpl(MethodImplOptions.NoInlining)]
		internal static void WipeStack(bool again = true)
		{
			Words512 words = new Words512();
			Use(ref words);

			if (again)
				WipeStack(false);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static void Use(ref Words512 words)
		{
			// Never. Without it the C++ compiler sees that nobody reads the words, and writes none.
			if (s_Keep)
				s_Words = words;
		}

		static bool s_Keep;
		static Words512 s_Words;
#pragma warning restore 649

		// The walk through what the script holds, and a second one through what is only behind weak entries.
		readonly MemoryMeter m_Held, m_Behind;
		readonly List<Table> m_Tables = new List<Table>();
		internal readonly List<Part> Parts = new List<Part>();

		WeakEntries(MemoryMeter held)
		{
			m_Held = held;
			held.Weak = this;
			m_Behind = new MemoryMeter(0) { Weak = this, Before = held };
		}

		/// <summary>
		/// A table with something in question, which the walk did not follow.
		/// </summary>
		internal void Add(Table table)
		{
			m_Tables.Add(table);
		}

		/// <summary>
		/// Whether the script holds <paramref name="o"/>. An entry stays in its table then, and goes with it when the table is in question.
		/// </summary>
		internal bool IsHeld(object o)
		{
			return m_Held.HasSeen(o);
		}

		/// <summary>
		/// How many entries went. <paramref name="others"/> are weak tables that the walk may not find.
		/// </summary>
		internal static int Collect(Script script, List<WeakReference> others, out bool collected)
		{
			ConditionalWeakTable<object, Box> boxes = new ConditionalWeakTable<object, Box>();
			TakenTable[] tables;
			Part[] parts;
			WeakReference[] taken = TakeOut(script, others, boxes, out tables, out parts);
			collected = taken.Length > 0;

			if (!collected)
				return 0;

			GC.Collect();
			GC.KeepAlive(boxes);
			return PutBack(tables, parts, taken);
		}

		// Not inlined, and the walk with all that it saw is made here: no object that is in question may stay in a local or an
		// argument of a method that runs during the collection. Mono and IL2CPP take any old word on the stack for a reference. That
		// is one object, now and then, but not if it is an array of all of them: so there is none, and the walk clears its own.
		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference[] TakeOut(Script script, List<WeakReference> others, ConditionalWeakTable<object, Box> boxes, out TakenTable[] tables, out Part[] parts)
		{
			WeakEntries weak = new WeakEntries(script.NewMeter());
			tables = weak.Walk(others);
			parts = weak.Parts.ToArray();
			var taken = new WeakReference[parts.Length];

			// Everything is allocated before the first table changes.
			for (int t = 0, i = 0; t < tables.Length; t++)
			{
				for (Table table = weak.m_Tables[t]; i < tables[t].End; i++)
				{
					Box box = new Box(), first;
					object owner = table.WeakOwner(ref parts[i]);
					table.WeakPlace(ref parts[i], ref box.Object, ref box.Value, false);
					taken[i] = new WeakReference(box);

					if (boxes.TryGetValue(owner, out first))
					{
						box.Next = first.Next;
						first.Next = box;
					}
					else
					{
						boxes.Add(owner, box);
					}
				}
			}

			object nothing = null;

			for (int t = 0, i = 0; t < tables.Length; t++)
			{
				for (Table table = weak.m_Tables[t]; i < tables[t].End; i++)
					table.WeakPlace(ref parts[i], ref nothing, ref nothing, true);
			}

			weak.m_Tables.Clear();
			weak.m_Held.Forget();
			weak.m_Behind.Forget();
			return taken;
		}

		TakenTable[] Walk(List<WeakReference> others)
		{
			var tables = new List<TakenTable>();
			int first = 0;
			m_Held.Run();

			do
			{
				int end = m_Tables.Count;

				for (int i = first; i < end; i++)
				{
					m_Tables[i].FindWeakParts(this);
					tables.Add(new TakenTable { Table = new WeakReference(m_Tables[i]), End = Parts.Count });
				}

				if (first == 0)
					foreach (WeakReference other in others)
						m_Behind.Add(other.Target);

				m_Behind.Run();

				// Weak tables can be in what these hold.
				for (; first < end; first++)
					m_Tables[first].FollowWeakParts(m_Behind);
			}
			while (first < m_Tables.Count);

			return tables.ToArray();
		}

		static int PutBack(TakenTable[] tables, Part[] parts, WeakReference[] taken)
		{
			int gone = 0;

			for (int t = 0, i = 0; t < tables.Length; t++)
			{
				Table table = (Table)tables[t].Table.Target;
				int first = i;

				for (; i < tables[t].End; i++)
				{
					Box box = (Box)taken[i].Target;

					if (box == null)
						continue;

					if (table != null)
						table.WeakPlace(ref parts[i], ref box.Object, ref box.Value, true);

					// The runtime holds the box until the finalizer of the ConditionalWeakTable ran, collections later.
					box.Object = box.Value = null;
				}

				// After all are back: an entry can have two parts, and either ends it.
				for (int k = first; k < i && table != null; k++)
					if (taken[k].Target == null && table.RemoveWeak(parts[k].Slot))
						gone++;
			}

			return gone;
		}
	}
}
