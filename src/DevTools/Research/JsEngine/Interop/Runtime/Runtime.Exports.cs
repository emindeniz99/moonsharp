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
			Shape shape = new Shape(NewProto());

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
	}
}
