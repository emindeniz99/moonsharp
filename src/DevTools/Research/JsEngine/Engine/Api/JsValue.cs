using System;

namespace JsEngine
{
	/// <summary>What kind of value a <see cref="JsValue"/> is.</summary>
	public enum JsType
	{
		/// <summary>No value. <c>default(JsValue)</c> is undefined.</summary>
		Undefined,
		/// <summary>null.</summary>
		Null,
		/// <summary>true or false.</summary>
		Boolean,
		/// <summary>A number, always a double.</summary>
		Number,
		/// <summary>A text.</summary>
		String,
		/// <summary>A symbol.</summary>
		Symbol,
		/// <summary>An object, an array too.</summary>
		Object,
		/// <summary>A function or a class.</summary>
		Function,
		/// <summary>A big integer of <see cref="JsLibrary.BigIntegers"/>. C# exchanges one as a text: <c>String(id)</c> and <c>BigInt(text)</c> in the script.</summary>
		BigInt
	}

	/// <summary>
	/// A value of a script: a number, a text, an object .. It is a struct, so passing numbers makes no garbage. An object belongs to the engine that made
	/// it, and lives as long as C# holds it. The memory limit does not count what only C# holds.
	/// </summary>
	public readonly partial struct JsValue : IEquatable<JsValue>
	{
		// The owner of what is no object. Null means undefined, so that default(JsValue) is.
		static readonly object s_Nobody = new object();

		readonly object m_Owner;
		readonly Value m_Value;

		internal JsValue(Engine engine, Value value)
		{
			m_Value = value;
			m_Owner = value.IsUndefined ? null : value.HasProperties || value.Is(Tag.BigInt) ? engine : s_Nobody;
		}

		/// <summary>null of JavaScript. A C# text that is null becomes it too.</summary>
		public static JsValue Null { get { return new JsValue(null, Value.Null); } }

		/// <summary>A number. int, float and long come here as well; a long above 2^53 loses its last digits.</summary>
		public static implicit operator JsValue(double number)
		{
			// The bits of some NaNs mean other things inside.
			return new JsValue(null, Value.Of(double.IsNaN(number) ? double.NaN : number));
		}

		/// <summary>A text, or null.</summary>
		public static implicit operator JsValue(string text) { return new JsValue(null, text == null ? Value.Null : Value.Of(text)); }

		/// <summary>true or false.</summary>
		public static implicit operator JsValue(bool value) { return new JsValue(null, Value.Of(value)); }

		/// <summary>What kind of value this is.</summary>
		public JsType Type
		{
			get
			{
				if (m_Owner == null)
					return JsType.Undefined;

				switch (m_Value.Type)
				{
					case Tag.Number: return JsType.Number;
					case Tag.Null: return JsType.Null;
					case Tag.Boolean: return JsType.Boolean;
					case Tag.String:
					case Tag.Rope: return JsType.String;
					case Tag.Symbol: return JsType.Symbol;
					case Tag.Function: return JsType.Function;
					case Tag.BigInt: return JsType.BigInt;
					default: return JsType.Object;
				}
			}
		}

		/// <summary>undefined or null.</summary>
		public bool IsNullish { get { return m_Owner == null || m_Value.IsNullish; } }

		/// <summary>An array of JavaScript.</summary>
		public bool IsArray { get { return m_Owner != null && m_Value.IsArray; } }

		/// <summary>The number. Nothing is converted: an exception if this is something else.</summary>
		public double AsNumber() { return Type == JsType.Number ? m_Value.Number : throw Wrong("a number"); }

		/// <summary>The text. Nothing is converted: an exception if this is something else.</summary>
		public string AsString() { return Type == JsType.String ? Rope.TextOf(m_Value.Object) : throw Wrong("a text"); }

		/// <summary>The truth value. Nothing is converted: an exception if this is something else.</summary>
		public bool AsBoolean() { return Type == JsType.Boolean ? m_Value.IsTrue : throw Wrong("true or false"); }

		/// <summary>
		/// The bytes of an ArrayBuffer, a typed array or a DataView: the memory that the script has and no copy; <c>AsBytes().ToArray()</c> is one. An exception if this is something
		/// else. Ask again after a script has changed the size of the buffer.
		/// </summary>
		public ArraySegment<byte> AsBytes()
		{
			byte[] bytes;
			int offset, count;
			return m_Owner is Engine && Runtime.BytesOf(m_Value, out bytes, out offset, out count) ? new ArraySegment<byte>(bytes, offset, count) : throw Wrong("an ArrayBuffer or a view on one");
		}

		/// <summary>The property with this name, undefined if there is none. A getter of the script runs.</summary>
		public JsValue Get(string name) { return Owner.Read(m_Value, Value.Of(Known(name))); }

		/// <summary>The element of an array.</summary>
		public JsValue Get(int index) { return Owner.Read(m_Value, Value.Of((double)index)); }

		/// <summary>Sets a property. An exception if the object does not allow it.</summary>
		public void Set(string name, JsValue value) { Owner.Write(m_Value, Value.Of(Known(name)), value); }

		/// <summary>Sets an element of an array, which grows when it has to.</summary>
		public void Set(int index, JsValue value) { Owner.Write(m_Value, Value.Of((double)index), value); }

		/// <summary>The names of the object's own properties, as Object.keys gives them.</summary>
		public string[] Keys() { return Owner.KeysOf(m_Value); }

		/// <summary>Calls this function. With up to three arguments the call itself makes no garbage.</summary>
		public JsValue Call() { return Owner.Call(m_Value, 0, null); }

		/// <summary>Calls this function with one argument.</summary>
		public JsValue Call(JsValue a) { return Owner.Call(m_Value, 1, null, a); }

		/// <summary>Calls this function with two arguments.</summary>
		public JsValue Call(JsValue a, JsValue b) { return Owner.Call(m_Value, 2, null, a, b); }

		/// <summary>Calls this function with three arguments.</summary>
		public JsValue Call(JsValue a, JsValue b, JsValue c) { return Owner.Call(m_Value, 3, null, a, b, c); }

		/// <summary>Calls this function with any number of arguments. An array that is used again makes no garbage.</summary>
		public JsValue Call(params JsValue[] arguments) { return Owner.Call(m_Value, Known(arguments).Length, arguments); }

		/// <summary>Calls the method with this name, as <c>value.name()</c> does.</summary>
		public JsValue Invoke(string name) { return Owner.Invoke(m_Value, Known(name), 0, null); }

		/// <summary>Calls the method with this name with one argument.</summary>
		public JsValue Invoke(string name, JsValue a) { return Owner.Invoke(m_Value, Known(name), 1, null, a); }

		/// <summary>Calls the method with this name with two arguments.</summary>
		public JsValue Invoke(string name, JsValue a, JsValue b) { return Owner.Invoke(m_Value, Known(name), 2, null, a, b); }

		/// <summary>Calls the method with this name with three arguments.</summary>
		public JsValue Invoke(string name, JsValue a, JsValue b, JsValue c) { return Owner.Invoke(m_Value, Known(name), 3, null, a, b, c); }

		/// <summary>Calls the method with this name with any number of arguments.</summary>
		public JsValue Invoke(string name, params JsValue[] arguments)
		{
			return Owner.Invoke(m_Value, Known(name), Known(arguments).Length, arguments);
		}

		/// <summary>
		/// What a promise gives, as <c>await</c> does: false while it is waiting, and an exception if it was rejected. A value that is no promise is its own
		/// result. Ask once per frame, after <see cref="Engine.Tick"/>.
		/// </summary>
		public bool TryGetResult(out JsValue result)
		{
			var engine = m_Owner as Engine;
			result = this;
			return engine == null || engine.ResultOf(m_Value, ref result);
		}

		/// <summary>The same value: === of JavaScript, but NaN is NaN.</summary>
		public bool Equals(JsValue other)
		{
			if (m_Owner == null || other.m_Owner == null)
				return m_Owner == other.m_Owner;

			Value a = m_Value, b = other.m_Value;
			return Value.StrictEquals(ref a, ref b) || a.IsNumber && b.IsNumber && double.IsNaN(a.Number) && double.IsNaN(b.Number);
		}

		/// <summary>See <see cref="Equals(JsValue)"/>.</summary>
		public override bool Equals(object other) { return other is JsValue && Equals((JsValue)other); }

		/// <summary>A hash that agrees with <see cref="Equals(JsValue)"/>.</summary>
		public override int GetHashCode()
		{
			switch (Type)
			{
				case JsType.Undefined: return 0;
				case JsType.Number: return (m_Value.Number + 0.0).GetHashCode(); // 0 and -0 are equal
				case JsType.String: return Rope.TextOf(m_Value.Object).GetHashCode();
				case JsType.Boolean: return m_Value.IsTrue ? 1 : 2;
				default: return m_Value.Object == null ? 3 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(m_Value.Object);
			}
		}

		/// <summary>The value for a person to read, objects as console.log shows them. No code of the script runs.</summary>
		public override string ToString()
		{
			var engine = m_Owner as Engine;

			switch (Type)
			{
				case JsType.Undefined: return "undefined";
				case JsType.Null: return "null";
				case JsType.Boolean: return m_Value.IsTrue ? "true" : "false";
				case JsType.Number: return Numerals.ToText(m_Value.Number);
				case JsType.String: return Rope.TextOf(m_Value.Object);
				case JsType.Symbol: return m_Value.Object.ToString();
				default: return engine.Show(m_Value);
			}
		}

		// The value for engine, which must be the one that it belongs to.
		// As in if (v).
		internal bool IsTruthy { get { return m_Owner != null && m_Value.Truthy; } }

		internal Value For(Engine engine)
		{
			if (m_Owner == null)
				return Value.Undefined;

			if (m_Owner != s_Nobody && m_Owner != engine)
				throw new ArgumentException("this object belongs to another engine");

			return m_Value;
		}

		Engine Owner { get { return m_Owner as Engine ?? throw new InvalidOperationException("the value is " + ToString() + " and no object"); } }

		// Any engine can take it.
		internal bool IsFree(Engine engine) { return !(m_Owner is Engine) || m_Owner == engine; }

		static T Known<T>(T given) where T : class { return given ?? throw new ArgumentNullException(); }

		InvalidCastException Wrong(string wanted) { return new InvalidCastException("the value is " + ToString() + " and not " + wanted); }
	}
}
