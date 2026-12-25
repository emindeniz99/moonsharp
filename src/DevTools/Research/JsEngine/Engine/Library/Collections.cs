using System;
using System.Runtime.CompilerServices;

namespace JsEngine
{
	// Map, Set, WeakMap, WeakSet.
	sealed partial class Runtime
	{
		JsObject m_MapIteratorProto, m_SetIteratorProto, m_MapProto, m_SetProto;
		Name m_NameSet, m_NameAdd, m_NameHas;

		void SetupCollections()
		{
			m_NameSet = NameOf("set", true);
			m_NameAdd = NameOf("add", true);
			m_MapIteratorProto = NewIteratorProto("Map Iterator", s_NextEntry);
			m_SetIteratorProto = NewIteratorProto("Set Iterator", s_NextValue);
			m_NameHas = NameOf("has", true);
			SetupTable("Map", m_MapProto = NewProto(), false);
			SetupTable("Set", m_SetProto = NewProto(), true);
			SetupSetMethods(m_SetProto);
			SetupWeak("WeakMap", NewProto(), m_NameSet);
			SetupWeak("WeakSet", NewProto(), m_NameAdd);
		}

		// The entries of a Map or a Set one after the other, for for-of and for next().
		sealed class MapIterator : TableIterator
		{
			public override Native Next { get { return s_NextEntry; } }
		}

		sealed class SetIterator : TableIterator
		{
			public override Native Next { get { return s_NextValue; } }
		}

		static readonly Native s_NextEntry = NextOf<MapIterator>(), s_NextValue = NextOf<SetIterator>();

		abstract class TableIterator : LibraryIterator
		{
			public Table Of;
			public TablePlace Place; // null after the end
			public IterationKind Kind;

			public override int Step(Runtime r, int to)
			{
				if (Place == null || !Place.Next())
				{
					Place = null;
					return 0;
				}

				ref Value key = ref Of.Keys[Place.At];
				ref Value value = ref (Of.IsMap ? ref Of.Values[Place.At] : ref key);

				if (Kind == IterationKind.Entries)
				{
					r.Charge(JsArray.Bytes + 32);
					var pair = new Value[2];
					pair[0].Set(ref key);
					pair[1].Set(ref value);
					r.Stack[to].SetObject(Tag.Array, r.MakeArray(pair, 2));
				}
				else
					r.Stack[to].Set(ref (Kind == IterationKind.Keys ? ref key : ref value));

				return 1;
			}

			public override int StepPair(Runtime r, int key, int value)
			{
				if (Kind != IterationKind.Entries)
					return NoPair;

				if (Place == null || !Place.Next())
				{
					Place = null;
					return 0;
				}

				r.Stack[key].Set(ref Of.Keys[Place.At]);
				r.Stack[value].Set(ref (Of.IsMap ? ref Of.Values[Place.At] : ref Of.Keys[Place.At]));
				return 1;
			}

			public override void Visit(MemoryMeter meter)
			{
				meter.Count(100);
				meter.Add(Of);
			}
		}

		JsFunction Iterates(JsObject proto, string name, bool isSet, IterationKind kind)
		{
			return Method(proto, name, 0, (r, at, n, to) =>
			{
				Table t;
				return (t = r.ThisTable(at, isSet, name)) != null && r.Return(to, r.MakeIterator(isSet ? r.m_SetIteratorProto : r.m_MapIteratorProto, isSet ? new SetIterator { Of = t, Place = new TablePlace(t), Kind = kind } : (TableIterator)new MapIterator { Of = t, Place = new TablePlace(t), Kind = kind }));
			});
		}

		void SetupTable(string name, JsObject proto, bool isSet)
		{
			JsFunction entries = Iterates(proto, "entries", isSet, IterationKind.Entries), values = Iterates(proto, "values", isSet, IterationKind.Values);

			if (isSet)
				Define(proto, NameOf("keys", true), Flags.Writable | Flags.Configurable, Value.Of(values));
			else
				Iterates(proto, "keys", isSet, IterationKind.Keys);

			Define(proto, SymbolIterator, Flags.Writable | Flags.Configurable, Value.Of(isSet ? values : entries));
			JsFunction f = Constructor(name, 0, proto, (r, at, n, to) => r.NewCollection(at, n, to, name, new Table(!isSet), isSet ? r.m_NameAdd : r.m_NameSet, proto));
			Getter(f, SymbolSpecies, "[Symbol.species]", (r, at, n, to) => r.Return(to, r.Stack[at]));
			Define(proto, SymbolToStringTag, Flags.Configurable, Value.Of(name));

			if (!isSet)
				SetupGroupBy(f);

			if (isSet)
				Method(proto, "add", 1, (r, at, n, to) =>
				{
					Table t;

					if ((t = r.ThisTable(at, true, "add")) == null || !t.Set(r, ref r.ArgumentAt(at, n, 0), ref r.m_Missing))
						return false;

					r.Stack[to].Set(ref r.Stack[at]);
					return true;
				});
			else
			{
				Method(proto, "get", 1, (r, at, n, to) =>
				{
					Table t;

					if ((t = r.ThisTable(at, false, "get")) == null)
						return false;

					int k = t.Find(r, ref r.ArgumentAt(at, n, 0));

					if (k < 0)
						r.Stack[to].SetEmpty(Tag.Undefined);
					else
						r.Stack[to].Set(ref t.Values[k]);

					return true;
				});
				Method(proto, "getOrInsert", 2, (r, at, n, to) => r.GetOrInsert(at, n, to, false));
				Method(proto, "getOrInsertComputed", 2, (r, at, n, to) => r.GetOrInsert(at, n, to, true));
				Method(proto, "set", 2, (r, at, n, to) =>
				{
					Table t;

					if ((t = r.ThisTable(at, false, "set")) == null)
						return false;

					if (n >= 2)
					{
						if (!t.Set(r, ref r.Stack[at + 1], ref r.Stack[at + 2]))
							return false;
					}
					else
					{
						Value key = r.Argument(at, n, 0), none = Value.Undefined;

						if (!t.Set(r, ref key, ref none))
							return false;
					}

					r.Stack[to].Set(ref r.Stack[at]);
					return true;
				});
			}

			Method(proto, "has", 1, (r, at, n, to) =>
			{
				Table t;
				return (t = r.ThisTable(at, isSet, "has")) != null && r.Return(to, t.Find(r, ref r.ArgumentAt(at, n, 0)) >= 0);
			});
			Method(proto, "delete", 1, (r, at, n, to) =>
			{
				Table t;
				return (t = r.ThisTable(at, isSet, "delete")) != null && r.Return(to, t.Remove(r, ref r.ArgumentAt(at, n, 0)));
			});
			Method(proto, "clear", 0, (r, at, n, to) =>
			{
				Table t;

				if ((t = r.ThisTable(at, isSet, "clear")) == null)
					return false;

				t.Clear();
				return r.Return(to, Value.Undefined);
			});
			Getter(proto, "size", (r, at, n, to) =>
			{
				Table t;
				return (t = r.ThisTable(at, isSet, "size")) != null && r.Return(to, (double)t.Count);
			});
			Method(proto, "forEach", 1, (r, at, n, to) =>
			{
				Table t;
				JsFunction each;
				int c;

				if ((t = r.ThisTable(at, isSet, "forEach")) == null || (each = r.FunctionArgument(at, n, 0)) == null || !r.Reserve(4, out c))
					return false;

				Value self = r.Argument(at, n, 1);
				var place = new TablePlace(t);

				while (place.Next())
				{
					r.Stack[c].Set(ref self);
					r.Stack[c + 1].Set(ref (isSet ? ref t.Keys[place.At] : ref t.Values[place.At]));
					r.Stack[c + 2].Set(ref t.Keys[place.At]);
					r.Stack[c + 3].Set(ref r.Stack[at]);

					if (!r.Call(each, c, 3, c) || !r.Work(1))
						return false;
				}

				return r.Return(to, Value.Undefined);
			});
		}

		Table ThisTable(int at, bool isSet, string method)
		{
			ref Value self = ref Stack[at];
			Table t = self.IsObject ? ((PlainObject)self.Object).Data as Table : null;

			if (t != null && t.IsMap != isSet)
				return t;

			string name = isSet ? "Set" : "Map";
			FailType("Method " + (method == "size" ? "get " : "") + name + ".prototype." + method + " called on incompatible receiver " + ReceiverText(Stack[at]));
			return null;
		}

		string ReceiverText(Value v)
		{
			if (!v.HasProperties || v.IsFunction)
				return TextOf(v);

			if (v.IsArray)
				return "[object Array]";

			// The name of its class, without asking a getter.
			for (JsObject o = ObjectOf(ref v); o != null; o = Above(o))
			{
				int slot = o.Shape.Find(NameConstructor);

				if (slot >= 0)
					return "#<" + (o.Slot(slot).IsFunction ? ((JsFunction)o.Slot(slot).Object).Name : "Object") + ">";
			}

			return "#<Object>";
		}

		// new Map(items) and the other three: `set` or `add` of the new object for each item.
		bool NewCollection(int at, int count, int to, string name, object data, Name adds, JsObject proto)
		{
			JsFunction target = NewTarget;

			if (target == null)
				return FailType("Constructor " + name + " requires 'new'");

			int c;
			Charge(PlainObject.Bytes + Table.Bytes);

			// Of the class that new was used with from the start, because its own `set` is called here.
			if (!Reserve(7, out c))
				return false;

			Shape shape = target.Instance ?? MakeInstance(target, proto);

			if (shape == null)
				return false;

			Value made = Value.Of(new PlainObject(shape) { Data = data }), items = Argument(at, count, 0);
			Stack[c].Set(ref made);

			if (items.IsNullish)
				return HasPrototype(target, shape) && Return(to, made);

			if (!Get(ref made, adds, c + 1))
				return false;

			if (!Stack[c + 1].IsFunction)
				return FailType("'" + TextOf(Stack[c + 1]) + "' returned for property '" + adds + "' of object '" + ReceiverText(made) + "' is not a function");

			var add = (JsFunction)Stack[c + 1].Object;
			Stack[c + 2].Set(ref items);

			if (!OpenIterator(c + 2))
				return false;

			int step;
			bool ok = true;

			while (ok && (step = StepIterator(c + 2, c + 5)) != 0)
			{
				if (step < 0)
					return false;

				Stack[c + 4].Set(ref made);

				if (adds == m_NameSet)
				{
					Value pair = Stack[c + 5], zero = Value.Of(0.0), one = Value.Of(1.0);
					ok = pair.HasProperties ? ReadElement(ref pair, ref zero, c + 5) && ReadElement(ref pair, ref one, c + 6) : FailType("Iterator value " + TextOf(pair) + " is not an entry object");
				}

				ok = ok && Call(add, c + 4, adds == m_NameSet ? 2 : 1, c + 4) && Work(1);
			}

			return ok ? HasPrototype(target, shape) && Return(to, made) : CloseIterator(c + 2, true);
		}

		// ---- weak ones ----

		// The entry of a key is a private property of the key itself, so it goes when the key goes, whatever the value holds, and the meter of the memory needs to know
		// nothing about it. The other way round is the price: the values of a WeakMap that is gone stay as long as their keys.
		void SetupWeak(string name, JsObject proto, Name adds)
		{
			bool isSet = adds == m_NameAdd;
			Constructor(name, 0, proto, (r, at, n, to) =>
			{
				Name own = r.NewSymbol(name);
				r.Charge(Name.Bytes);
				return r.NewCollection(at, n, to, name, new Weak { Entry = new Name(null, name, own.Hash, true), IsSet = isSet }, adds, proto);
			});
			Define(proto, SymbolToStringTag, Flags.Configurable, Value.Of(name));

			if (!isSet)
			{
				Method(proto, "getOrInsert", 2, (r, at, n, to) => r.GetOrInsertWeak(at, n, to, false));
				Method(proto, "getOrInsertComputed", 2, (r, at, n, to) => r.GetOrInsertWeak(at, n, to, true));
			}

			if (!isSet)
				Method(proto, "get", 1, (r, at, n, to) =>
				{
					Weak weak = r.ThisWeak(at, isSet, name, "get");

					if (weak == null)
						return false;

					JsObject key = r.WeakKey(at, n);
					int slot = PlaceIn(weak, key);

					if (slot < 0)
						r.Stack[to].SetEmpty(Tag.Undefined);
					else
						r.Stack[to].Set(ref key.Slot(slot));

					return true;
				});

			Method(proto, "has", 1, (r, at, n, to) =>
			{
				Weak weak = r.ThisWeak(at, isSet, name, "has");
				return weak != null && r.Return(to, PlaceIn(weak, r.WeakKey(at, n)) >= 0);
			});
			Method(proto, "delete", 1, (r, at, n, to) =>
			{
				Weak weak = r.ThisWeak(at, isSet, name, "delete");

				if (weak == null)
					return false;

				JsObject key = r.WeakKey(at, n);
				int slot = PlaceIn(weak, key);

				// The place stays: a name less would mean another shape.
				if (slot >= 0)
					key.Slot(slot).SetEmpty(Tag.Hole);

				return r.Return(to, slot >= 0);
			});
			Method(proto, adds.Text, isSet ? 1 : 2, (r, at, n, to) =>
			{
				Weak weak = r.ThisWeak(at, isSet, name, adds.Text);

				if (weak == null)
					return false;

				JsObject key = r.WeakKey(at, n);

				if (key == null)
					return r.FailType(isSet ? "Invalid value used in weak set" : "Invalid value used as weak map key");

				int slot = key.Shape.Find(weak.Entry);

				if (slot < 0)
					r.AddProperty(key, weak.Entry, Flags.Writable, isSet ? Value.Of(true) : r.Argument(at, n, 1));
				else if (isSet)
					key.Slot(slot).SetBoolean(true);
				else
					key.Slot(slot).Set(ref r.ArgumentAt(at, n, 1));

				r.Stack[to].Set(ref r.Stack[at]);
				return true;
			});
		}

		// The value of a key of a Map, which gets the second argument, or what that function gives for the key, if it has none.
		bool GetOrInsert(int at, int n, int to, bool isComputed)
		{
			Table t;
			Value key = Argument(at, n, 0), value = Argument(at, n, 1);

			if ((t = ThisTable(at, false, isComputed ? "getOrInsertComputed" : "getOrInsert")) == null || isComputed && !value.IsFunction && !FailType(TextOf(value) + " is not a function"))
				return false;

			if (key.IsNumber && key.Number == 0)
				key = Value.Of(0.0);

			int k = t.Find(this, ref key);

			if (k >= 0)
				return Return(to, t.Values[k]);

			if (isComputed)
			{
				int c;

				if (!Reserve(1, out c) || !CallWith((JsFunction)value.Object, Value.Undefined, 1, key, c))
					return false;

				value = Stack[c];
			}

			return t.Set(this, ref key, ref value) && Return(to, value);
		}

		bool GetOrInsertWeak(int at, int n, int to, bool isComputed)
		{
			int c;
			Weak weak = ThisWeak(at, false, "WeakMap", isComputed ? "getOrInsertComputed" : "getOrInsert");

			if (weak == null)
				return false;

			JsObject key = WeakKey(at, n);

			if (key == null)
				return FailType("Invalid value used as weak map key");

			int slot = PlaceIn(weak, key);

			Value value = Argument(at, n, 1);

			if (isComputed && !value.IsFunction)
				return FailType(TextOf(value) + " is not a function");

			if (slot >= 0)
				return Return(to, key.Slot(slot));

			if (isComputed)
			{
				if (!Reserve(1, out c) || !CallWith((JsFunction)value.Object, Value.Undefined, 1, Stack[at + 1], c))
					return false;

				value = Stack[c];
			}

			// The function can have set it.
			slot = key.Shape.Find(weak.Entry);

			if (slot >= 0)
				key.Slot(slot).Set(ref value);
			else
				AddProperty(key, weak.Entry, Flags.Writable, value);

			return Return(to, value);
		}

		Weak ThisWeak(int at, bool isSet, string name, string method)
		{
			ref Value self = ref Stack[at];
			Weak weak = self.IsObject ? ((PlainObject)self.Object).Data as Weak : null;

			if (weak != null && weak.IsSet == isSet)
				return weak;

			FailType("Method " + name + ".prototype." + method + " called on incompatible receiver " + ReceiverText(self));
			return null;
		}

		// The object that is the first argument, or null.
		JsObject WeakKey(int at, int count)
		{
			ref Value v = ref ArgumentAt(at, count, 0);
			return v.IsObject ? (PlainObject)v.Object : CanBeWeak(ref v) ? v.Is(Tag.Symbol) ? EntriesOf((Name)v.Object) : ObjectOf(ref v) : null;
		}

		// Where a key has the entry of a weak collection, or -1.
		static int PlaceIn(Weak weak, JsObject key)
		{
			int slot = key != null ? key.Shape.Find(weak.Entry) : -1;
			return slot >= 0 && key.Slot(slot).IsHole ? -1 : slot;
		}

		JsObject EntriesOf(Name symbol)
		{
			if (symbol.Entries == null)
				Charge(PlainObject.Bytes);

			return symbol.Entries ?? (symbol.Entries = new PlainObject(ObjectShape));
		}

		sealed class Weak
		{
			public Name Entry;
			public bool IsSet;
		}
	}

	// The entries of a Map or a Set in the order in which they came: Keys[k] and Values[k], a key that is gone being a hole. Chains by the hash of the key.
	sealed class Table : IHeld
	{
		public Value[] Keys = None;
		public Value[] Values; // null for a Set
		public int Count, End; // without and with the holes
		public readonly bool IsMap;
		int[] m_Next = s_None, m_Hashes = s_None; // m_Next: the next one with the same bucket, or -1
		int[] m_Buckets = s_NoBuckets;
		int m_LastAt; // where the last key was: a script that sets a key has often asked for it just before
		// What the next squeeze will write into. A walk holds the one that was current when it last looked, and follows from there.
		public Squeeze Last; // null until there is a walk

		public const int Bytes = 80;
		// Those of all empty ones. Nobody writes into them.
		static readonly int[] s_None = new int[0], s_NoBuckets = { -1 };
		static readonly Value[] None = new Value[0];

		public Table(bool isMap)
		{
			IsMap = isMap;
			Values = isMap ? None : null;
		}

		public void Visit(MemoryMeter meter)
		{
			meter.Count(Bytes + 12L * m_Next.Length);
			meter.Add(Keys, End);

			if (IsMap)
				meter.Add(Values, End);
		}

		static int HashOf(ref Value v)
		{
			if (v.IsNumber)
			{
				double d = v.Number;
				int n = (int)d;

				if (n == d)
					return n * -1640531535;

				long bits = double.IsNaN(d) ? 1 : BitConverter.DoubleToInt64Bits(d);
				return ((int)bits ^ (int)(bits >> 32)) * -1640531535;
			}

			if (v.IsString)
				return Names.HashOf((string)v.Object);

			if (v.Object != null)
				return v.Is(Tag.BigInt) ? ((BigInt)v.Object).Hash() : RuntimeHelpers.GetHashCode(v.Object);

			return v.IsBoolean && v.IsTrue ? 1 : (int)v.Type + 1;
		}

		static bool Same(ref Value a, ref Value b)
		{
			return Value.StrictEquals(ref a, ref b) || a.IsNumber && b.IsNumber && double.IsNaN(a.Number) && double.IsNaN(b.Number);
		}

		// The place of a key, or -1. The key becomes a text if it is a rope.
		public int Find(Runtime runtime, ref Value key)
		{
			if (key.Is(Tag.Rope))
				key.SetObject(Tag.String, Rope.TextOf(key.Object));

			if (Count == 0)
				return -1;

			if (key.Object != null && m_LastAt < End && ReferenceEquals(Keys[m_LastAt].Object, key.Object))
				return m_LastAt;

			int hash = HashOf(ref key), steps = 0, k = m_Buckets[(hash ^ (int)((uint)hash >> 16)) & (m_Buckets.Length - 1)];

			for (; k >= 0 && !(m_Hashes[k] == hash && (key.Object != null && ReferenceEquals(Keys[k].Object, key.Object) || Same(ref Keys[k], ref key))); k = m_Next[k])
				steps++;

			// A long text has to be read, and a script can choose keys whose hashes collide.
			if (key.IsString)
				steps += ((string)key.Object).Length >> 2;

			if (steps > 32)
				runtime.CountText(steps);

			if (k >= 0)
				m_LastAt = k;

			return k;
		}

		public bool Set(Runtime runtime, ref Value key, ref Value value)
		{
			int k = Find(runtime, ref key);

			if (k < 0)
			{
				if (End == Keys.Length && !Grow(runtime))
					return false;

				k = End++;
				Count++;

				if (key.IsNumber && key.Number == 0)
					key.SetNumber(0); // no -0

				Keys[k].Set(ref key);
				m_Hashes[k] = HashOf(ref key);
				Link(k);
			}

			if (IsMap)
				Values[k].Set(ref value);

			return true;
		}

		void Link(int k)
		{
			ref int first = ref m_Buckets[(m_Hashes[k] ^ (int)((uint)m_Hashes[k] >> 16)) & (m_Buckets.Length - 1)];
			m_Next[k] = first;
			first = k;
		}

		// Room for one more: the holes go if they are many, or the table gets twice as large.
		bool Grow(Runtime runtime)
		{
			int size = Count > End / 2 || End < 8 ? Math.Max(4, 2 * End) : End;

			if (!runtime.Room((IsMap ? 44L : 28L) * size - (size == End ? 0 : (IsMap ? 44L : 28L) * End)) || !runtime.Work(End >> 1))
				return false;

			var keys = new Value[size];
			Value[] values = IsMap ? new Value[size] : null;
			int[] hashes = new int[size], gone = Count < End ? new int[End - Count] : null;
			int to = 0;

			for (int k = 0; k < End; k++)
			{
				if (Keys[k].IsHole)
				{
					gone[k - to] = k;
					continue;
				}

				keys[to].Set(ref Keys[k]);
				hashes[to] = m_Hashes[k];

				if (IsMap)
					values[to].Set(ref Values[k]);

				to++;
			}

			Keys = keys;
			Values = values;
			m_Hashes = hashes;
			m_Next = new int[size];
			End = to;

			if (gone != null)
				Last = Last?.Becomes(gone);

			if (m_Buckets.Length < size)
				m_Buckets = new int[size];

			for (int k = 0; k < m_Buckets.Length; k++)
				m_Buckets[k] = -1;

			for (int k = 0; k < End; k++)
				Link(k);

			return true;
		}

		public bool Remove(Runtime runtime, ref Value key)
		{
			int k = Find(runtime, ref key);

			if (k < 0)
				return false;

			ref int from = ref m_Buckets[(m_Hashes[k] ^ (int)((uint)m_Hashes[k] >> 16)) & (m_Buckets.Length - 1)];

			while (from != k)
				from = ref m_Next[from];

			from = m_Next[k];
			Keys[k].SetEmpty(Tag.Hole);

			if (IsMap)
				Values[k].SetEmpty(Tag.Undefined);

			Count--;
			return true;
		}

		public void Clear()
		{
			Keys = None;
			Values = IsMap ? None : null;
			m_Next = m_Hashes = s_None;
			m_Buckets = s_NoBuckets;
			Count = End = 0;
			Last = Last?.Becomes(null);
		}
	}

	// Which places were holes when a table was made smaller, in order; null: everything went. Nobody but walks that began before holds an old one.
	sealed class Squeeze
	{
		public int[] Gone;
		public Squeeze Next;

		public Squeeze Becomes(int[] gone)
		{
			Gone = gone;
			return Next = new Squeeze();
		}
	}

	// A walk over a table that can change on the way: what comes is seen, what goes before its turn is not.
	sealed class TablePlace
	{
		readonly Table m_Table;
		Squeeze m_Seen;
		public int At = -1;

		public TablePlace(Table table)
		{
			m_Table = table;
			m_Seen = table.Last ?? (table.Last = new Squeeze());
		}

		public bool Next()
		{
			for (; m_Seen.Next != null; m_Seen = m_Seen.Next)
			{
				int before = 0;

				if (m_Seen.Gone == null)
				{
					At = -1;
					continue;
				}

				while (before < m_Seen.Gone.Length && m_Seen.Gone[before] <= At)
					before++;

				At -= before;
			}

			while (++At < m_Table.End)
				if (!m_Table.Keys[At].IsHole)
					return true;

			return false;
		}
	}
}
