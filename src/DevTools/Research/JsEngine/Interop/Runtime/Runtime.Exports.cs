using System;
using JsEngine.Generated;

namespace JsEngine
{
	// What the border needs of the engine.
	sealed partial class Runtime
	{
		internal Native NativeOf(JsClass c, int member)
		{
			return (r, at, n, to) =>
			{
				var call = new JsCall(c, member, at, n, to);
				Exception caught;

				try
				{
					if (member == 0 && c.Registry.IsWaiting)
						return call.ReturnObject(c.Registry.TakeWaiting(c));

					return c.Invoke(member, ref call);
				}
				catch (Exception e)
				{
					caught = e;
				}

				return c.Registry.Engine.Failed(r, caught);
			};
		}

		internal Value NewTypeError(string message) { return Value.Of(MakeError(ErrorProto("TypeError"), message)); }

		internal void AddStruct(JsStruct s)
		{
			s.Runtime = this;
			s.Fields = new Name[s.FieldNames.Length];
			JsObject proto = NewProto();
			proto.Data = s; // for JsCall.IsStruct
			Shape shape = new Shape(proto);

			for (int k = 0; k < s.Fields.Length; k++)
				shape = shape.With(s.Fields[k] = NameOf(s.FieldNames[k], true), Flags.Writable | Flags.Enumerable);

			s.Shape = shape;
		}

		internal void AddClass(JsRegistry registry, JsClass c, JsClass above, JsStruct s)
		{
			JsObject proto = s != null ? s.Shape.Proto : NewProto();
			c.Registry = registry;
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

		// The members of more, which is another part of the same type. A member that both have is the later one: both do the same.
		internal void AddMore(JsClass c, JsClass more)
		{
			more.Registry = c.Registry;
			more.Runtime = this;
			more.Struct = c.Struct;
			more.Shape = c.Shape;
			more.Constructor = c.Constructor;
			more.AddMembers(new JsMembers { Runtime = this, Class = more, Proto = c.Shape.Proto, Constructor = PropertiesOf(c.Constructor) });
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

		// Whether the instruction that runs reads a property into this register: so it is no call, and not a library function that reads.
		internal bool IsReading(int to)
		{
			if (m_FrameCount == 0 || m_Pc == 0)
				return false;

			ref Frame frame = ref m_Frames[m_FrameCount - 1];
			ref Instr get = ref frame.Function.Code.Code[m_Pc - 1];
			return get.Op == Op.GetField && frame.Base + get.A == to;
		}

		// For `t.position.x` and `const { x, y } = t.position`: only the next instructions read the object (Compiler.MarkPassing). If all of them take a field, no code runs before the
		// last one and no script can see the object, so one is enough for all. With `const p = t.position` a script has it, and it could be anywhere.
		internal PlainObject StructFor(JsStruct s, int to)
		{
			if (!IsReading(to) || m_Debugger != null)
				return MakeStruct(s);

			FunctionCode code = m_Frames[m_FrameCount - 1].Function.Code;
			Instr get = code.Code[m_Pc - 1];

			if (get.N != 2)
				return MakeStruct(s);

			for (int k = m_Pc; k < code.Code.Length && code.Code[k].Op == Op.GetField && code.Code[k].B == get.A; k++)
				if (Array.IndexOf(s.Fields, code.Names[code.Code[k].C]) < 0)
					return MakeStruct(s);

			return s.Passing ?? (s.Passing = MakeStruct(s));
		}

		internal PlainObject MakeStruct(JsStruct s)
		{
			int count = s.Fields.Length;
			Charge(PlainObject.Bytes + 16 * count);
			var o = new PlainObject(s.Shape);
			o.Make(count);
			return o;
		}

		// To copy a list takes time too: a script can read one with a million numbers in each step of a loop.
		internal void CountItems(int count)
		{
			CountOnly(count);

			if ((m_MemoryLeft -= 16L * count) < 0)
				m_Countdown = 0;
		}

		internal JsArray NewItems(int capacity)
		{
			Charge(JsArray.Bytes);
			CountItems(capacity);
			return MakeArray(capacity == 0 ? Array.Empty<Value>() : new Value[capacity], 0);
		}

		// What Object.freeze does. Nothing can change the flags of a frozen array, so all of them share one object for that.
		internal void Freeze(JsArray o)
		{
			m_HasOdd = true;
			o.IsClosed = true;
			o.Odd = m_Frozen;
		}

		readonly OddItems m_Frozen = new OddItems { Rest = Flags.Enumerable, LengthIsFixed = true };

		internal void SetText(ref Value to, string value)
		{
			if (value == null)
				to.SetEmpty(Tag.Null);
			else
			{
				Charge(24 + 2 * value.Length);
				to.SetObject(Tag.String, value);
			}
		}

		// Two registers for the array that generated code reads and for the element that it is at.
		internal bool OpenItems(JsArray o, out int at)
		{
			if (!Reserve(2, out at))
				return false;

			Stack[at].SetObject(Tag.Array, o);
			return true;
		}

		internal void CloseItems(int at) { m_NativeTop = at; }

		internal JsFunction MakeNative(string name, Native f)
		{
			Charge(JsFunction.Bytes + 64);
			return new JsFunction { Native = f, Name = name };
		}
	}
}
