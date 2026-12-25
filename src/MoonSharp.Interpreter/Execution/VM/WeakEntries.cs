using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using MoonSharp.Interpreter.DataStructs;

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
			internal bool Left;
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
		// The steps of the walk, but not from the roots on: which of those live is up to the collector, and a limit of instructions
		// stops a script at the same one each time, but for the few entries that Mono and IL2CPP let go later.
		int m_Work;
		// What a full collection counts as: it takes a millisecond or more.
		const int CollectionWork = 100000;
		internal readonly GrowingArray<Part> Parts = new GrowingArray<Part>();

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
		/// How many entries went, or -1 without a collection. <paramref name="roots"/> are weak tables that the walk may not find, or
		/// <paramref name="again"/> those that lived when their entries stayed in them.
		/// </summary>
		internal static int Collect(Script script, List<WeakReference> roots, bool again = false)
		{
			ConditionalWeakTable<object, Box> boxes = new ConditionalWeakTable<object, Box>();
			TakenTable[] tables;
			Part[] parts;
			WeakReference[] taken = TakeOut(script, roots, again, boxes, out tables, out parts);

			if (taken.Length == 0)
				return -1;

			GC.Collect();
			GC.KeepAlive(boxes);
			int gone = PutBack(tables, parts, taken);

			roots = new List<WeakReference>();

			foreach (TakenTable t in tables)
				if (t.Left && t.Table.IsAlive)
					roots.Add(t.Table);

			return roots.Count == 0 ? gone : gone + Math.Max(Collect(script, roots, true), 0);
		}

		// Not inlined, and the walk with all that it saw is made here: no object that is in question may stay in a local or an
		// argument of a method that runs during the collection. Mono and IL2CPP take any old word on the stack for a reference. That
		// is one object, now and then, but not if it is an array of all of them: so there is none, and the walk clears its own.
		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference[] TakeOut(Script script, List<WeakReference> roots, bool again, ConditionalWeakTable<object, Box> boxes, out TakenTable[] tables, out Part[] parts)
		{
			WeakEntries weak = new WeakEntries(script.NewMeter());
			tables = weak.Walk(roots, again);
			script.MainProcessor.CountMeasurement(CollectionWork + weak.m_Work);
			parts = weak.Parts.ToArray();
			var taken = new WeakReference[parts.Length];

			// Everything is allocated before the first table changes, and a script whose time is over stops before.
			for (int t = 0, i = 0; t < tables.Length; t++)
			{
				if (tables[t].End > i)
					weak.m_Tables[t].ReserveRemovals(tables[t].End - i);

				for (Table table = weak.m_Tables[t]; i < tables[t].End; i++)
				{
					if ((i & 4095) == 0)
						script.MainProcessor.CheckTime();

					Box box = new Box(), first;
					table.WeakPlace(ref parts[i], ref box.Object, ref box.Value, false);
					object owner = box.Object is UserData userData ? userData.Object : box.Object;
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

		// A table that is behind a weak entry can be in question itself. Its entries stay in it: taken out, a value would live as long as
		// its key, whether the table does or not, and keep the table when it leads back to it. When the table lives, they have their
		// turn in another collection.
		TakenTable[] Walk(List<WeakReference> roots, bool again)
		{
			var tables = new GrowingArray<TakenTable>();
			int first = 0;
			m_Held.Run();

			// What is behind a weak entry shows before the roots, where each weak table is.
			for (int round = again ? 1 : 0; round < 2; round++)
			{
				if (round == 1 && !again)
					m_Work = m_Held.Steps + m_Behind.Steps;

				for (int i = 0; round == 1 && i < roots.Count; i++)
					m_Behind.Add(roots[i].Target);

				m_Behind.Run();

				for (bool behind = false; first < m_Tables.Count; behind = true)
				{
					int end = m_Tables.Count;

					for (int i = first; i < end; i++)
					{
						TakenTable table = new TakenTable { Table = new WeakReference(m_Tables[i]), End = Parts.Count };
						m_Tables[i].FindWeakParts(this);

						while (behind && Parts.Count > table.End)
						{
							Parts.RemoveLast();
							table.Left = true;
						}

						table.End = Parts.Count;
						tables.Add(table);
					}

					for (; first < end; first++)
						m_Tables[first].FollowWeakParts(m_Behind);
				}
			}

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
