using System;
using System.Collections.Generic;

namespace JsEngine
{
	// Properties: names, reading, writing, defining. Whatever changes what a cache of a prototype relies on is in this file and ends in Changed.
	sealed partial class Runtime
	{
		// One string object for each name that some object has: shapes and caches compare references.
		readonly Dictionary<string, string> m_Names = new Dictionary<string, string>(StringComparer.Ordinal);
		string m_LastName, m_LastText; // the text that became a name last, for loops over one key

		// The name with this text. With add false null when no object ever had it: then no object has it now.
		public string NameOf(string text, bool add)
		{
			if ((object)text == (object)m_LastText)
				return m_LastName;

			string name;

			if (!m_Names.TryGetValue(text, out name))
			{
				if (!add)
					return null;

				Charge(80 + 2 * text.Length);
				m_Names[text] = name = text;
			}

			m_LastText = text;
			return m_LastName = name;
		}

		static string NameText(object name)
		{
			var symbol = name as Symbol;
			return symbol != null ? "Symbol(" + symbol.Description + ")" : (string)name;
		}

		// ---- objects and values ----

		public JsObject PropertiesOf(JsFunction f)
		{
			if (f.Properties == null)
			{
				Charge(JsObject.Bytes + 160);
				f.Properties = new JsObject(new Shape(FunctionProto)) { Kind = ObjectKind.OfFunction, Data = f };

				if (f.Code != null)
				{
					var proto = new JsObject(ObjectShape);
					AddProperty(proto, NameConstructor, Flags.Writable | Flags.Configurable, Value.Of(f));
					AddProperty(f.Properties, NamePrototype, f.IsClass ? Flags.None : Flags.Writable, Value.Of(proto));
				}
			}

			return f.Properties;
		}

		// The object that has the properties of a value of a script that is one, else null.
		public JsObject ObjectOf(ref Value v)
		{
			return v.HasItems ? (JsObject)v.Object : v.IsFunction ? PropertiesOf((JsFunction)v.Object) : null;
		}

		// The value that a script sees for an object: the other way round.
		public static Value ValueOf(JsObject o)
		{
			return o == null ? Value.Null : o.Kind == ObjectKind.OfFunction ? Value.Of((JsFunction)o.Data) : Value.Of(o.Kind == ObjectKind.Array ? Tag.Array : Tag.Object, o);
		}

		// Where the search for a property of a value begins, or null and an error.
		JsObject StartOf(ref Value v, object name, string what)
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
				case Tag.Number:
					return NumberProto;
				case Tag.Boolean:
					return BooleanProto;
				default:
					FailType("Cannot " + what + " properties of " + (v.Is(Tag.Null) ? "null" : "undefined") + " (" + (what == "set" ? "setting" : "reading") + " '" + NameText(name) + "')");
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

		public void AddProperty(JsObject o, object name, Flags flags, Value value)
		{
			int k = o.Shape.Count;

			if (k == o.Room)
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

		public void Define(JsObject o, object name, Flags flags, Value value)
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
		static void Forget(JsObject o, object name)
		{
			if (o.Kind == ObjectKind.OfFunction && (name as string) == "prototype")
				((JsFunction)o.Data).Instance = null;
		}

		void DefineAccessors(ref Value v, object name, ref Value getter, ref Value setter, Flags flags)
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

		// ---- reading ----

		bool ReadGlobal(ref PropertyCache c, object name, int to)
		{
			int slot = Global.Shape.Find(name);

			if (slot < 0)
				return Fail("ReferenceError", NameText(name) + " is not defined");

			c.Shape = Global.Shape;
			c.Slot = slot;
			Stack[to].Set(ref Global.Slot(slot));
			return true;
		}

		static void Remember(ref PropertyCache c, Shape shape, JsObject holder, int slot, Shape next, int epoch)
		{
			c.Shape = shape;
			c.Holder = holder;
			c.Slot = slot;
			c.Next = next;
			c.Epoch = epoch;
		}

		bool ReadField(ref Value v, ref PropertyCache c, object name, int to)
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

				if (o == start || !start.Shape.IsOwn)
					Remember(ref c, start.Shape, o == start ? null : o, slot, null, Epoch);

				Stack[to].Set(ref o.Slot(slot));
				return true;
			}

			if (!start.Shape.IsOwn)
				Remember(ref c, start.Shape, null, -1, null, Epoch);

			Stack[to].SetEmpty(Tag.Undefined);
			return true;
		}

		bool ReadLength(ref Value v, object name, int to)
		{
			if (name != (object)NameLength || !v.IsArray && !v.IsText)
				return false;

			Stack[to].SetNumber(v.IsArray ? ((JsObject)v.Object).Length : Rope.LengthOf(v.Object));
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
		public bool Get(ref Value v, object name, int to)
		{
			JsObject start = StartOf(ref v, name ?? "?", "read");

			if (start == null)
				return false;

			if (name != null)
			{
				if (ReadLength(ref v, name, to))
					return true;

				for (JsObject o = start; o != null; o = o.Shape.Proto)
				{
					int slot = o.Shape.Find(name);

					if (slot < 0)
						continue;

					if ((o.Shape.FlagsOf(slot) & Flags.Accessor) != 0)
						return CallGetter((Accessor)o.Slot(slot).Object, v, to);

					Stack[to].Set(ref o.Slot(slot));
					return true;
				}
			}

			Stack[to].SetEmpty(Tag.Undefined);
			return true;
		}

		// "12" is the same key as 12.
		static int IndexOf(string key)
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
		bool KeyOf(ref Value key, bool add, out int at, out object name)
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
				name = key.Object;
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

		static bool FindItem(JsObject o, int at, out Value value)
		{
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
			object name;

			if (v.IsNullish)
			{
				string text;
				return ToText(ref key, out text) && StartOf(ref v, text, "read") != null;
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

			for (JsObject o = StartOf(ref self, "", "read"); o != null; o = o.Shape.Proto)
			{
				Value found;

				if (FindItem(o, at, out found))
				{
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
			object name;

			if (!KeyOf(ref key, false, out at, out name))
				return false;

			bool found = isArray && name == (object)NameLength;

			for (; o != null && !found; o = o.Shape.Proto)
			{
				Value item;
				found = at >= 0 ? FindItem(o, at, out item) : name != null && o.Shape.Find(name) >= 0;
			}

			Stack[to].SetBoolean(found);
			return true;
		}

		// ---- writing ----

		bool WriteField(ref Value v, ref PropertyCache c, object name, ref Value value)
		{
			JsObject o = StartOf(ref v, name, "set");

			if (o == null)
				return false;

			Shape before = o.Shape;
			int epoch = Epoch;
			int slot = before.Find(name);

			if (slot >= 0 && v.HasItems && (before.FlagsOf(slot) & (Flags.Writable | Flags.Accessor)) == Flags.Writable && !(v.IsArray && name == (object)NameLength))
			{
				Remember(ref c, before, null, slot, null, epoch);
				o.Slot(slot).Set(ref value);
				return true;
			}

			if (!Put(ref v, name, ref value))
				return false;

			// A name was added, and nothing else happened: the next object of this shape can do the same.
			if (v.HasItems && slot < 0 && epoch == Epoch && !o.Shape.IsOwn && o.Shape == before.With(name))
				Remember(ref c, before, null, before.Count, o.Shape, epoch);

			return true;
		}

		// v[name] = value.
		public bool Put(ref Value v, object name, ref Value value)
		{
			JsObject start = StartOf(ref v, name, "set");

			if (start == null)
				return false;

			if (v.IsArray && name == (object)NameLength)
				return SetLength(start, ref value);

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
						return FailType("Cannot set property " + NameText(name) + " of an object which has only a getter");

					return CallWith(pair.Setter, v, 1, value, Top());
				}

				if ((flags & Flags.Writable) == 0)
					return FailType("Cannot assign to read only property '" + NameText(name) + "' of object");

				if (o != start)
					break;

				o.Slot(slot).Set(ref value);
				Forget(o, name);
				return true;
			}

			if (!v.HasProperties)
				return FailType("Cannot create property '" + NameText(name) + "' on a " + TypeOf(ref v));

			if (start.IsClosed)
				return FailType("Cannot add property " + NameText(name) + ", object is not extensible");

			AddProperty(start, name, Flags.All, value);
			return true;
		}

		bool SetLength(JsObject o, ref Value value)
		{
			double d;

			if (!ToNumber(ref value, out d))
				return false;

			if (d < 0 || d != Math.Floor(d) || d > uint.MaxValue)
				return Fail("RangeError", "Invalid array length");

			if (d > o.Length + 1000000)
				return Fail("RangeError", "arrays with holes as large as this are not there yet");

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

		// The element at a place that is not among those that there are, or on a hole.
		public bool SetItem(JsObject o, int at, ref Value value)
		{
			if (o.IsClosed && at >= o.Length)
				return FailType("Cannot add property " + at + ", object is not extensible");

			if (at >= o.Items.Length)
			{
				if (at > 1024 && at > 4L * o.Length)
				{
					if (o.Kind == ObjectKind.Array)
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
				return SetItem(o, at, ref copy); // value can have been in the old array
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
			object name;
			Value self = v, copy = value; // the key can call a script, and the stack can move

			if (!KeyOf(ref key, true, out at, out name))
				return false;

			if (at < 0 || !self.HasProperties)
				return Put(ref self, name ?? NameOf(NumberText(at), true), ref copy);

			return SetItem(ObjectOf(ref self), at, ref copy);
		}

		bool DeleteElement(ref Value v, ref Value key, int to)
		{
			int at;
			object name;
			Value self = v;

			if (!KeyOf(ref key, false, out at, out name))
				return false;

			JsObject o = ObjectOf(ref self);

			if (o == null)
			{
				if (StartOf(ref self, name ?? "", "read") == null)
					return false;
			}
			else if (at >= 0)
			{
				var far = o.Data as Dictionary<int, Value>;

				if (far != null)
					far.Remove(at);

				if (at < o.Length)
					o.Items[at].SetEmpty(Tag.Hole);
			}
			else if (name != null)
			{
				int slot = o.Shape.Find(name);

				if (slot >= 0)
				{
					if ((o.Shape.FlagsOf(slot) & Flags.Configurable) == 0)
						return FailType("Cannot delete property '" + NameText(name) + "'");

					Rebuild(o, o.Shape.Proto, slot, true, 0);
				}
			}

			Stack[to].SetBoolean(true);
			return true;
		}

		bool InstanceOf(ref Value v, ref Value f, int to)
		{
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
