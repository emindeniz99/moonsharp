using System;
using System.Collections.Generic;

namespace JsEngine
{
	// Properties: names, reading, writing, defining. Whatever changes what a cache of a prototype relies on is in this file and ends in Changed.
	sealed partial class Runtime
	{
		readonly Names m_Names = new Names();

		// The name with this text. With add false null when no object ever had it: then no object has it now.
		public Name NameOf(string text, bool add)
		{
			if (text.Length > LongText)
				CountText(text.Length >> 3); // its hash

			Name name = m_Names.Find(text, false);

			// A script can look for texts with the same hash where the runtime of .NET does not change it from run to run: Mono, IL2CPP.
			if (m_Names.Steps > 0)
			{
				CountText(m_Names.Steps);
				m_Names.Steps = 0;
			}

			if (name == null && add)
			{
				Charge(Name.Bytes + 24 + 2 * text.Length);
				name = m_Names.Find(text, true);
			}

			return name;
		}

		// ---- objects and values ----

		public JsObject PropertiesOf(JsFunction f)
		{
			if (f.Shape == null)
			{
				f.Shape = f.Code == null || !f.Code.IsGenerator && !f.Code.IsAsync ? FunctionShape : m_SpecialShapes[(f.Code.IsGenerator ? 1 : 0) + (f.Code.IsAsync ? 2 : 0)];

				AddProperty(f, NameLength, Flags.Configurable, Value.Of((double)(f.Code != null ? f.Code.Length : f.Length)));
				AddProperty(f, NameName, Flags.Configurable, Value.Of(f.Name ?? ""));

				if (f.Code != null && f.Code.IsGenerator)
				{
					Charge(PlainObject.Bytes);
					AddProperty(f, NamePrototype, Flags.Writable, Value.Of(new PlainObject(NewRoot(f.Code.IsAsync ? AsyncGeneratorProto : GeneratorProto))));
				}
				else if (f.Code != null && f.IsConstructor)
				{
					Charge(PlainObject.Bytes + 100);
					var proto = new PlainObject(ObjectShape);
					AddProperty(proto, NameConstructor, Flags.Writable | Flags.Configurable, Value.Of(f));
					AddProperty(f, NamePrototype, f.IsClass ? Flags.None : Flags.Writable, Value.Of(proto));
				}
			}

			return f;
		}

		// The object that has the properties of a value of a script that is one, else null.
		public JsObject ObjectOf(ref Value v)
		{
			return v.IsFunction ? PropertiesOf((JsFunction)v.Object) : v.HasProperties ? (JsObject)v.Object : null;
		}

		// The value that a script sees for an object: the other way round.
		public static Value ValueOf(JsObject o)
		{
			return o == null ? Value.Null : Value.Of(o);
		}

		// Where the search for a property of a value begins, or null and an error.
		internal JsObject StartOf(ref Value v, Name name, string what)
		{
			switch (v.Type)
			{
				case Tag.Object:
				case Tag.Array:
					return (JsObject)v.Object;
				case Tag.Function:
					return PropertiesOf((JsFunction)v.Object);
				case Tag.String:
				case Tag.Rope:
					return StringProto;
				case Tag.Symbol:
					return SymbolProto;
				case Tag.Number:
					return NumberProto;
				case Tag.Boolean:
					return BooleanProto;
				case Tag.BigInt:
					return m_BigIntProto;
				default:
					{
						FunctionCode code;
						int pc;

						// The N of an instruction that takes a value apart is 1.
						if (what == "read" && Running(out code, out pc) && code.Code[pc].Op == Op.GetField && code.Code[pc].N == 1)
						{
							NotTakenApart(ref v, name.Text);
							return null;
						}
					}

					FailType("Cannot " + what + " properties of " + (v.Is(Tag.Null) ? "null" : "undefined") + " (" + (what == "set" ? "setting" : "reading") + " '" + name + "')");
					return null;
			}
		}

		// ---- changes ----

		// Names or flags of o are other ones now. Caches keep what they found in a prototype while Epoch stays.
		void Changed(JsObject o)
		{
			if (o.IsProto)
				Epoch++;
		}

		public void AddProperty(JsObject o, Name name, Flags flags, Value value)
		{
			int k = o.Shape.Count;

			if (k == o.Places)
			{
				int length = o.Slots.Length < 4 ? 4 : 2 * o.Slots.Length;
				Charge(16 * (length - o.Slots.Length) + 24);
				Array.Resize(ref o.Slots, length);
			}

			o.Slot(k).Set(ref value);
			Shape next = o.Shape = o.Shape.With(name, flags);

			if (next.IsNew || next.IsOwn)
			{
				Charge(next.IsOwn ? 80 : Shape.Bytes);
				next.IsNew = false;
			}

			Changed(o);
		}

		// The same names with one left out (remove), with other flags for one, or with another prototype.
		void Rebuild(JsObject o, JsObject proto, int slot, bool remove, Flags flags)
		{
			Shape old = o.Shape;

			// An object that is used as a map: delete units[id].
			if (remove && old.IsOwn && old.Count > Shape.MostShared / 2)
			{
				int last = old.Count - 1;
				Charge(Shape.Bytes);
				m_Countdown -= last >> 5;
				o.Shape = old.Without(slot);
				o.CloseSlot(slot, last);
				Changed(o);
				return;
			}

			Charge(Shape.Bytes + 40 * old.Count);
			m_Countdown -= old.Count;
			Shape shape = proto == old.Proto ? old.Root : NewRoot(proto);

			for (int k = 0; k < old.Count; k++)
			{
				if (k == slot && remove)
					continue;

				if (remove && k > slot)
					o.Slot(k - 1).Set(ref o.Slot(k));

				shape = shape.With(old.KeyOf(k), k == slot ? flags : old.FlagsOf(k));
			}

			if (remove)
				o.Slot(old.Count - 1).SetEmpty(Tag.Undefined);

			o.Shape = shape;
			Changed(o);
		}

		// Only these flags stay, on all names. Private ones are no properties.
		void RestrictNames(JsObject o, Flags keep)
		{
			Shape old = o.Shape, shape = old.Root;
			Charge(Shape.Bytes + 40 * old.Count);
			m_Countdown -= old.Count;

			for (int k = 0; k < old.Count; k++)
				shape = shape.With(old.KeyOf(k), old.KeyOf(k).IsPrivate ? old.FlagsOf(k) : old.FlagsOf(k) & (keep | Flags.Accessor));

			o.Shape = shape;
			Changed(o);
		}

		// The shape without names of objects with this prototype.
		internal Shape NewRoot(JsObject proto)
		{
			// The characters of new String("..") are read-only for its heirs too.
			var elements = proto != null ? proto.Data as JsArray : null;

			if (elements != null && elements.Odd != null && elements.Odd.Text != null && elements.Odd.Text.Value.IsText && Rope.LengthOf(elements.Odd.Text.Value.Object) > 0)
				m_HasOdd = true;

			if (proto != null && !proto.IsProto)
			{
				// Until now nothing told the caches about changes of this object.
				proto.IsProto = true;
				m_ViewIsProto |= proto.Kind == ObjectKind.View;
				Epoch++;
			}

			return new Shape(proto);
		}

		bool SetPrototype(JsObject o, JsObject proto)
		{
			if (m_HasProxy && ProxyOf(o) != null)
			{
				bool done;
				return ChangePrototype(o, proto, out done) && (done || FailType("'setPrototypeOf' on proxy: trap returned falsish for property 'undefined'"));
			}

			if (o.Shape.Proto == proto)
				return true;

			if (o == ObjectProto)
				return FailType("Immutable prototype object 'Object.prototype' cannot have their prototype set");

			if (!CanHavePrototype(o, proto))
				return FailType(o.IsClosed ? NameOfObject(o) + " is not extensible" : "Cyclic __proto__ value");

			Rebuild(o, proto, -1, false, 0);
			m_Deletes++; // for (k in o): what came from the old one is gone

			// The loop writes behind the last element of others without a look at their prototypes.
			if (o is JsArray && EndsAtProxy(o))
				MakeOdd((JsArray)o);

			return true;
		}

		bool CanHavePrototype(JsObject o, JsObject proto)
		{
			if (o.Shape.Proto == proto)
				return true;

			if (o.IsClosed || o == ObjectProto)
				return false;

			for (JsObject p = proto; p != null; p = Above(p))
				if (p == o)
					return false;

			return true;
		}

		public void Define(JsObject o, Name name, Flags flags, Value value)
		{
			int slot = o.Shape.Find(name);

			if (slot < 0)
			{
				AddProperty(o, name, flags, value);
				return;
			}

			if (o.Shape.FlagsOf(slot) != flags)
				Rebuild(o, o.Shape.Proto, slot, false, flags);

			o.Slot(slot).Set(ref value);
			Forget(o, name);

			// Another getter under the same name: who remembers what the one before gave has to ask again.
			if ((flags & Flags.Accessor) != 0)
				Changed(o);
		}

		// new f() makes objects of another prototype from now on.
		void Forget(JsObject o, Name name)
		{
			if (o.Kind == ObjectKind.Function && name == NamePrototype)
				((JsFunction)o).Instance = null;
		}

		void DefineAccessors(ref Value v, Name name, ref Value getter, ref Value setter, Flags flags)
		{
			JsObject o = ObjectOf(ref v);
			int slot = o.Shape.Find(name);
			var pair = new Accessor();
			Charge(32);

			// The getter and the setter of one name come one after the other.
			if (slot >= 0 && (o.Shape.FlagsOf(slot) & Flags.Accessor) != 0)
			{
				var before = (Accessor)o.Slot(slot).Object;
				pair.Getter = before.Getter;
				pair.Setter = before.Setter;
			}

			if (getter.IsFunction) pair.Getter = (JsFunction)getter.Object;
			if (setter.IsFunction) pair.Setter = (JsFunction)setter.Object;

			Define(o, name, flags | Flags.Accessor, Value.Of(Tag.Literal, pair));
		}

		// otherwise: the prototype when f names none that is an object. Null: a getter failed.
		Shape MakeInstance(JsFunction f, JsObject otherwise = null)
		{
			JsObject properties = PropertiesOf(f), proto;
			int slot = properties.Shape.Find(NamePrototype), own, before;
			bool isPlain = slot >= 0 && (properties.Shape.FlagsOf(slot) & Flags.Accessor) == 0;

			if (isPlain)
				proto = ObjectOf(ref properties.Slot(slot));
			else
			{
				Value self = Value.Of(f);

				if (!Hold(1, out own, out before))
					return null;

				bool ok = Get(ref self, NamePrototype, own);
				proto = ok ? ObjectOf(ref Stack[own]) : null;
				m_NativeTop = before;

				if (!ok)
					return null;
			}

			if (proto == null && !IsAlive(f))
				return null;

			if (proto == null && otherwise != null)
				return RootOf(otherwise);

			Shape shape = NewRoot(proto ?? ObjectProto);

			if (isPlain)
				f.Instance = shape;

			return shape;
		}

		JsFunction m_ReadFor; // whose prototype ReadPrototype got already
		Shape m_ReadShape;

		bool HasPrototype(JsFunction target, Shape shape)
		{
			m_ReadFor = target;
			m_ReadShape = shape;
			return true;
		}

		// For a constructor that calls scripts: the standard reads the prototype for the new object before that, and only a getter can tell.
		// from: what NewTarget was at the start, when a script ran since then.
		internal bool ReadPrototype(JsObject usual, JsFunction from = null)
		{
			JsFunction target = from ?? NewTarget;

			if (target == null || target.Instance != null)
				return true;

			Shape shape = MakeInstance(target, usual);

			if (!ReferenceEquals(NewTarget, target))
				NewTarget = target;

			return shape != null && HasPrototype(target, shape);
		}

		// The usual prototype is that of the realm of a function, and a proxy that was revoked has none.
		bool IsAlive(JsFunction f)
		{
			while (f != null && f.Native != null)
			{
				var bound = f.Native.Target as BoundFunction;
				var proxy = f.Native.Target as ProxyTarget;

				if (proxy != null && proxy.Target == null)
					return FailType("Cannot perform 'get' on a proxy that has been revoked");

				f = bound != null ? bound.Target : proxy != null ? proxy.Target as JsFunction : null;
			}

			return true;
		}

		// What a class of the library made for a class of a script that extends it.
		bool Adopt(int at, JsFunction target)
		{
			JsObject o = ObjectOf(ref Stack[at]);

			// new.target is nothing to the constructor Proxy.
			if (m_HasProxy && ProxyOf(o) != null)
				return true;

			Shape shape = target.Instance ?? (target == m_ReadFor ? m_ReadShape : MakeInstance(target, o.Shape.Proto));
			m_ReadFor = null;
			return shape != null && (shape.Proto == o.Shape.Proto || SetPrototype(o, shape.Proto));
		}

		// ---- reading ----

		// A name that nothing in the program declares: a let of another script, or a property of the global object.
		bool ReadGlobal(ref PropertyCache c, Name name, int to)
		{
			ScriptVariable other;

			if (m_ScriptVariables.TryGetValue(name.Text, out other))
				return other.Cell.Value.IsHole ? Fail("ReferenceError", "Cannot access '" + name + "' before initialization") : Return(to, other.Cell.Value);

			int slot = Global.Shape.Find(name);

			if (slot < 0 || (Global.Shape.FlagsOf(slot) & Flags.Accessor) != 0)
			{
				bool found;

				if (!HasGlobal(name, out found))
					return false;

				if (found)
					return GetFrom(Global, Value.Of(Global), name, to);

				return Fail("ReferenceError", LeftOut.NotDefined(name.ToString()));
			}

			c.Shape = Global.Shape;
			c.Slot = slot;
			Stack[to].Set(ref Global.Slot(slot));
			return true;
		}

		bool WriteGlobal(ref PropertyCache c, Name name, Value value, bool strict)
		{
			ScriptVariable other;

			if (m_ScriptVariables.TryGetValue(name.Text, out other))
			{
				if (other.Cell.Value.IsHole)
					return Fail("ReferenceError", "Cannot access '" + name + "' before initialization");

				if (other.IsConstant)
					return FailType("Assignment to constant variable.");

				other.Cell.Value.Set(ref value);
				return true;
			}

			int slot = Global.Shape.Find(name);

			if (slot >= 0 && (Global.Shape.FlagsOf(slot) & (Flags.Accessor | Flags.Writable)) == Flags.Writable)
			{
				c.Shape = Global.Shape;
				c.Slot = slot;
				Global.Slot(slot).Set(ref value);
				return true;
			}

			if (slot < 0 && (strict || m_Frames[m_FrameCount - 1].Function.Code.IsStrictAt(m_Pc)))
			{
				bool found;

				if (!HasGlobal(name, out found))
					return false;

				if (!found)
					return Fail("ReferenceError", LeftOut.NotDefined(name.ToString()));
			}

			Value self = Value.Of(Global);
			return Put(ref self, name, ref value);
		}

		readonly PlainObject m_ArrayMirror = new PlainObject(null), m_FunctionMirror = new PlainObject(null);

		internal static void Remember(ref PropertyCache c, Shape shape, PlainObject holder, int slot, Shape next, int epoch)
		{
			c.Shape = shape;
			c.Holder = holder;
			c.Slot = slot;
			c.Next = next;
			c.Epoch = epoch;
		}

		// Each place in a script remembers one shape. The constructor of a class with heirs, and a loop over objects of several classes, meet more:
		// this has the last answers of all places, by shape and name.
		readonly SecondCache[] m_Seconds = new SecondCache[1 << 9];
		int m_SecondTurn;

		bool IsSecond(ref SecondCache second, ref PropertyCache c, Shape shape, Name name, CacheKind kind)
		{
			if (!ReferenceEquals(second.First.Shape, shape) || !ReferenceEquals(second.Name, name) || second.Kind != kind || second.First.Epoch != Epoch)
				return false;

			// The place may never see its old shape again.
			if ((++m_SecondTurn & 15) == 0)
				c = second.First;

			return true;
		}

		ref SecondCache SecondOf(Shape shape, Name name, CacheKind kind) { return ref m_Seconds[(uint)((shape.Place + (int)kind) * 1640531527 ^ name.Hash) * 2654435761u >> 23]; }

		void RememberSecond(ref PropertyCache c, Shape shape, Name name, CacheKind kind)
		{
			if (!ReferenceEquals(c.Shape, shape))
				return;

			ref SecondCache second = ref SecondOf(shape, name, kind);
			second.First = c;
			second.Name = name;
			second.Kind = kind;
		}

		// The same for a getter or a setter of a prototype. Shape stays null, so that the loop does not take its slot for a value.
		internal static void RememberAccessor(ref PropertyCache c, Shape shape, PlainObject holder, int slot, int epoch)
		{
			Remember(ref c, null, holder, slot, shape, epoch);
		}

		internal bool IsRemembered(ref Value v, ref PropertyCache c)
		{
			return c.Shape == null && c.Epoch == Epoch && v.IsObject && ((PlainObject)v.Object).Shape == c.Next;
		}

#if JSENGINE_PACKAGE
		// For the code of packages (../Modules/Package): their names have this mark, and Originals reads them.
		public delegate bool ReadNative(ref Value v, ref PropertyCache c, Name name, int to);
		public ReadNative ReadOriginal;
		public string OriginalMark;
		public object Originals;
#endif

		bool ReadField(ref Value v, ref PropertyCache c, Name name, int to)
		{
#if JSENGINE_PACKAGE
			if (name.Description != null && ReferenceEquals(name.Description, OriginalMark))
				return ReadOriginal(ref v, ref c, name, to);

#endif
			if (v.IsObject)
			{
				var o = (PlainObject)v.Object;
				ref SecondCache second = ref SecondOf(o.Shape, name, CacheKind.Read);

				if (IsSecond(ref second, ref c, o.Shape, name, CacheKind.Read))
				{
					int slot = second.First.Slot;

					if (slot < 0)
						Stack[to].SetEmpty(Tag.Undefined);
					else
						Stack[to].Set(ref (second.First.Holder ?? o).At(slot));

					return true;
				}
			}

			// A method of a text: the loop looks at objects only.
			if (v.IsString && StringProto.Shape == c.Shape && c.Holder == null && c.Epoch == Epoch && c.Slot >= 0)
			{
				Stack[to].Set(ref StringProto.At(c.Slot));
				return true;
			}

			// A static member of a class, f.call.
			if (v.IsFunction && ReferenceEquals(((JsFunction)v.Object).Shape, c.Shape) && c.Epoch == Epoch && c.Slot >= 0 && c.Shape != null)
			{
				Stack[to].Set(ref (c.Holder != null ? ref c.Holder.At(c.Slot) : ref ((JsFunction)v.Object).Slots[c.Slot]));
				return true;
			}

			if (IsRemembered(ref v, ref c))
				return CallGetter((Accessor)c.Holder.At(c.Slot).Object, v, to);

			JsObject start = v.IsString ? StringProto : StartOf(ref v, name, "read");

			if (start == null)
				return false;

			// The same for a function.
			if (start.Shape == c.Shape && c.Epoch == Epoch && c.Slot >= 0)
			{
				Stack[to].Set(ref (c.Holder != null ? ref c.Holder.At(c.Slot) : ref start.Slot(c.Slot)));
				return true;
			}

			if (name.IsPrivate)
			{
				JsObject at = PrivateHolder(start, name);
				int slot = at != null ? at.Shape.Find(name) : -1;

				if (slot >= 0 && (at.Shape.FlagsOf(slot) & Flags.Accessor) == 0 && (at == start || !start.Shape.IsOwn && at is PlainObject))
					Remember(ref c, start.Shape, at == start ? null : (PlainObject)at, slot, null, Epoch);

				return ReadPrivate(start, v, name, to);
			}

			if (ReadLength(ref v, name, to))
				return true;

			for (JsObject o = start; o != null; o = Above(o))
			{
				int slot = o.Shape.Find(name);

				if (slot < 0)
					continue;

				var holder = o as PlainObject;

				if ((o.Shape.FlagsOf(slot) & Flags.Accessor) != 0)
				{
					var pair = (Accessor)o.Slot(slot).Object;

					// The length of a typed array, asked in each round of a loop: the next time without the call, while no prototype changes.
					if (pair.Getter != null && pair.Getter == m_ViewLength && start.Kind == ObjectKind.View)
					{
						m_LengthShape = start.Shape;
						m_LengthEpoch = Epoch;
					}
					else if (o != start && !start.Shape.IsOwn && holder != null)
						RememberAccessor(ref c, start.Shape, holder, slot, Epoch);

					return CallGetter(pair, v, to);
				}

				if (o == ArrayProto || o == FunctionProto)
				{
					// The loop reads from a PlainObject: one that has the same values behind its first ones.
					holder = o == ArrayProto ? m_ArrayMirror : m_FunctionMirror;
					holder.Slots = o.Slots;
					slot += PlainObject.Inline;
				}

				if (o == start || !start.Shape.IsOwn && holder != null)
				{
					Remember(ref c, start.Shape, o == start ? null : holder, o == start ? start.Shape.Find(name) : slot, null, Epoch);
					RememberSecond(ref c, start.Shape, name, CacheKind.Read);
				}

				if (holder != o)
					slot = o.Shape.Find(name);

				Stack[to].Set(ref o.Slot(slot));
				return true;
			}

			if (EndsAtProxy(start))
				return GetKey(start, -1, name, v, to);

			JsArray above = name == NameLength ? ArrayAbove(start) : null;

			if (above != null)
			{
				Stack[to].SetNumber(above.Size);
				return true;
			}

			if (!start.Shape.IsOwn)
			{
				Remember(ref c, start.Shape, null, -1, null, Epoch);
				RememberSecond(ref c, start.Shape, name, CacheKind.Read);
			}

			Stack[to].SetEmpty(Tag.Undefined);
			return true;
		}

		// Where a private name of an object is: in itself, or for a method in the prototype that its brand holds. Null: the class did not make it. The prototypes that
		// it has now do not matter.
		JsObject PrivateHolder(JsObject o, Name name)
		{
			int slot = name.Brand == null ? -1 : o.Shape.Find(name.Brand);
			return name.Brand == null ? o : slot >= 0 ? ObjectOf(ref o.Slot(slot)) : null;
		}

		bool ReadPrivate(JsObject o, Value self, Name name, int to)
		{
			JsObject holder = PrivateHolder(o, name);
			int slot = holder != null ? holder.Shape.Find(name) : -1;

			if (slot < 0)
				return FailType("Cannot read private member " + name + " from an object whose class did not declare it");

			if ((holder.Shape.FlagsOf(slot) & Flags.Accessor) == 0)
			{
				Stack[to].Set(ref holder.Slot(slot));
				return true;
			}

			var pair = (Accessor)holder.Slot(slot).Object;
			return pair.Getter != null ? CallGetter(pair, self, to) : FailType("'" + name + "' was defined without a getter");
		}

		bool WritePrivate(JsObject o, Value self, Name name, ref Value value)
		{
			JsObject holder = PrivateHolder(o, name);
			int slot = holder != null ? holder.Shape.Find(name) : -1;

			if (slot < 0)
				return FailType("Cannot write private member " + name + " to an object whose class did not declare it");

			Flags flags = holder.Shape.FlagsOf(slot);

			if ((flags & Flags.Accessor) != 0)
			{
				var pair = (Accessor)holder.Slot(slot).Object;
				return pair.Setter != null ? CallWith(pair.Setter, self, 1, value, Top()) : FailType("'" + name + "' was defined without a setter");
			}

			if ((flags & Flags.Writable) == 0)
				return FailType("Private method '" + name + "' is not writable");

			holder.Slot(slot).Set(ref value);
			return true;
		}

		internal bool ReadLength(ref Value v, Name name, int to)
		{
			if (name != NameLength)
				return false;

			if (v.IsObject && ((PlainObject)v.Object).Shape == m_LengthShape && m_LengthEpoch == Epoch)
			{
				Stack[to].SetNumber(((ElementView)((PlainObject)v.Object).Data).Length);
				return true;
			}

			if (!v.IsArray && !v.IsText)
				return false;

			Stack[to].SetNumber(v.IsArray ? ((JsArray)v.Object).Size : Rope.LengthOf(v.Object));
			return true;
		}

		// Object.create(Array.prototype).length: an array has it in no shape.
		JsArray ArrayAbove(JsObject o)
		{
			while (o != null && o.Kind != ObjectKind.Array)
				o = o.Shape.Proto;

			return o as JsArray;
		}

		internal bool CallGetter(Accessor pair, Value self, int to)
		{
			if (pair.Getter != null)
				return CallWith(pair.Getter, self, 0, default(Value), to);

			if (pair.Cell != null)
				Stack[to].Set(ref pair.Cell.Value);
			else
				Stack[to].SetEmpty(Tag.Undefined);

			return true;
		}

		// v[name], without a cache. name can be null: no object has it.
		public bool Get(ref Value v, Name name, int to)
		{
			JsObject start = StartOf(ref v, name, "read");

			if (start == null)
				return false;

			return name != null && ReadLength(ref v, name, to) || GetFrom(start, v, name, to);
		}

		// The property of start or its prototypes; a getter gets self.
		bool GetFrom(JsObject start, Value self, Name name, int to)
		{
			if (name != null && name.IsPrivate)
				return ReadPrivate(start, self, name, to);

			if (name != null)
			{
				for (JsObject o = start; o != null; o = Above(o))
				{
					int slot = o.Shape.Find(name);

					if (slot < 0)
						continue;

					if ((o.Shape.FlagsOf(slot) & Flags.Accessor) != 0)
						return CallGetter((Accessor)o.Slot(slot).Object, self, to);

					Stack[to].Set(ref o.Slot(slot));
					return true;
				}

				if (EndsAtProxy(start))
					return GetKey(start, -1, name, self, to);

				JsArray above = name == NameLength ? ArrayAbove(start) : null;

				if (above != null)
				{
					Stack[to].SetNumber(above.Size);
					return true;
				}
			}

			Stack[to].SetEmpty(Tag.Undefined);
			return true;
		}

		// "12" is the same key as 12.
		public static int IndexOf(string key)
		{
			ReadOnlySpan<char> s = key;

			if (s.Length == 0 || s.Length > 9 || s[0] < '0' || s[0] > '9' || s[0] == '0' && s.Length > 1)
				return -1;

			int n = 0;

			for (int k = 0; k < s.Length; k++)
			{
				if (s[k] < '0' || s[k] > '9')
					return -1;

				n = 10 * n + (s[k] - '0');
			}

			return n;
		}

		// A key as a script has it: a place among the elements, or else a name. With add false name is null for one that no object has.
		internal bool KeyOf(ref Value key, bool add, out int at, out Name name)
		{
			name = null;
			at = -1;

			if (key.IsNumber && key.Number >= 0 && key.Number < 1e9 && (int)key.Number == key.Number)
			{
				at = (int)key.Number;
				return true;
			}

			if (key.Is(Tag.Symbol))
			{
				name = (Name)key.Object;
				return true;
			}

			string text;
			Value simple;

			// An object can stand for a symbol.
			if (key.HasProperties)
				return ToPrimitive(ref key, true, out simple) && KeyOf(ref simple, add, out at, out name);

			if ((text = ToText(ref key)) == null)
				return false;

			at = IndexOf(text);

			if (at < 0)
				name = NameOf(text, add);

			return true;
		}

		// The elements of an object, or null.
		static JsArray ElementsOf(JsObject o) { return o as JsArray ?? o.Data as JsArray ?? (o.Data != null ? HiddenItems.Of(o) : null); }

		JsArray AddElements(JsObject o)
		{
			Charge(JsArray.Bytes);
			var elements = new JsArray(ArrayShape, new Value[0], 0);

			if (o.Data == null)
				o.Data = elements;
			else
				AddProperty(o, HiddenItems.Name, Flags.None, Value.Of(elements));

			return elements;
		}

		static bool FindItem(JsObject from, int at, out Value value)
		{
			if (from.Kind == ObjectKind.View)
			{
				var view = (ElementView)from.Data;
				bool isThere = at < view.Length;
				value = isThere ? view.Item(at) : Value.Undefined;
				return isThere;
			}

			JsArray o = ElementsOf(from);

			if (o == null)
			{
				value = Value.Undefined;
				return false;
			}

			if (at < o.Near)
			{
				value = o.Items[at];

				if (!value.IsHole)
					return true;
			}

			var far = o.Data as FarItems;
			Cell cell = null;

			if (far != null)
				far.TryGet(at, out cell);

			value = cell != null ? cell.Value : Value.Undefined;
			return cell != null;
		}

		Value ItemOf(JsArray o, int at)
		{
			Value item;
			FindItem(o, at, out item);
			return item;
		}

		static Accessor AccessorAt(JsObject o, int at)
		{
			JsArray elements = ElementsOf(o);
			return elements != null && elements.Odd != null ? elements.Odd.AccessorAt(at) : null;
		}

		// ---- typed arrays ----

		bool m_ViewIsProto; // some object has a typed array as its prototype: until then only an object itself can be one

#pragma warning disable 0649 // a game can leave typed arrays out
		JsFunction m_ViewLength; // the getter in the library
#pragma warning restore 0649
		Shape m_LengthShape; // typed arrays of this shape have it
		int m_LengthEpoch;

		// Whether a name is a number as the language writes it, such as "1.5" or "-0": a typed array has no such element and its prototypes are not asked.
		bool IsNumeral(Name name) { return name != null && IsNumeral(name.Text); }

		public bool IsNumeral(string text)
		{
			if (string.IsNullOrEmpty(text) || text[0] > '9' && text[0] != 'I' && text[0] != 'N')
				return false;

			Value v = Value.Of(text);
			double d;
			return text == "-0" || ToNumber(ref v, out d) && NumberText(d) == text;
		}

		// The first typed array among o and its prototypes, for a key that is a number; null if a plain object before it has the key.
		JsObject ViewFor(JsObject o, int at, Name name)
		{
			if (o == null || o.Kind != ObjectKind.View && !m_ViewIsProto || at < 0 && !IsNumeral(name))
				return null;

			for (; o != null; o = Above(o))
			{
				Value item;

				if (o.Kind == ObjectKind.View)
					return o;

				if (at >= 0 ? FindItem(o, at, out item) : o.Shape.Find(name) >= 0)
					return null;
			}

			return null;
		}

		// at is -1 for a number that is no place. The value becomes a number first, which can run a script and change the length.
		bool WriteView(JsObject o, int at, ref Value value)
		{
			var view = (ElementView)o.Data;
			double d;

			if (view.Big != null)
			{
				BigInt n;

				if (!BigInts.ToBigInt(value, out n))
					return false;

				if (at >= 0 && at < view.Length)
					view.SetBits(at, n.Bits);

				return true;
			}

			if (!ToNumber(ref value, out d))
				return false;

			view.TrySet(at, d);
			return true;
		}

		// o[key] of a typed array; false: it is none.
		bool ReadView(PlainObject o, double key, int to)
		{
			if (o.Kind != ObjectKind.View)
				return false;

			var view = (ElementView)o.Data;
			int at = (int)key;
			double d;

			if (at == key && view.TryGet(at, out d))
				Stack[to].SetNumber(d);
			else if (view.Big != null && at == key && at >= 0 && at < view.Length)
				Stack[to] = view.Item(at);
			else
				Stack[to].SetEmpty(Tag.Undefined);

			return true;
		}

		public bool ReadElement(ref Value v, ref Value key, int to)
		{
			int at;
			Name name;

			if (key.IsNumber && v.IsObject && ReadView((PlainObject)v.Object, key.Number, to))
				return true;

			if (v.IsNullish)
			{
				string text;

				// Nobody asks an object for its text any more.
				if (key.HasProperties)
					return FailType("Cannot read properties of " + TextOf(v));

				return (text = ToText(ref key)) != null && StartOf(ref v, NameOf(text, true), "read") != null;
			}

			// An object as a map: the same as below, without the ways that it does not need.
			if (v.IsObject && key.IsString && IndexOf((string)key.Object) < 0)
			{
				var o = (PlainObject)v.Object;
				name = NameOf((string)key.Object, m_HasProxy);
				int slot = name != null ? o.Shape.Find(name) : -1;

				if (slot < 0 && ViewFor(o, -1, name) != null)
				{
					Stack[to].SetEmpty(Tag.Undefined);
					return true;
				}

				if (slot >= 0 && (o.Shape.FlagsOf(slot) & Flags.Accessor) == 0)
				{
					Stack[to].Set(ref o.Slot(slot));
					return true;
				}

				return GetFrom(o, v, name, to);
			}

			Value self = v;

			if (!KeyOf(ref key, m_HasProxy, out at, out name))
				return false;

			if (at < 0)
			{
				if (ViewFor(ObjectOf(ref self), -1, name) == null)
					return Get(ref self, name, to);

				Stack[to].SetEmpty(Tag.Undefined);
				return true;
			}

			if (self.IsText)
			{
				string s = Rope.TextOf(self.Object);

				if (at < s.Length)
				{
					Stack[to].SetObject(Tag.String, Character(s[at]));
					return true;
				}
			}

			JsObject start = StartOf(ref self, null, "read");

			if (EndsAtProxy(start))
				return GetKey(start, at, null, self, to);

			for (JsObject o = start; o != null; o = Above(o))
			{
				Value found;

				if (FindItem(o, at, out found))
				{
					Stack[to].Set(ref found);
					return true;
				}

				Accessor pair = m_HasOdd ? AccessorAt(o, at) : null;

				if (pair != null)
					return CallGetter(pair, self, to);
				if (o.Kind == ObjectKind.View)
					break;
			}

			Stack[to].SetEmpty(Tag.Undefined);
			return true;
		}

		bool HasElement(ref Value key, ref Value v, int to)
		{
			JsObject o = ObjectOf(ref v);

			if (o == null)
			{
				string text = "", other = "";

				if (key.HasProperties)
					return FailType("Cannot use 'in' operator to search for '" + ReceiverText(key) + "' in " + TextOf(v));

				return (text = ToText(ref key)) != null && (other = ToText(ref v)) != null && FailType("Cannot use 'in' operator to search for '" + text + "' in " + other);
			}

			bool isArray = v.IsArray;
			int at;
			Name name;

			if (!KeyOf(ref key, m_HasProxy, out at, out name))
				return false;

			if (name != null && name.IsPrivate)
			{
				JsObject holder = PrivateHolder(o, name);
				return Return(to, holder != null && holder.Shape.Find(name) >= 0);
			}

			bool found = name == NameLength && ArrayAbove(o) != null;
			JsObject view = ViewFor(o, at, name);

			if (view != null)
			{
				Value item;
				Stack[to].SetBoolean(at >= 0 && FindItem(view, at, out item));
				return true;
			}

			if (!found && EndsAtProxy(o))
				return HasKey(o, at, name, out found) && Return(to, found);

			for (; o != null && !found; o = Above(o))
			{
				Value item;
				found = at >= 0 ? FindItem(o, at, out item) || m_HasOdd && AccessorAt(o, at) != null : name != null && o.Shape.Find(name) >= 0;
			}

			Stack[to].SetBoolean(found);
			return true;
		}

		// ---- writing ----

		bool WriteField(ref Value v, ref PropertyCache c, Name name, ref Value value, bool defines = false)
		{
			CacheKind kind = defines ? CacheKind.Define : CacheKind.Write;

			if (v.IsObject)
			{
				var p = (PlainObject)v.Object;
				ref SecondCache second = ref SecondOf(p.Shape, name, kind);

				if (IsSecond(ref second, ref c, p.Shape, name, kind))
				{
					int place = second.First.Slot;

					if (second.First.Next == null)
					{
						p.At(place).Set(ref value);
						return true;
					}

					if (place < p.Room && !p.IsProto && !p.IsClosed)
					{
						p.At(place).Set(ref value);
						p.Shape = second.First.Next;
						return true;
					}
				}
			}

			if (!defines && IsRemembered(ref v, ref c))
			{
				JsFunction setter = ((Accessor)c.Holder.At(c.Slot).Object).Setter;

				if (setter != null)
					return CallWith(setter, v, 1, value, Top());
			}

			JsObject o = StartOf(ref v, name, "set");

			if (o == null)
				return false;

			Shape before = o.Shape;
			int epoch = Epoch;
			int slot = before.Find(name);

			if (slot >= 0 && v.HasItems && (before.FlagsOf(slot) & (Flags.Writable | Flags.Accessor)) == Flags.Writable && !(v.IsArray && name == NameLength) && !(defines && (name.IsPrivate || before.FlagsOf(slot) != Flags.All)))
			{
				Remember(ref c, before, null, slot, null, epoch);
				RememberSecond(ref c, before, name, kind);
				o.Slot(slot).Set(ref value);
				return true;
			}

			if (defines)
			{
				if (name.IsPrivate && slot >= 0)
					return FailType("Cannot initialize " + name + " twice on the same object");

				if (m_HasProxy && !name.IsPrivate && ProxyOf(o) != null)
				{
					bool done;
					var d = new Descriptor { Has = Parts.Value | (Parts)Flags.All, Flags = Flags.All, Value = value };
					return DefineOwn(o, -1, name, ref d, true, out done);
				}

				if (!CanDefine(o, name))
					return false;

				Define(o, name, Flags.All, value);
			}
			else
			{
				bool calls = slot < 0 && FindSetter(ref c, before, name);

				if (!Put(ref v, name, ref value))
					return false;

				if (calls)
					return true; // what it did is not what the next assignment does
			}

			// A name was added, and nothing else happened: the next object of this shape can do the same.
			// (The length of an array takes names from 10^9 on away, and `before` is no shape any more then if it was the array's own.)
			if (v.HasItems && slot < 0 && epoch == Epoch && !o.Shape.IsOwn && !before.IsOwn && o.Shape == before.With(name) && !EndsAtProxy(o))
			{
				Remember(ref c, before, null, before.Count, o.Shape, epoch);
				RememberSecond(ref c, before, name, kind);
			}

			return true;
		}

		// Whether an assignment is going to call a setter of a prototype. Remembers it.
		bool FindSetter(ref PropertyCache c, Shape shape, Name name)
		{
			for (JsObject o = shape.IsOwn ? null : shape.Proto; o != null; o = o.Shape.Proto)
			{
				int slot = o.Shape.Find(name);

				if (slot < 0)
					continue;

				var holder = o as PlainObject;

				if ((o.Shape.FlagsOf(slot) & Flags.Accessor) == 0)
					return false;

				if (holder != null)
					RememberAccessor(ref c, shape, holder, slot, Epoch);

				return true;
			}

			return false;
		}

		// v[name] = value.
		public bool Put(ref Value v, Name name, ref Value value)
		{
			JsObject start = StartOf(ref v, name, "set");

			if (start == null)
				return false;

			if (name.IsPrivate)
				return WritePrivate(start, v, name, ref value);

			if (v.IsArray && name == NameLength)
				return SetLength((JsArray)start, ref value);

			if (EndsAtProxy(start))
				return PutThrough(start, -1, name, value, v);

			for (JsObject o = start; o != null; o = Above(o))
			{
				int slot = o.Shape.Find(name);

				if (slot < 0)
					continue;

				Flags flags = o.Shape.FlagsOf(slot);

				if ((flags & Flags.Accessor) != 0)
				{
					var pair = (Accessor)o.Slot(slot).Object;

					if (pair.Setter == null)
						return Refuse("Cannot set property " + name + " of " + NameOfObject(ref v) + " which has only a getter");

					return CallWith(pair.Setter, v, 1, value, Top());
				}

				if ((flags & Flags.Writable) == 0)
					return Refuse(ReadOnly(name, ref v));

				// For a number or a text the search starts at its prototype, which is not what is written to.
				if (o != start || !v.HasProperties)
					break;

				o.Slot(slot).Set(ref value);
				Forget(o, name);
				return true;
			}

			if (!v.HasProperties)
			{
				int at = v.IsText ? IndexOf(name.Text) : -1;
				return Refuse(v.IsText && (name == NameLength || at >= 0 && at < TextOf(v).Length) ? ReadOnly(name, ref v) : "Cannot create property '" + name + "' on " + NameOfObject(ref v));
			}

			if (start.IsClosed || v.IsArray && !Reach(start, name))
				return Refuse("Cannot add property " + name + ", object is not extensible");

			AddProperty(start, name, Flags.All, value);
			return true;
		}

		bool SetLength(JsArray o, ref Value value)
		{
			double d;

			if (o.Odd != null && o.Odd.LengthIsFixed)
				return Refuse("Cannot assign to read only property 'length' of object '[object Array]'");

			// The standard converts it two times, which only an object can see.
			if (!ToNumber(ref value, out d) || value.HasProperties && !ToNumber(ref value, out d))
				return false;

			if (d < 0 || d != Math.Floor(d) || d > uint.MaxValue)
				return Fail("RangeError", "Invalid array length");

			if (o.Odd != null)
			{
				bool done;

				if (o.Odd.LengthIsFixed)
					return d == o.Size || Refuse("Cannot assign to read only property 'length' of object '[object Array]'");

				if (!CutTo(o, d, out done))
					return false;

				if (!done)
					return Refuse("Cannot delete property '" + (o.Size - 1) + "' of [object Array]");
			}

			if (d < o.Size)
				return Shorten(o, d);

			if (o.Data != null || d > o.Length + (double)MostEmpty)
			{
				if (d > o.Size)
				{
					Charge(200);
					MakeSparse(o);
					o.Length = (int)(uint)d;
				}

				return true;
			}

			if (!Work((int)(d - o.Length) >> 3))
				return false;

			int length = (int)d;

			if (length > o.Items.Length)
			{
				int size = Math.Max(length, o.Items.Length + o.Items.Length / 2);

				if (!Room(16L * (size - o.Items.Length) + 24))
					return false;

				Array.Resize(ref o.Items, size);
			}

			// An array that is closed gets longer too: a hole is no property.
			for (; o.Length < length; o.Length++)
				o.Items[o.Length].SetEmpty(Tag.Hole);

			return true;
		}

		bool SetElement(JsObject o, int at, ref Value value)
		{
			JsObject view = o.Kind == ObjectKind.View || m_ViewIsProto ? ViewFor(o, at, null) : null;

			if (view == o)
				return WriteView(o, at, ref value);

			if (view != null && at >= ((ElementView)view.Data).Length)
				return true; // a prototype that is a typed array takes it, and does nothing

			JsArray elements = ElementsOf(o);

			if (EndsAtProxy(o))
				return PutThrough(o, at, null, value, ValueOf(o));

			if (m_HasOdd)
			{
				bool handled;

				if (!SetOdd(o, at, ref value, out handled))
					return false;

				if (handled)
					return true;

				if (elements != null && elements.Odd != null)
					elements.Odd.Set(at, Flags.All, null);
			}

			if (elements == null)
			{
				if (o.IsClosed)
					return Refuse("Cannot add property " + at + ", object is not extensible");

				elements = AddElements(o);
			}

			return SetItem(elements, at, ref value, o == elements);
		}

		// The element at a place that is not among those that there are, or on a hole. Far ones are for objects only: isArray says that o is no part of one.
		public bool SetItem(JsArray o, int at, ref Value value, bool isArray = true)
		{
			if ((o.IsClosed || o.Odd != null && o.Odd.LengthIsFixed) && at >= o.Size)
				return Refuse("Cannot add property " + at + ", object is not extensible");

			if (at >= o.Items.Length)
			{
				int near = o.Near;

				// 1 << 11, 1 << 12 .., the flags of an enum, are far in an object.
				if (isArray && o.Data == null ? at > near + MostGap : at > 1024 && at > near + near / 4)
				{
					Charge(100);

					if (isArray)
						MakeSparse(o);
					else if (o.Data == null)
						o.Data = new FarItems();

					if (!value.IsHole)
						((FarItems)o.Data).Put(at, ref value);

					if (isArray && at >= o.Size)
						o.Length = at + 1;

					return true;
				}

				int length = Math.Max(at + 1, o.Items.Length < 4 ? 4 : 2 * o.Items.Length);

				// new Array(5000000).fill(0) knows how much it will have.
				if (at < o.Size)
					length = (int)Math.Min(length, o.Size);

				Value copy = value;

				if (!Room(16L * (length - o.Items.Length) + 24))
					return false;

				bool isSparse = isArray && o.Data != null;
				Array.Resize(ref o.Items, length);

				if (isSparse)
				{
					if (at >= o.Size)
						o.Length = at + 1;

					if (!Work(length >> 3))
						return false;

					TakeNear(o, near);
				}

				return SetItem(o, at, ref copy, isArray); // value can have been in the old array
			}

			if (at < o.Size)
			{
				o.Items[at].Set(ref value);
				return true;
			}

			if (at - o.Length > 1024 && !Work(at - o.Length >> 3))
				return false;

			var far = o.Data as FarItems; // only places behind Length

			for (; o.Length < at; o.Length++)
			{
				Cell there;

				if (far != null && far.TryGet(o.Length, out there))
				{
					o.Items[o.Length].Set(ref there.Value);
					far.Remove(o.Length);
				}
				else
					o.Items[o.Length].SetEmpty(Tag.Hole);
			}

			if (far != null)
				far.Remove(at);

			o.Items[at].Set(ref value);

			o.Length++;
			return true;
		}

		public bool WriteElement(ref Value v, ref Value key, ref Value value)
		{
			int at;
			Name name;

			if (key.IsNumber && v.IsObject && ((PlainObject)v.Object).Kind == ObjectKind.View)
			{
				at = (int)key.Number;
				return WriteView((PlainObject)v.Object, at == key.Number ? at : -1, ref value);
			}

			if (v.IsObject && key.IsString && IndexOf((string)key.Object) < 0)
			{
				var o = (PlainObject)v.Object;
				name = NameOf((string)key.Object, true);
				int slot = o.Shape.Find(name);

				if (slot >= 0 && (o.Shape.FlagsOf(slot) & (Flags.Accessor | Flags.Writable)) == Flags.Writable)
				{
					o.Slot(slot).Set(ref value);
					Forget(o, name);
					return true;
				}
			}

			Value self = v, copy = value; // the key can call a script, and the stack can move

			if (v.IsNullish && key.HasProperties)
				return FailType("Cannot set properties of " + TextOf(v));

			if (!KeyOf(ref key, true, out at, out name))
				return false;

			if (at < 0 && self.HasProperties)
			{
				JsObject o = ObjectOf(ref self), view = ViewFor(o, -1, name);

				if (view != null)
					return view != o || WriteView(o, -1, ref copy);
			}

			// A setter for a place, on the prototype of a number or a text.
			if (at >= 0 && m_HasOdd && !self.HasProperties && !self.IsNullish && !(self.IsText && at < Rope.LengthOf(self.Object)))
				for (JsObject o = StartOf(ref self, null, "set"); o != null; o = Above(o))
				{
					Accessor pair = AccessorAt(o, at);

					if (pair != null && pair.Setter != null)
						return CallWith(pair.Setter, self, 1, copy, Top());
				}

			if (at < 0 || !self.HasProperties)
				return Put(ref self, name ?? NameOf(NumberText(at), true), ref copy);

			return SetElement(ObjectOf(ref self), at, ref copy);
		}

		internal bool DeleteElement(ref Value v, ref Value key, int to)
		{
			int at;
			Name name;
			Value self = v;

			if (v.IsNullish && key.HasProperties)
				return FailType("Cannot convert undefined or null to object");

			if (!KeyOf(ref key, m_HasProxy, out at, out name))
				return false;

			JsObject o = ObjectOf(ref self);

			if (m_HasProxy && ProxyOf(o) != null)
			{
				bool done;
				return DeleteKey(o, at, name, out done) && Return(to, done) && (done || Refuse("'deleteProperty' on proxy: trap returned falsish for property '" + KeyText(at, name) + "'"));
			}

			if (self.IsText && (name == NameLength || at >= 0 && at < Rope.LengthOf(self.Object)))
			{
				Stack[to].SetBoolean(false);
				return Refuse("Cannot delete property '" + KeyText(at, name) + "' of [object String]");
			}

			if (o == null)
			{
				if (self.IsNullish)
					return FailType("Cannot convert undefined or null to object");
			}
			else if (o.Kind == ObjectKind.View && (at >= 0 || IsNumeral(name)))
			{
				Value item;
				bool isThere = at >= 0 && FindItem(o, at, out item);
				Stack[to].SetBoolean(!isThere);
				return !isThere || Refuse("Cannot delete property '" + at + "' of a typed array");
			}
			else if (at >= 0)
			{
				JsArray elements = ElementsOf(o);
				Descriptor d;

				if (elements != null && elements.Odd != null && GetOwn(o, at, null, out d))
				{
					if ((d.Flags & Flags.Configurable) == 0)
					{
						Stack[to].SetBoolean(false);
						return Refuse("Cannot delete property '" + at + "' of " + NameOfObject(o));
					}

					elements.Odd.Remove(at);
				}

				var far = elements != null ? elements.Data as FarItems : null;

				if (far != null)
					far.Remove(at);

				if (elements != null && at < elements.Near)
					elements.Items[at].SetEmpty(Tag.Hole);
			}
			else if (o.Kind == ObjectKind.Array && name == NameLength)
			{
				Stack[to].SetBoolean(false);
				return Refuse("Cannot delete property 'length' of [object Array]");
			}
			else if (name != null)
			{
				int slot = o.Shape.Find(name);

				if (slot >= 0)
				{
					if ((o.Shape.FlagsOf(slot) & Flags.Configurable) == 0)
					{
						Stack[to].SetBoolean(false);
						return Refuse("Cannot delete property '" + name + "' of " + (self.IsFunction ? Shortened(TextOf(self)) : NameOfObject(ref self)));
					}

					Rebuild(o, o.Shape.Proto, slot, true, 0);
				}
			}

			m_Deletes++;
			Stack[to].SetBoolean(true);
			return true;
		}

		bool InstanceOf(ref Value v, ref Value f, int to)
		{
			// A class asked before: that it has no Symbol.hasInstance of its own, and where its prototype is, is remembered for its shape.
			if (f.IsFunction && !m_HasProxy && ((JsFunction)f.Object).Shape != null)
			{
				var type = (JsFunction)f.Object;
				ref SecondCache known = ref SecondOf(type.Shape, SymbolHasInstance, CacheKind.Instance);

				if (ReferenceEquals(known.First.Shape, type.Shape) && known.Kind == CacheKind.Instance && known.First.Epoch == Epoch)
				{
					JsObject proto = ObjectOf(ref type.Slot(known.First.Slot));

					if (proto != null)
					{
						JsObject o = v.HasProperties ? ObjectOf(ref v) : null;

						while (o != null && (o = Above(o)) != proto) { }

						Stack[to].SetBoolean(o != null);
						return true;
					}
				}
			}

			bool hasStock = false; // an object that is no function can have it too

			if (f.HasProperties)
			{
				int own;
				Value left = v, right = f;

				if (!Spare(1, out own) || !Get(ref f, SymbolHasInstance, own))
					return false;

				if (!Stack[own].IsNullish && !Stack[own].IsFunction)
					return FailType("Symbol.hasInstance is not a function");

				if (Stack[own].IsFunction && Stack[own].Object != m_HasInstance)
				{
					if (!CallWith((JsFunction)Stack[own].Object, right, 1, left, own))
						return false;

					Stack[to].SetBoolean(Stack[own].Truthy);
					return true;
				}

				hasStock = Stack[own].IsFunction;
			}

			if (f.IsFunction)
				RememberInstance((JsFunction)f.Object);
			else if (hasStock)
				return Return(to, false);
			else
				return FailType("Right-hand side of 'instanceof' is not " + (f.HasProperties ? "callable" : "an object"));

			return IsInstance(ref v, ref f, to);
		}

		void RememberInstance(JsFunction f)
		{
			PropertiesOf(f);
			int slot = f.Shape.Find(NamePrototype);

			if (slot < 0 || f.Shape.IsOwn || (f.Shape.FlagsOf(slot) & Flags.Accessor) != 0 || f.Native != null && f.Native.Target is BoundFunction || m_HasProxy)
				return;

			// Only the stock function of Function.prototype, which is asked for nothing: neither the class nor its bases have one, not even one that calls it.
			JsObject o = f;

			while (o != null && o != FunctionProto)
			{
				if (o.Shape.Find(SymbolHasInstance) >= 0)
					return;

				o = o.Shape.Proto;
			}

			if (o == null)
				return;

			PropertyCache c = default(PropertyCache);
			Remember(ref c, f.Shape, null, slot, null, Epoch);
			RememberSecond(ref c, f.Shape, SymbolHasInstance, CacheKind.Instance);
		}

		// The same when the function has nothing to say about it.
		bool IsInstance(ref Value v, ref Value f, int to)
		{
			var bound = ((JsFunction)f.Object).Native != null ? ((JsFunction)f.Object).Native.Target as BoundFunction : null;

			if (bound != null)
			{
				Value target = Value.Of(bound.Target);
				return InstanceOf(ref v, ref target, to);
			}

			if (!v.HasProperties)
				return Return(to, false);

			Value self = v;
			int at = Top();

			if (at + 1 > Stack.Length && !Grow(at + 1) || !Get(ref f, NamePrototype, at))
				return false;

			JsObject proto = ObjectOf(ref Stack[at]), o = ObjectOf(ref self);

			if (proto == null)
				return FailType("Function has non-object prototype '" + TextOf(Stack[at]) + "' in instanceof check");

			bool found = false;

			do
			{
				if (!Work(1) || !PrototypeOf(o, out o))
					return false;

				found = o == proto;
			}
			while (!found && o != null);

			Stack[to].SetBoolean(found);
			return true;
		}
	}
}
