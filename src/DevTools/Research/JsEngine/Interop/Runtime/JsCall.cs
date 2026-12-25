using System;
using System.ComponentModel;

namespace JsEngine
{
	// A call from a script to a member in C#, for generated code: arguments from 0 on, then one Return. Each method that gives false has set the error.
	[EditorBrowsable(EditorBrowsableState.Never)]
	public struct JsCall
	{
		readonly Runtime m_Runtime;
		readonly JsClass m_Class;
		readonly int m_Member, m_At, m_To;
		readonly JsFunction m_New; // the function after new
		public readonly int Count;

		internal JsCall(Runtime runtime, JsClass c, int member, int at, int count, int to)
		{
			m_Runtime = runtime;
			m_Class = c;
			m_Member = member;
			m_At = at;
			Count = count;
			m_To = to;
			m_New = member == 0 ? runtime.NewTarget : null;
		}

		// ---- this ----

		// The C# object behind this, or null.
		public object This { get { return DataOf(m_At); } }

		public bool IsNew { get { return m_New != null; } }

		object DataOf(int register)
		{
			ref Value v = ref m_Runtime.Stack[register];
			return v.IsObject ? ((PlainObject)v.Object).Data : null;
		}

		// ---- the kinds of the arguments, to choose an overload ----

		public bool IsNumber(int k) { return k < Count && m_Runtime.Stack[m_At + 1 + k].IsNumber; }
		public bool IsWhole(int k, double least, double most)
		{
			if (!IsNumber(k))
				return false;

			double d = m_Runtime.Stack[m_At + 1 + k].Number;
			return d >= least && d <= most && d == Math.Floor(d);
		}

		public bool IsText(int k) { return k < Count && (m_Runtime.Stack[m_At + 1 + k].IsText || m_Runtime.Stack[m_At + 1 + k].Is(Tag.Null)); }
		public bool IsBoolean(int k) { return k < Count && m_Runtime.Stack[m_At + 1 + k].IsBoolean; }
		public bool IsFunction(int k) { return k < Count && (m_Runtime.Stack[m_At + 1 + k].IsFunction || m_Runtime.Stack[m_At + 1 + k].Is(Tag.Null)); }
		public bool IsNull(int k) { return k < Count && m_Runtime.Stack[m_At + 1 + k].Is(Tag.Null); }
		public bool IsMissing(int k) { return k >= Count || m_Runtime.Stack[m_At + 1 + k].IsUndefined; }

		// The C# object of the argument, or null.
		public object Peek(int k) { return k < Count ? DataOf(m_At + 1 + k) : null; }

		public bool IsStruct(int k, JsStruct s)
		{
			if (k >= Count || !m_Runtime.Stack[m_At + 1 + k].IsObject)
				return false;

			JsObject o = (JsObject)m_Runtime.Stack[m_At + 1 + k].Object;

			if (o.Shape == s.Shape)
				return true;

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
				ref Value v = ref m_Runtime.Stack[m_At + 1 + k];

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
				ref Value v = ref m_Runtime.Stack[m_At + 1 + k];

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
				value = m_Runtime.Stack[m_At + 1 + k].Number;
				return true;
			}

			value = 0;
			return Wrong(k, "a whole number from " + Runtime.NumberToText(least) + " to " + Runtime.NumberToText(most));
		}

		public bool Boolean(int k, out bool value)
		{
			value = IsBoolean(k) && m_Runtime.Stack[m_At + 1 + k].IsTrue;
			return IsBoolean(k) || Wrong(k, "true or false");
		}

		public bool Text(int k, out string value)
		{
			value = null;

			if (!IsText(k))
				return Wrong(k, "a text");

			ref Value v = ref m_Runtime.Stack[m_At + 1 + k];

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

			ref Value v = ref m_Runtime.Stack[m_At + 1 + k];

			if (v.IsFunction)
				value = m_Runtime.Script.Handle((JsFunction)v.Object).To(make);

			return true;
		}

		public bool Struct(int k, JsStruct s, out JsFields fields)
		{
			if (k < Count && m_Runtime.Stack[m_At + 1 + k].IsObject)
			{
				fields = new JsFields(m_Runtime, s, (PlainObject)m_Runtime.Stack[m_At + 1 + k].Object);
				return true;
			}

			fields = default(JsFields);
			return Wrong(k, "a " + s.Name + ", or an object with " + string.Join(", ", s.FieldNames));
		}

		public bool ThisStruct(JsStruct s, out JsFields fields)
		{
			ref Value v = ref m_Runtime.Stack[m_At];
			fields = v.IsObject ? new JsFields(m_Runtime, s, (PlainObject)v.Object) : default(JsFields);
			return v.IsObject || WrongThis();
		}

		// ---- errors ----

		public bool Wrong(int k, string wanted)
		{
			return m_Runtime.FailType(m_Class.MemberName(m_Member) + " wants " + wanted + " as argument " + (k + 1) + ", not " + Describe(k));
		}

		public bool WrongThis() { return m_Runtime.FailType(m_Class.MemberName(m_Member) + " was called on something that is no " + m_Class.Name); }
		public bool NoConstructor() { return m_Runtime.FailType(m_Class.Name + " cannot be made by a script"); }
		public bool NeedsNew() { return m_Runtime.FailType("Class constructor " + m_Class.Name + " cannot be invoked without 'new'"); }

		public bool NoOverload()
		{
			string all = "";

			for (int k = 0; k < Count; k++)
				all += (k == 0 ? "" : ", ") + Describe(k);

			return m_Runtime.FailType(m_Class.MemberName(m_Member) + " cannot be called with (" + all + ")");
		}

		string Describe(int k)
		{
			if (k >= Count)
				return "nothing";

			Value v = m_Runtime.Stack[m_At + 1 + k];

			if (v.IsNumber)
				return Runtime.NumberToText(v.Number);

			if (v.IsNullish)
				return v.Is(Tag.Null) ? "null" : "undefined";

			if (v.IsText)
				return "a text";

			if (v.IsObject && ((JsObject)v.Object).Shape.Proto != null)
			{
				JsObject proto = ((JsObject)v.Object).Shape.Proto;
				int tag = proto.Shape.Find(m_Runtime.SymbolToStringTag);

				if (tag >= 0 && proto.Slot(tag).IsString)
					return "a " + proto.Slot(tag).Object;
			}

			return v.IsFunction ? "a function" : v.IsArray ? "an array" : v.IsBoolean ? v.IsTrue ? "true" : "false" : "an object";
		}

		// ---- the result ----

		public bool Return()
		{
			m_Runtime.Stack[m_To].SetEmpty(Tag.Undefined);
			return true;
		}

		public bool Return(double value)
		{
			m_Runtime.Stack[m_To].SetNumber(double.IsNaN(value) ? double.NaN : value);
			return true;
		}

		// Of 64 bits: a number holds 53 of them.
		public bool ReturnLong(long value)
		{
			return value >= -9007199254740991 && value <= 9007199254740991 ? Return((double)value) : m_Runtime.Fail("RangeError", m_Class.MemberName(m_Member) + " gave " + value + ", which a number cannot hold");
		}

		public bool ReturnLong(ulong value)
		{
			return value <= 9007199254740991 ? Return((double)value) : m_Runtime.Fail("RangeError", m_Class.MemberName(m_Member) + " gave " + value + ", which a number cannot hold");
		}

		public bool Return(bool value)
		{
			m_Runtime.Stack[m_To].SetBoolean(value);
			return true;
		}

		public bool Return(string value)
		{
			if (value == null)
				m_Runtime.Stack[m_To].SetEmpty(Tag.Null);
			else
			{
				m_Runtime.Charge(24 + 2 * value.Length);
				m_Runtime.Stack[m_To].SetObject(Tag.String, value);
			}

			return true;
		}

		// An object of an exported class.
		public bool ReturnObject(object value)
		{
			if (value == null)
				m_Runtime.Stack[m_To].SetEmpty(Tag.Null);
			else
			{
				PlainObject o = m_Runtime.Script.ObjectOf(value);

				if (m_New != null && m_New != m_Class.Constructor)
					o.IsClosed = false; // a class of the script extends this one: the engine gives it that prototype, and it may have fields

				m_Runtime.Stack[m_To].SetObject(Tag.Object, o);
			}

			return true;
		}

		public bool ReturnFunction(Action action)
		{
			m_Runtime.Stack[m_To].SetObject(Tag.Function, m_Runtime.MakeNative("", (r, at, n, to) =>
			{
				action();
				r.Stack[to].SetEmpty(Tag.Undefined);
				return true;
			}));
			return true;
		}

		// A struct as the result: into argument k, if the script passed one more than the member takes, or into a new object.
		public JsFields ReturnStruct(JsStruct s, int k)
		{
			PlainObject o = null;

			if (k < Count && m_Runtime.Stack[m_At + 1 + k].IsObject)
			{
				o = (PlainObject)m_Runtime.Stack[m_At + 1 + k].Object;

				if (o.Shape != s.Shape)
					o = null;
			}

			if (o == null)
				o = m_Runtime.MakeStruct(s);

			m_Runtime.Stack[m_To].SetObject(Tag.Object, o);
			return new JsFields(m_Runtime, s, o);
		}
	}

	// The fields of a struct in an object of a script, by their place in the struct.
	[EditorBrowsable(EditorBrowsableState.Never)]
	public struct JsFields
	{
		readonly Runtime m_Runtime;
		readonly JsStruct m_Struct;
		readonly PlainObject m_Object;

		internal JsFields(Runtime runtime, JsStruct s, PlainObject o)
		{
			m_Runtime = runtime;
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
			return m_Runtime.FailType(m_Struct.FieldNames[k] + " of a " + m_Struct.Name + " has to be a number");
		}

		// For a field with a whole number type.
		public bool Get(int k, double least, double most, out double value)
		{
			return Get(k, out value) && (value >= least && value <= most && value == Math.Floor(value)
				|| m_Runtime.FailType(m_Struct.FieldNames[k] + " of a " + m_Struct.Name + " has to be a whole number from " + Runtime.NumberToText(least) + " to " + Runtime.NumberToText(most)));
		}

		public void Set(int k, double value)
		{
			if (m_Object.Shape == m_Struct.Shape)
				m_Object.At(k).SetNumber(double.IsNaN(value) ? double.NaN : value);
			else
			{
				int slot = m_Object.Shape.Find(m_Struct.Fields[k]);

				if (slot >= 0)
					m_Object.Slot(slot).SetNumber(double.IsNaN(value) ? double.NaN : value);
			}
		}
	}
}
