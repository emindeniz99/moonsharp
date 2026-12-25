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
			Name name = m_Names.Find(text, false);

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
				f.Shape = FunctionShape;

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
		JsObject StartOf(ref Value v, Name name, string what)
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
				default:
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

		// The shape without names of objects with this prototype.
		Shape NewRoot(JsObject proto)
		{
			if (proto != null && !proto.IsProto)
			{
				// Until now nothing told the caches about changes of this object.
				proto.IsProto = true;
				Epoch++;
				JsArray elements = ElementsOf(proto);

				if (proto.HasOdd || elements != null && elements.Odd)
					m_OddProtos = true;
			}

			return new Shape(proto);
		}

		bool SetPrototype(JsObject o, JsObject proto)
		{
			if (o.Shape.Proto == proto)
				return true;

			if (o.IsClosed)
				return FailType("the object is not extensible");

			for (JsObject p = proto; p != null; p = p.Shape.Proto)
				if (p == o)
					return FailType("Cyclic __proto__ value");

			Rebuild(o, proto, -1, false, 0);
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

		Shape MakeInstance(JsFunction f)
		{
			JsObject properties = PropertiesOf(f);
			JsObject proto = ObjectOf(ref properties.Slot(properties.Shape.Find(NamePrototype)));
			return f.Instance = NewRoot(proto ?? ObjectProto);
		}

		// What a class of the library made for a class of a script that extends it.
		bool Adopt(int at, JsFunction target)
		{
			JsObject o = ObjectOf(ref Stack[at]);
			return SetPrototype(o, (target.Instance ?? MakeInstance(target)).Proto);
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
				for (JsObject o = Global; o != null; o = o.Shape.Proto)
					if (o.Shape.Find(name) >= 0)
						return GetFrom(o, Value.Of(Global), name, to);

				return Fail("ReferenceError", name + " is not defined");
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

			if (slot < 0 && strict)
			{
				bool found = false;

				for (JsObject o = Global; o != null && !found; o = o.Shape.Proto)
					found = o.Shape.Find(name) >= 0;

				if (!found)
					return Fail("ReferenceError", name + " is not defined");
			}

			Value self = Value.Of(Global);
			return Put(ref self, name, ref value);
		}

		static void Remember(ref PropertyCache c, Shape shape, PlainObject holder, int slot, Shape next, int epoch)
		{
			c.Shape = shape;
			c.Holder = holder;
			c.Slot = slot;
			c.Next = next;
			c.Epoch = epoch;
		}

		bool ReadField(ref Value v, ref PropertyCache c, Name name, int to)
		{
			JsObject start = StartOf(ref v, name, "read");

			if (start == null)
				return false;

			// The cache of a method of a text or a function: the loop looks at objects only.
			if (start.Shape == c.Shape && c.Epoch == Epoch && c.Slot >= 0)
			{
				Stack[to].Set(ref (c.Holder ?? start).Slot(c.Slot));
				return true;
			}

			if (ReadLength(ref v, name, to))
				return true;

			for (JsObject o = start; o != null; o = o.Shape.Proto)
			{
				int slot = o.Shape.Find(name);

				if (slot < 0)
					continue;

				if ((o.Shape.FlagsOf(slot) & Flags.Accessor) != 0)
					return CallGetter((Accessor)o.Slot(slot).Object, v, to);

				var holder = o as PlainObject;

				if (o == start || !start.Shape.IsOwn && holder != null)
					Remember(ref c, start.Shape, o == start ? null : holder, slot, null, Epoch);

				Stack[to].Set(ref o.Slot(slot));
				return true;
			}

			if (name.IsPrivate)
				return FailType("Cannot read private member " + name + " from an object whose class did not declare it");

			if (!start.Shape.IsOwn)
				Remember(ref c, start.Shape, null, -1, null, Epoch);

			Stack[to].SetEmpty(Tag.Undefined);
			return true;
		}

		bool ReadLength(ref Value v, Name name, int to)
		{
			if (name != NameLength || !v.IsArray && !v.IsText)
				return false;

			Stack[to].SetNumber(v.IsArray ? ((JsArray)v.Object).Length : Rope.LengthOf(v.Object));
			return true;
		}

		bool CallGetter(Accessor pair, Value self, int to)
		{
			if (pair.Getter != null)
				return CallWith(pair.Getter, self, 0, default(Value), to);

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
			if (name != null)
			{
				for (JsObject o = start; o != null; o = o.Shape.Proto)
				{
					int slot = o.Shape.Find(name);

					if (slot < 0)
						continue;

					if ((o.Shape.FlagsOf(slot) & Flags.Accessor) != 0)
						return CallGetter((Accessor)o.Slot(slot).Object, self, to);

					Stack[to].Set(ref o.Slot(slot));
					return true;
				}
			}

			Stack[to].SetEmpty(Tag.Undefined);
			return true;
		}

		// "12" is the same key as 12.
		public static int IndexOf(string key)
		{
			if (key.Length == 0 || key.Length > 9 || key[0] < '0' || key[0] > '9' || (key[0] == '0' && key.Length > 1))
				return -1;

			int n = 0;

			foreach (char c in key)
			{
				if (c < '0' || c > '9')
					return -1;

				n = 10 * n + (c - '0');
			}

			return n;
		}

		// A key as a script has it: a place among the elements, or else a name. With add false name is null for one that no object has.
		bool KeyOf(ref Value key, bool add, out int at, out Name name)
		{
			name = null;
			at = -1;

			if (key.IsNumber && (int)key.Number == key.Number && key.Number >= 0)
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

			if (!ToText(ref key, out text))
				return false;

			at = IndexOf(text);

			if (at < 0)
				name = NameOf(text, add);

			return true;
		}

		// The elements of an object, or null.
		static JsArray ElementsOf(JsObject o) { return o as JsArray ?? o.Data as JsArray; }

		static bool FindItem(JsObject from, int at, out Value value)
		{
			JsArray o = ElementsOf(from);

			if (o == null)
			{
				value = Value.Undefined;
				return false;
			}

			if (at < o.Length)
			{
				value = o.Items[at];

				if (!value.IsHole)
					return true;
			}

			var far = o.Data as Dictionary<int, Value>;
			value = Value.Undefined;
			return far != null && far.TryGetValue(at, out value);
		}

		bool ReadElement(ref Value v, ref Value key, int to)
		{
			int at;
			Name name;

			if (v.IsNullish)
			{
				string text;
				return ToText(ref key, out text) && StartOf(ref v, NameOf(text, true), "read") != null;
			}

			// An object as a map: the same as below, without the ways that it does not need.
			if (v.IsObject && key.IsString && IndexOf((string)key.Object) < 0)
			{
				var o = (PlainObject)v.Object;
				name = NameOf((string)key.Object, false);
				int slot = name != null ? o.Shape.Find(name) : -1;

				if (slot >= 0 && (o.Shape.FlagsOf(slot) & Flags.Accessor) == 0)
				{
					Stack[to].Set(ref o.Slot(slot));
					return true;
				}

				return GetFrom(o, v, name, to);
			}

			Value self = v;

			if (!KeyOf(ref key, false, out at, out name))
				return false;

			if (at < 0)
				return Get(ref self, name, to);

			if (self.IsText)
			{
				string s = Rope.TextOf(self.Object);

				if (at < s.Length)
					Stack[to].SetObject(Tag.String, Character(s[at]));
				else
					Stack[to].SetEmpty(Tag.Undefined);

				return true;
			}

			for (JsObject o = StartOf(ref self, null, "read"); o != null; o = o.Shape.Proto)
			{
				Value found;

				if (FindItem(o, at, out found))
				{
					Stack[to].Set(ref found);
					return true;
				}

				Flags flags;

				if (o.HasOdd && GetOwn(o, at, null, out flags, out found))
				{
					if ((flags & Flags.Accessor) != 0)
						return CallGetter((Accessor)found.Object, self, to);

					Stack[to].Set(ref found);
					return true;
				}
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
				return ToText(ref key, out text) && ToText(ref v, out other) && FailType("Cannot use 'in' operator to search for '" + text + "' in " + other);
			}

			bool isArray = v.IsArray;
			int at;
			Name name;

			if (!KeyOf(ref key, false, out at, out name))
				return false;

			bool found = isArray && name == NameLength;

			for (; o != null && !found; o = o.Shape.Proto)
			{
				Value item;
				Flags flags;
				found = at >= 0 ? GetOwn(o, at, null, out flags, out item) : name != null && o.Shape.Find(name) >= 0;
			}

			Stack[to].SetBoolean(found);
			return true;
		}

		// ---- writing ----

		bool WriteField(ref Value v, ref PropertyCache c, Name name, ref Value value, bool defines = false)
		{
			JsObject o = StartOf(ref v, name, "set");

			if (o == null)
				return false;

			Shape before = o.Shape;
			int epoch = Epoch;
			int slot = before.Find(name);

			if (slot >= 0 && v.HasItems && (before.FlagsOf(slot) & (Flags.Writable | Flags.Accessor)) == Flags.Writable && !(v.IsArray && name == NameLength))
			{
				Remember(ref c, before, null, slot, null, epoch);
				o.Slot(slot).Set(ref value);
				return true;
			}

			if (defines)
			{
				if (name.IsPrivate && slot >= 0)
					return FailType("Cannot initialize " + name + " twice on the same object");

				Define(o, name, Flags.All, value);
			}
			else if (!Put(ref v, name, ref value))
				return false;

			// A name was added, and nothing else happened: the next object of this shape can do the same.
			if (v.HasItems && slot < 0 && epoch == Epoch && !o.Shape.IsOwn && o.Shape == before.With(name))
				Remember(ref c, before, null, before.Count, o.Shape, epoch);

			return true;
		}

		// v[name] = value.
		public bool Put(ref Value v, Name name, ref Value value)
		{
			JsObject start = StartOf(ref v, name, "set");

			if (start == null)
				return false;

			if (v.IsArray && name == NameLength)
				return SetLength((JsArray)start, ref value);

			for (JsObject o = start; o != null; o = o.Shape.Proto)
			{
				int slot = o.Shape.Find(name);

				if (slot < 0)
					continue;

				Flags flags = o.Shape.FlagsOf(slot);

				if ((flags & Flags.Accessor) != 0)
				{
					var pair = (Accessor)o.Slot(slot).Object;

					if (pair.Setter == null)
						return Refuse("Cannot set property " + name + " of an object which has only a getter");

					return CallWith(pair.Setter, v, 1, value, Top());
				}

				if ((flags & Flags.Writable) == 0)
					return Refuse("Cannot assign to read only property '" + name + "' of object");

				if (o != start && !name.IsPrivate)
					break;

				if (o != start)
					return FailType("Private method " + name + " is not writable");

				o.Slot(slot).Set(ref value);
				Forget(o, name);
				return true;
			}

			if (name.IsPrivate)
				return FailType("Cannot write private member " + name + " to an object whose class did not declare it");

			if (!v.HasProperties)
				return Refuse("Cannot create property '" + name + "' on a " + TypeOf(ref v));

			if (start.IsClosed)
				return Refuse("Cannot add property " + name + ", object is not extensible");

			AddProperty(start, name, Flags.All, value);
			return true;
		}

		bool SetLength(JsArray o, ref Value value)
		{
			double d;

			if (!ToNumber(ref value, out d))
				return false;

			if (d < 0 || d != Math.Floor(d) || d > uint.MaxValue)
				return Fail("RangeError", "Invalid array length");

			if (d > o.Length + 1000000)
				return Fail("RangeError", "arrays with holes as large as this are not there yet");

			if (d == o.Length)
				return true;

			if (o.FixedLength)
				return Refuse("Cannot assign to read only property 'length' of object");

			if (o.Odd && d < o.Length)
			{
				// From the end, up to one that has to stay.
				for (int k = o.Length - 1; k >= d; k--)
				{
					Flags flags;
					Value item;

					if (!GetOwn(o, k, null, out flags, out item))
						continue;

					if ((flags & Flags.Configurable) == 0)
					{
						Value least = Value.Of(k + 1.0);
						return (k + 1 == o.Length || SetLength(o, ref least)) && Refuse("Cannot delete property '" + k + "' of an array");
					}

					if (o.Items[k].IsHole)
						Rebuild(o, o.Shape.Proto, o.Shape.Find(NameOf(NumberText(k), false)), true, 0);
				}
			}

			for (int k = (int)d; k < o.Length; k++)
				o.Items[k].SetEmpty(Tag.Undefined);

			if (d < o.Length)
				o.Length = (int)d;
			else
				while (o.Length < d)
				{
					Value hole = Value.Of(Tag.Hole, null);

					if (!SetItem(o, o.Length, ref hole))
						return false;
				}

			return true;
		}

		// ---- elements with flags, and own properties as they are: for Object.defineProperty and its like ----

		// Something that is a prototype has an element that can refuse a write.
		bool m_OddProtos;

		// The own property of o at the place `at`, or if that is negative with the name. With Flags.Accessor value.Object is an Accessor.
		public bool GetOwn(JsObject o, int at, Name name, out Flags flags, out Value value)
		{
			flags = Flags.All;

			if (at >= 0)
			{
				if (FindItem(o, at, out value))
				{
					flags = ElementsOf(o).ItemFlags;
					return true;
				}

				if (!o.HasOdd)
					return false;

				name = NameOf(NumberText(at), false);
			}

			value = Value.Undefined;

			if (name == NameLength && o.Kind == ObjectKind.Array)
			{
				flags = ((JsArray)o).FixedLength ? Flags.None : Flags.Writable;
				value = Value.Of((double)((JsArray)o).Length);
				return true;
			}

			int slot = name != null ? o.Shape.Find(name) : -1;

			if (slot < 0)
				return false;

			flags = o.Shape.FlagsOf(slot);
			value = o.Slot(slot);
			return true;
		}

		// Makes or replaces an own property. Whether that is allowed the caller has asked. For an accessor value is Value.Of(Tag.Literal, an Accessor). Not for the length
		// of an array: SetLength, FixedLength.
		public bool DefineOwn(JsObject o, int at, Name name, Flags flags, Value value)
		{
			if (at < 0)
			{
				Define(o, name, flags, value);
				return true;
			}

			JsArray elements = ElementsOf(o);
			name = o.HasOdd || flags != Flags.All ? NameOf(NumberText(at), true) : null;
			int slot = o.HasOdd ? o.Shape.Find(name) : -1;

			if (flags == Flags.All)
			{
				if (slot >= 0)
					Rebuild(o, o.Shape.Proto, slot, true, 0);

				return SetElement(o, at, ref value);
			}

			Value none;

			if (slot < 0 && elements != null && FindItem(o, at, out none))
			{
				if (elements.ItemFlags == flags)
				{
					elements.Items[at].Set(ref value);
					return true;
				}

				if (at < elements.Length)
					elements.Items[at].SetEmpty(Tag.Hole);
				else
					((Dictionary<int, Value>)elements.Data).Remove(at);
			}
			else if (o == elements && at >= elements.Length)
			{
				Value hole = Value.Of(Tag.Hole, null);

				if (!SetItem(elements, at, ref hole))
					return false;
			}

			o.HasOdd = true;

			if (elements != null)
				elements.Odd = true;

			if (o.IsProto)
				m_OddProtos = true;

			Define(o, name, flags, value);
			return true;
		}

		// For Object.seal and Object.freeze: the elements of o allow nothing but this from now on. Its names, those of odd elements too, are the caller's.
		public void RestrictElements(JsObject o, Flags allowed)
		{
			JsArray elements = ElementsOf(o);

			if (elements == null)
				return;

			elements.ItemFlags &= allowed;
			elements.Odd = true;

			if (o == elements && (allowed & Flags.Writable) == 0)
				elements.FixedLength = true;

			if (o.IsProto)
				m_OddProtos = true;
		}

		// self[at] = value for an object.
		bool PutElement(Value self, int at, ref Value value)
		{
			JsObject o = ObjectOf(ref self);
			JsArray elements = ElementsOf(o);

			if (elements != null && at < elements.Length && !elements.Items[at].IsHole)
			{
				if ((elements.ItemFlags & Flags.Writable) == 0)
					return Refuse("Cannot assign to read only property '" + at + "' of object");

				elements.Items[at].Set(ref value);
				return true;
			}

			for (JsObject p = o; p != null && (o.HasOdd || m_OddProtos); p = p.Shape.Proto)
			{
				Flags flags;
				Value found;

				if (!GetOwn(p, at, null, out flags, out found))
					continue;

				if ((flags & Flags.Accessor) != 0)
				{
					JsFunction setter = ((Accessor)found.Object).Setter;
					return setter == null ? Refuse("Cannot set property " + at + " of an object which has only a getter") : CallWith(setter, self, 1, value, Top());
				}

				if ((flags & Flags.Writable) == 0)
					return Refuse("Cannot assign to read only property '" + at + "' of object");

				if (p != o || flags == Flags.All)
					break;

				o.Slot(o.Shape.Find(NameOf(NumberText(at), false))).Set(ref value);
				return true;
			}

			if (o == elements && elements.FixedLength && at >= elements.Length)
				return Refuse("Cannot add property " + at + ", object is not extensible");

			return (!o.IsClosed || Refuse("Cannot add property " + at + ", object is not extensible")) && (o.IsClosed || SetElement(o, at, ref value));
		}

		bool SetElement(JsObject o, int at, ref Value value)
		{
			JsArray elements = ElementsOf(o);

			if (elements == null)
			{
				if (o.Data != null)
					return FailType("elements of an object of this kind are not there yet");

				if (o.IsClosed)
					return Refuse("Cannot add property " + at + ", object is not extensible");

				Charge(JsArray.Bytes);
				o.Data = elements = new JsArray(ArrayShape, new Value[0], 0) { Odd = o.HasOdd };
			}

			return SetItem(elements, at, ref value, o == elements);
		}

		// The element at a place that is not among those that there are, or on a hole. Far ones are for objects only: isArray says that o is no part of one.
		public bool SetItem(JsArray o, int at, ref Value value, bool isArray = true)
		{
			if (o.IsClosed && at >= o.Length)
				return Refuse("Cannot add property " + at + ", object is not extensible");

			if (at >= o.Items.Length)
			{
				if (at > 1024 && at > 4L * o.Length)
				{
					if (isArray)
						return Fail("RangeError", "arrays with holes as large as this are not there yet");

					Charge(64);
					((Dictionary<int, Value>)(o.Data ?? (o.Data = new Dictionary<int, Value>())))[at] = value;
					return true;
				}

				int length = Math.Max(at + 1, o.Items.Length < 4 ? 4 : 2 * o.Items.Length);
				Value copy = value;

				if (!Room(16L * (length - o.Items.Length) + 24))
					return false;

				Array.Resize(ref o.Items, length);
				return SetItem(o, at, ref copy, isArray); // value can have been in the old array
			}

			for (; o.Length < at; o.Length++)
				o.Items[o.Length].SetEmpty(Tag.Hole);

			o.Items[at].Set(ref value);

			if (at == o.Length)
				o.Length++;

			return true;
		}

		bool WriteElement(ref Value v, ref Value key, ref Value value)
		{
			int at;
			Name name;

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

			if (!KeyOf(ref key, true, out at, out name))
				return false;

			if (at < 0 || !self.HasProperties)
				return Put(ref self, name ?? NameOf(NumberText(at), true), ref copy);

			return PutElement(self, at, ref copy);
		}

		bool DeleteElement(ref Value v, ref Value key, int to)
		{
			int at;
			Name name;
			Value self = v;

			if (!KeyOf(ref key, false, out at, out name))
				return false;

			JsObject o = ObjectOf(ref self);

			if (o == null)
			{
				if (StartOf(ref self, name, "read") == null)
					return false;
			}
			else if (at >= 0)
			{
				JsArray elements = ElementsOf(o);

				if (o.HasOdd || elements != null && elements.Odd)
				{
					Flags flags;
					Value item;

					if (GetOwn(o, at, null, out flags, out item) && (flags & Flags.Configurable) == 0)
					{
						Stack[to].SetBoolean(false);
						return Refuse("Cannot delete property '" + at + "'");
					}

					int slot = o.HasOdd ? o.Shape.Find(NameOf(NumberText(at), true)) : -1;

					if (slot >= 0)
						Rebuild(o, o.Shape.Proto, slot, true, 0);
				}

				var far = elements != null ? elements.Data as Dictionary<int, Value> : null;

				if (far != null)
					far.Remove(at);

				if (elements != null && at < elements.Length)
					elements.Items[at].SetEmpty(Tag.Hole);
			}
			else if (name != null)
			{
				int slot = o.Shape.Find(name);

				if (slot >= 0)
				{
					if ((o.Shape.FlagsOf(slot) & Flags.Configurable) == 0)
					{
						Stack[to].SetBoolean(false);
						return Refuse("Cannot delete property '" + name + "'");
					}

					Rebuild(o, o.Shape.Proto, slot, true, 0);
				}
			}

			Stack[to].SetBoolean(true);
			return true;
		}

		bool InstanceOf(ref Value v, ref Value f, int to)
		{
			if (f.HasProperties)
			{
				int own;
				Value left = v, right = f;

				if (!Spare(1, out own) || !Get(ref f, SymbolHasInstance, own))
					return false;

				if (Stack[own].IsFunction)
				{
					if (!CallWith((JsFunction)Stack[own].Object, right, 1, left, own))
						return false;

					Stack[to].SetBoolean(Stack[own].Truthy);
					return true;
				}
			}

			if (!f.IsFunction)
				return FailType("Right-hand side of 'instanceof' is not " + (f.HasProperties ? "callable" : "an object"));

			Value self = v;
			int at = Top();

			if (at + 1 > Stack.Length && !Grow(at + 1) || !Get(ref f, NamePrototype, at))
				return false;

			JsObject proto = ObjectOf(ref Stack[at]), o = ObjectOf(ref self);

			if (proto == null)
				return FailType("Function has non-object prototype in instanceof check");

			bool found = false;

			for (o = o != null ? o.Shape.Proto : null; o != null && !found; o = o.Shape.Proto)
				found = o == proto;

			Stack[to].SetBoolean(found);
			return true;
		}
	}
}
