using System;
using JsEngine.Generated;

namespace JsEngine
{
	// What the border needs of the engine.
	sealed partial class Runtime
	{
		public JsTypes Types;

		public Native NativeOf(JsClass c, int member)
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

		public void AddStruct(JsStruct s)
		{
			s.Runtime = this;
			s.Fields = new Name[s.FieldNames.Length];
			Shape shape = new Shape(NewProto());

			for (int k = 0; k < s.Fields.Length; k++)
				shape = shape.With(s.Fields[k] = NameOf(s.FieldNames[k], true), Flags.Writable | Flags.Enumerable);

			s.Shape = shape;
		}

		public void AddClass(JsClass c, JsClass above, JsStruct s)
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

		public void AddEnum(string name, string[] names, double[] values)
		{
			var o = new PlainObject(ObjectShape);

			for (int k = 0; k < names.Length; k++)
				Define(o, NameOf(names[k], true), Flags.Enumerable, Value.Of(values[k]));

			o.IsClosed = true;
			Define(Global, NameOf(name, true), Flags.Writable | Flags.Configurable, Value.Of(o));
		}

		public void AddMethod(JsObject o, string name, int length, Native f) { Method(o, name, length, f); }
		public void AddProperty(JsObject o, string name, Native getter, Native setter) { Getter(o, name, getter, setter); }

		// Closed, so that a wrong name in an assignment does not stay on it.
		public PlainObject MakeExported(Shape shape, object o)
		{
			Charge(PlainObject.Bytes + 40);
			return new PlainObject(shape) { Data = o, IsClosed = true };
		}

		public PlainObject MakeStruct(JsStruct s)
		{
			int count = s.Fields.Length;
			Charge(PlainObject.Bytes + 16 * count);
			var o = new PlainObject(s.Shape);
			o.Make(count);
			return o;
		}

		public JsFunction MakeNative(string name, Native f)
		{
			Charge(JsFunction.Bytes + 64);
			return new JsFunction { Native = f, Name = name };
		}

		// ---- a call from C# ----

		// Room for this and count arguments after everything in use. outermost: no script runs, so the time begins here.
		public int Open(int count, out bool outermost)
		{
			int at = Top();
			outermost = m_NativeDepth == 0;

			if (outermost)
				Begin();

			if (at + count + 2 > Stack.Length && !Grow(at + count + 2))
				throw Leave(outermost);

			if (at + count + 1 > m_Used)
				m_Used = at + count + 1;

			Stack[at].SetEmpty(Tag.Undefined);
			return at;
		}

		public JsException WrongResult(string message)
		{
			return ExceptionFor(Types.Engine, Value.Of(MakeError(ErrorProto("TypeError"), message)), false);
		}

		// After a call that failed.
		public JsException Leave(bool outermost)
		{
			Value error = Error;
			bool stopped = m_Stopped;
			JsException exception = ExceptionFor(Types.Engine, error, stopped);
			Close(outermost);
			return exception;
		}
	}
}
