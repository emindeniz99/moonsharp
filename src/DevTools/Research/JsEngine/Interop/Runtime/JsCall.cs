using System;

namespace JsEngine.Generated
{
	// A call from a script to a member in C#, for generated code: arguments from 0 on, then one Return. Each method that gives false has set the error.
	public struct JsCall
	{
		// The only reference: IL2CPP has a write barrier for each one that is stored, also in a struct on the stack.
		readonly JsClass m_Class;
		readonly int m_Member, m_At, m_To;
		readonly bool m_Extends; // after new stands a class of the script that extends this one
		public readonly bool IsNew;
		int m_Element, m_Argument; // of a list: argument 0 is its element
		public readonly int Count;

		internal JsCall(JsClass c, int member, int at, int count, int to)
		{
			m_Class = c;
			m_Member = member;
			m_At = at;
			Count = count;
			m_To = to;
			m_Element = -1;
			m_Argument = 0;
			JsFunction target = member == 0 ? c.Runtime.NewTarget : null;
			IsNew = target != null;
			m_Extends = IsNew && target != c.Constructor;
		}

		Runtime Runtime { get { return m_Class.Runtime; } }

		// ---- this ----

		// The C# object behind this, or null.
		public object This { get { return DataOf(m_At); } }

		object DataOf(int register)
		{
			ref Value v = ref Runtime.Stack[register];
			return v.IsObject ? ((PlainObject)v.Object).Data : null;
		}

		// ---- the kinds of the arguments, to choose an overload ----

		public bool IsNumber(int k) { return k < Count && Runtime.Stack[m_At + 1 + k].IsNumber; }
		public bool IsWhole(int k, double least, double most)
		{
			if (!IsNumber(k))
				return false;

			double d = Runtime.Stack[m_At + 1 + k].Number;
			return d >= least && d <= most && d == Math.Floor(d);
		}

		public bool IsText(int k) { return k < Count && (Runtime.Stack[m_At + 1 + k].IsText || Runtime.Stack[m_At + 1 + k].Is(Tag.Null)); }
		public bool IsBoolean(int k) { return k < Count && Runtime.Stack[m_At + 1 + k].IsBoolean; }
		public bool IsFunction(int k) { return k < Count && (Runtime.Stack[m_At + 1 + k].IsFunction || Runtime.Stack[m_At + 1 + k].Is(Tag.Null)); }
		public bool IsNull(int k) { return k < Count && Runtime.Stack[m_At + 1 + k].Is(Tag.Null); }
		public bool IsMissing(int k) { return k >= Count || Runtime.Stack[m_At + 1 + k].IsUndefined; }

		// The C# object of the argument, or null.
		public object Peek(int k) { return k < Count ? DataOf(m_At + 1 + k) : null; }

		public bool IsStruct(int k, JsStruct s)
		{
			if (k >= Count || !Runtime.Stack[m_At + 1 + k].IsObject)
				return false;

			JsObject o = (JsObject)Runtime.Stack[m_At + 1 + k].Object;

			if (o.Shape == s.Shape)
				return true;

			// A Quaternion has the names of a Vector3 too, and may be the object for the result.
			if (o.Shape.Proto != null && o.Shape.Proto.Data is JsStruct)
				return false;

			foreach (Name name in s.Fields)
				if (o.Shape.Find(name) < 0)
					return false;

			return true;
		}

		// ---- the arguments ----

		public bool Number(int k, out double value)
		{
			if (k < Count)
			{
				ref Value v = ref Runtime.Stack[m_At + 1 + k];

				if (v.IsNumber)
				{
					value = v.Number;
					return true;
				}
			}

			value = 0;
			return Wrong(k, "a number");
		}

		public bool Whole(int k, out int value)
		{
			if (k < Count)
			{
				ref Value v = ref Runtime.Stack[m_At + 1 + k];

				if (v.IsNumber)
				{
					double d = v.Number;
					value = (int)d;

					if (value == d)
						return true;
				}
			}

			value = 0;
			return Wrong(k, "a whole number of 32 bits");
		}

		public bool Whole(int k, double least, double most, out double value)
		{
			if (IsWhole(k, least, most))
			{
				value = Runtime.Stack[m_At + 1 + k].Number;
				return true;
			}

			value = 0;
			return Wrong(k, "a whole number from " + Numerals.ToText(least) + " to " + Numerals.ToText(most));
		}

		public JsValue Any(int k) { return k < Count ? new JsValue(m_Class.Registry.Engine, Runtime.Stack[m_At + 1 + k]) : default(JsValue); }

		public bool Boolean(int k, out bool value)
		{
			value = IsBoolean(k) && Runtime.Stack[m_At + 1 + k].IsTrue;
			return IsBoolean(k) || Wrong(k, "true or false");
		}

		public bool Text(int k, out string value)
		{
			value = null;

			if (!IsText(k))
				return Wrong(k, "a text");

			ref Value v = ref Runtime.Stack[m_At + 1 + k];

			if (!v.Is(Tag.Null))
				value = Rope.TextOf(v.Object);

			return true;
		}

		// What a script passes where C# takes a delegate: the same delegate for the same function each time.
		public bool Delegate(int k, Func<JsFunctionHandle, Delegate> make, out Delegate value)
		{
			value = null;

			if (!IsFunction(k))
				return Wrong(k, "a function");

			ref Value v = ref Runtime.Stack[m_At + 1 + k];

			if (v.IsFunction)
				value = m_Class.Registry.Handle((JsFunction)v.Object).To(make);

			return true;
		}

		// For an event. It has to be a function: null would be a mistake.
		public bool Listener(int k, Func<JsFunctionHandle, Delegate> make, out Delegate value)
		{
			value = null;

			if (k >= Count || !Runtime.Stack[m_At + 1 + k].IsFunction)
				return Wrong(k, "a function");

			value = m_Class.Registry.Handle((JsFunction)Runtime.Stack[m_At + 1 + k].Object).To(make, true);
			return true;
		}

		public bool Struct(int k, JsStruct s, out JsFields fields)
		{
			if (k < Count && Runtime.Stack[m_At + 1 + k].IsObject)
			{
				fields = new JsFields(s, (PlainObject)Runtime.Stack[m_At + 1 + k].Object);
				return true;
			}

			fields = default(JsFields);
			return Wrong(k, "a " + s.Name + ", or an object with " + string.Join(", ", s.FieldNames));
		}

		public bool ThisStruct(JsStruct s, out JsFields fields)
		{
			ref Value v = ref Runtime.Stack[m_At];
			fields = v.IsObject ? new JsFields(s, (PlainObject)v.Object) : default(JsFields);
			return v.IsObject || WrongThis();
		}

		// ---- lists ----

		public bool IsArray(int k) { return k < Count && (Runtime.Stack[m_At + 1 + k].IsArray || Runtime.Stack[m_At + 1 + k].Is(Tag.Null)); }

		// items: a call whose argument 0 is an element of the array in argument k, after Next. count is -1 for null. Nothing of a script runs meanwhile.
		public bool Items(int k, out JsCall items, out int count)
		{
			items = this;
			count = -1;

			if (IsNull(k))
				return true;

			int at;

			if (!IsArray(k))
				return Wrong(k, "an array");

			var array = (JsArray)Runtime.Stack[m_At + 1 + k].Object;

			if (array.Data != null)
			{
				count = 0;
				return Runtime.Fail("RangeError", "Invalid array length");
			}

			if (!Runtime.OpenItems(array, out at))
				return false;

			count = array.Length;
			items = new JsCall(m_Class, m_Member, at, 1, 0) { m_Argument = m_Element < 0 ? k : m_Argument, m_Element = 0 };
			return Runtime.Work(count) && Runtime.Room(16L * count);
		}

		public void Next(int element)
		{
			m_Element = element;
			var array = (JsArray)Runtime.Stack[m_At].Object;
			ref Value to = ref Runtime.Stack[m_At + 1];

			if (element < array.Items.Length && !array.Items[element].IsHole)
				to.Set(ref array.Items[element]);
			else
				to.SetEmpty(Tag.Undefined);
		}

		public void EndItems() { Runtime.CloseItems(m_At); }

		public JsStruct StructOf(Type type) { return m_Class.Registry.StructOf(type); }

		// ---- errors ----

		// A number holds 53 bits.
		internal static double Exactly(long value)
		{
			return value >= -9007199254740991 && value <= 9007199254740991 ? value : throw new OverflowException(value + " is more than a number of JavaScript holds");
		}

		internal static double Exactly(ulong value)
		{
			return value <= 9007199254740991 ? value : throw new OverflowException(value + " is more than a number of JavaScript holds");
		}

		public bool Wrong(int k, string wanted)
		{
			string place = (m_Element < 0 ? "" : "element " + m_Element + " of ") + (m_Class == m_Class.Registry.Results ? "the result" : "argument " + ((m_Element < 0 ? k : m_Argument) + 1));
			return Runtime.FailType((m_Class == m_Class.Registry.Results ? "C#" : m_Class.MemberName(m_Member)) + " wants " + wanted + " as " + place + ", not " + Describe(k));
		}

		public bool WrongThis() { return Runtime.FailType(m_Class.MemberName(m_Member) + " was called on something that is no " + m_Class.Name); }
		public bool NoConstructor() { return Runtime.FailType(m_Class.Name + " cannot be made by a script"); }
		public bool NeedsNew() { return Runtime.FailType("Class constructor " + m_Class.Name + " cannot be invoked without 'new'"); }

		public bool NoOverload()
		{
			string all = "";

			for (int k = 0; k < Count; k++)
				all += (k == 0 ? "" : ", ") + Describe(k);

			return Runtime.FailType(m_Class.MemberName(m_Member) + " cannot be called with (" + all + ")");
		}

		string Describe(int k)
		{
			if (k >= Count)
				return "nothing";

			Value v = Runtime.Stack[m_At + 1 + k];

			if (v.IsNumber)
				return Numerals.ToText(v.Number);

			if (v.IsNullish)
				return v.Is(Tag.Null) ? "null" : "undefined";

			if (v.IsText)
				return "a text";

			if (v.Is(Tag.BigInt))
				return "a big integer";

			if (v.IsObject && ((JsObject)v.Object).Shape.Proto != null)
			{
				JsObject proto = ((JsObject)v.Object).Shape.Proto;
				int tag = proto.Shape.Find(Runtime.SymbolToStringTag);

				if (tag >= 0 && proto.Slot(tag).IsString)
					return "a " + proto.Slot(tag).Object;
			}

			return v.IsFunction ? "a function" : v.IsArray ? "an array" : v.IsBoolean ? v.IsTrue ? "true" : "false" : "an object";
		}

		// ---- the result ----

		public bool Return()
		{
			Runtime.Stack[m_To].SetEmpty(Tag.Undefined);
			return true;
		}

		public bool Return(double value)
		{
			Runtime.Stack[m_To].SetNumber(double.IsNaN(value) ? double.NaN : value);
			return true;
		}

		// Of 64 bits: a number holds 53 of them.
		public bool ReturnLong(long value)
		{
			return value >= -9007199254740991 && value <= 9007199254740991 ? Return((double)value) : Runtime.Fail("RangeError", m_Class.MemberName(m_Member) + " gave " + value + ", which a number cannot hold");
		}

		public bool ReturnLong(ulong value)
		{
			return value <= 9007199254740991 ? Return((double)value) : Runtime.Fail("RangeError", m_Class.MemberName(m_Member) + " gave " + value + ", which a number cannot hold");
		}

		public bool Return(bool value)
		{
			Runtime.Stack[m_To].SetBoolean(value);
			return true;
		}

		public bool Return(string value)
		{
			if (value == null)
				Runtime.Stack[m_To].SetEmpty(Tag.Null);
			else
			{
				Runtime.Charge(24 + 2 * value.Length);
				Runtime.Stack[m_To].SetObject(Tag.String, value);
			}

			return true;
		}

		public bool Return(JsValue value)
		{
			Runtime.Stack[m_To] = value.For(m_Class.Registry.Engine);
			return true;
		}

		// An object of an exported class.
		public bool ReturnObject(object value)
		{
			if (value == null)
				Runtime.Stack[m_To].SetEmpty(Tag.Null);
			else
			{
				PlainObject o = m_Class.Registry.ObjectOf(value);

				if (m_Extends)
					o.IsClosed = false; // a class of the script extends this one: the engine gives it that prototype, and it may have fields

				Runtime.Stack[m_To].SetObject(Tag.Object, o);
			}

			return true;
		}

		public bool ReturnNull()
		{
			Runtime.Stack[m_To].SetEmpty(Tag.Null);
			return true;
		}

		public JsTask ReturnPromise()
		{
			JsObject promise = Runtime.NewPromise();
			Runtime.Stack[m_To].SetObject(Tag.Object, promise);
			return new JsTask(m_Class.Registry, promise);
		}

		// A frozen one belongs to C#: a change of the copy would be lost without a word.
		public JsItems ReturnItems(int capacity, bool isFrozen) { return new JsItems(m_Class.Registry, capacity, isFrozen, ref Runtime.Stack[m_To]); }

		public bool ReturnFunction(Action action)
		{
			Runtime.Stack[m_To].SetObject(Tag.Function, Runtime.MakeNative("", (r, at, n, to) =>
			{
				Action once = action;
				action = null; // a second call must not take away the same function that was added again
				r.Stack[to].SetEmpty(Tag.Undefined);

				try
				{
					if (once != null)
						once();

					return true;
				}
				catch (Exception e)
				{
					return r.FailFor(e);
				}
			}));
			return true;
		}

		// A struct as the result: into argument k, if the script passed one more than the member takes, or into a new object.
		public JsFields ReturnStruct(JsStruct s, int k)
		{
			PlainObject o = null;

			if (k < Count && Runtime.Stack[m_At + 1 + k].IsObject)
			{
				o = (PlainObject)Runtime.Stack[m_At + 1 + k].Object;

				if (o.Shape != s.Shape)
					o = null;
			}

			if (o == null)
			{
				o = Runtime.StructFor(s, m_To);
#if UNITY_EDITOR
				if (m_Class.Registry.Copied != null && o != s.Passing && Runtime.IsReading(m_To))
					m_Class.Registry.Copied(m_Class.MemberName(m_Member));
#endif
			}

			Runtime.Stack[m_To].SetObject(Tag.Object, o);
			return new JsFields(s, o);
		}
	}

	// The fields of a struct in an object of a script, by their place in the struct.
	public struct JsFields
	{
		readonly JsStruct m_Struct;
		readonly PlainObject m_Object;

		internal JsFields(JsStruct s, PlainObject o)
		{
			m_Struct = s;
			m_Object = o;
		}

		public bool Get(int k, out double value)
		{
			if (m_Object.Shape == m_Struct.Shape)
			{
				ref Value v = ref m_Object.At(k);

				if (v.IsNumber)
				{
					value = v.Number;
					return true;
				}
			}

			int slot = m_Object.Shape.Find(m_Struct.Fields[k]);

			if (slot >= 0 && m_Object.Slot(slot).IsNumber && (m_Object.Shape.FlagsOf(slot) & Flags.Accessor) == 0)
			{
				value = m_Object.Slot(slot).Number;
				return true;
			}

			value = 0;
			return m_Struct.Runtime.FailType(m_Struct.FieldNames[k] + " of a " + m_Struct.Name + " has to be a number");
		}

		// For a field with a whole number type.
		public bool Get(int k, double least, double most, out double value)
		{
			return Get(k, out value) && (value >= least && value <= most && value == Math.Floor(value)
				|| m_Struct.Runtime.FailType(m_Struct.FieldNames[k] + " of a " + m_Struct.Name + " has to be a whole number from " + Numerals.ToText(least) + " to " + Numerals.ToText(most)));
		}

		public void Set(int k, double value)
		{
			if (m_Object.Shape == m_Struct.Shape)
				m_Object.At(k).SetNumber(double.IsNaN(value) ? double.NaN : value);
			else
			{
				int slot = m_Object.Shape.Find(m_Struct.Fields[k]);

				if (slot >= 0 && (m_Object.Shape.FlagsOf(slot) & Flags.Writable) == 0)
					throw new InvalidOperationException("Cannot assign to read only property '" + m_Struct.FieldNames[k] + "' of object"); // v.set(1, 2, 3) of a frozen one

				if (slot >= 0)
					m_Object.Slot(slot).SetNumber(double.IsNaN(value) ? double.NaN : value);
			}
		}
	}
}
