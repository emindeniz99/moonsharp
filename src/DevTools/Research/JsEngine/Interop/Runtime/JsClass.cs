using System;
using System.ComponentModel;

namespace JsEngine
{
	// What the generator writes for each exported class: its members by number. One for each JsScript.
	[EditorBrowsable(EditorBrowsableState.Never)]
	public abstract class JsClass
	{
		public readonly string Name;
		public readonly Type Type;
		internal Runtime Runtime;
		internal Shape Shape;
		internal JsStruct Struct; // of a struct that is exported
		internal JsFunction Constructor;
		string[] m_Members = new string[8];

		protected JsClass(string name, Type type)
		{
			Name = name;
			Type = type;
		}

		// Calls Method, Property .. of m for each member.
		public abstract void AddMembers(JsMembers m);

		// Calls the member. False: the error is set.
		public abstract bool Invoke(int member, ref JsCall c);

		internal void NameMember(int member, string name)
		{
			if (member >= m_Members.Length)
				Array.Resize(ref m_Members, 2 * member);

			m_Members[member] = name;
		}

		internal string MemberName(int member) { return Name + (m_Members[member] == null ? "" : "." + m_Members[member]); }
	}

	// An exported struct: a script has it as an object with its fields, a copy like each value of a struct.
	[EditorBrowsable(EditorBrowsableState.Never)]
	public sealed class JsStruct
	{
		public readonly string Name;
		public readonly Type Type;
		internal readonly string[] FieldNames;
		internal Runtime Runtime;
		internal Name[] Fields;
		internal Shape Shape;

		public JsStruct(string name, Type type, params string[] fields)
		{
			Name = name;
			Type = type;
			FieldNames = fields;
		}
	}

	[EditorBrowsable(EditorBrowsableState.Never)]
	public struct JsMembers
	{
		internal Runtime Runtime;
		internal JsClass Class;
		internal JsObject Proto, Constructor;

		public JsScript Script { get { return Runtime.Script; } }

		public void Method(int member, string name, int length, bool isStatic = false)
		{
			Class.NameMember(member, name);
			Runtime.AddMethod(isStatic ? Constructor : Proto, name, length, Runtime.NativeOf(Class, member));
		}

		// setter -1: it can only be read.
		public void Property(int getter, int setter, string name, bool isStatic = false)
		{
			Class.NameMember(getter, name);

			if (setter >= 0)
				Class.NameMember(setter, name);

			Runtime.AddProperty(isStatic ? Constructor : Proto, name, Runtime.NativeOf(Class, getter), setter < 0 ? null : Runtime.NativeOf(Class, setter));
		}
	}

	// What the border needs of the engine.
	sealed partial class Runtime
	{
		public JsScript Script;

		internal Native NativeOf(JsClass c, int member)
		{
			return (r, at, n, to) =>
			{
				var call = new JsCall(c, member, at, n, to);
				Exception caught;

				try
				{
					return c.Invoke(member, ref call);
				}
				catch (Exception e)
				{
					caught = e;
				}

				return r.FailWith(caught);
			};
		}

		// An error for the script: the message without the stack trace. What a script threw through C# goes on as it was.
		internal bool FailWith(Exception e)
		{
			var thrown = e as JsException;

			if (thrown != null && thrown.Runtime == this)
			{
				Error = thrown.Value;
				m_Stopped = thrown.Stopped;
				return false;
			}

			return Fail("Error", e.Message);
		}

		internal void AddStruct(JsStruct s)
		{
			s.Runtime = this;
			s.Fields = new Name[s.FieldNames.Length];
			Shape shape = new Shape(NewProto());

			for (int k = 0; k < s.Fields.Length; k++)
				shape = shape.With(s.Fields[k] = NameOf(s.FieldNames[k], true), Flags.Writable | Flags.Enumerable);

			s.Shape = shape;
		}

		internal void AddClass(JsScript script, JsClass c, JsClass above, JsStruct s)
		{
			JsObject proto = s != null ? s.Shape.Proto : NewProto();
			c.Runtime = this;
			c.Struct = s;
			c.Shape = s != null ? s.Shape : new Shape(proto);
			c.NameMember(0, null);
			JsFunction f = c.Constructor = Constructor(c.Name, 0, proto, NativeOf(c, 0));
			Define(proto, SymbolToStringTag, Flags.Configurable, Value.Of(c.Name));

			if (above != null)
			{
				SetPrototype(proto, above.Shape.Proto);
				SetPrototype(f, above.Constructor);
				c.Shape = new Shape(proto);
			}

			c.AddMembers(new JsMembers { Runtime = this, Class = c, Proto = proto, Constructor = PropertiesOf(f) });
		}

		internal void AddEnum(string name, string[] names, double[] values)
		{
			var o = new PlainObject(ObjectShape);

			for (int k = 0; k < names.Length; k++)
				Define(o, NameOf(names[k], true), Flags.Enumerable, Value.Of(values[k]));

			o.IsClosed = true;
			Define(Global, NameOf(name, true), Flags.Writable | Flags.Configurable, Value.Of(o));
		}

		internal void AddMethod(JsObject o, string name, int length, Native f) { Method(o, name, length, f); }
		internal void AddProperty(JsObject o, string name, Native getter, Native setter) { Getter(o, name, getter, setter); }

		// Closed, so that a wrong name in an assignment does not stay on it.
		internal PlainObject MakeExported(Shape shape, object o)
		{
			Charge(PlainObject.Bytes + 40);
			return new PlainObject(shape) { Data = o, IsClosed = true };
		}

		internal PlainObject MakeStruct(JsStruct s)
		{
			int count = s.Fields.Length;
			Charge(PlainObject.Bytes + 16 * count);
			var o = new PlainObject(s.Shape);
			o.Make(count);
			return o;
		}

		internal JsFunction MakeNative(string name, Native f)
		{
			Charge(JsFunction.Bytes + 64);
			return new JsFunction { Native = f, Name = name };
		}

		// ---- a call from C# ----

		// Room for this and count arguments after everything in use. outermost: no script runs, so the time begins here.
		internal int Open(int count, out bool outermost)
		{
			int at = Top();
			outermost = m_NativeDepth == 0;

			if (outermost)
			{
				m_Stopped = false;
				m_Deadline = TimeLimitMs > 0 ? System.Diagnostics.Stopwatch.GetTimestamp() + TimeLimitMs * System.Diagnostics.Stopwatch.Frequency / 1000 : long.MaxValue;
			}

			if (at + count + 2 > Stack.Length && !Grow(at + count + 2))
				throw Leave(at, outermost);

			if (at + count + 1 > m_Used)
				m_Used = at + count + 1;

			Stack[at].SetEmpty(Tag.Undefined);
			return at;
		}

		// Lets go of the objects in the registers.
		internal void Close(int at, bool outermost)
		{
			if (!outermost)
				return;

			// Call does not count the registers of a library function, such as a getter, that it calls above the last frame: 16 more.
			Array.Clear(Stack, 0, Math.Min(m_Used + 16, Stack.Length));
			m_Used = 0;
			m_Result.SetEmpty(Tag.Undefined);
			Error.SetEmpty(Tag.Undefined);
		}

		internal JsException WrongResult(string message)
		{
			return new JsException(this, "TypeError: " + message, Value.Of(MakeError(ErrorProto("TypeError"), message)), false);
		}

		// After a call that failed.
		internal JsException Leave(int at, bool outermost)
		{
			Value error = Error;
			bool stopped = m_Stopped;
			string place = m_Place, text;
			m_Stopped = false;
			Close(at, outermost);

			if (!ToText(ref error, out text))
				text = "an error without a text";

			return new JsException(this, text + (place != null ? " (" + place + ")" : ""), error, stopped);
		}
	}
}
