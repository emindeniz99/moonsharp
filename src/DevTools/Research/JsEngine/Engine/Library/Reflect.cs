using System.Collections.Generic;

namespace JsEngine
{
	sealed partial class Runtime
	{
		void SetupReflect()
		{
			var o = new PlainObject(ObjectShape);
			Define(Global, NameOf("Reflect", true), Flags.Writable | Flags.Configurable, Value.Of(o));
			Define(o, SymbolToStringTag, Flags.Configurable, Value.Of("Reflect"));

			Method(o, "apply", 3, (r, at, n, to) =>
			{
				JsFunction f;
				int c, count;
				Value self = r.Argument(at, n, 1), list = r.Argument(at, n, 2);

				if (!r.FunctionArgument(at, n, 0, out f) || !r.Reserve(1, out c))
					return false;

				r.Stack[c] = self;
				return r.ReserveList(list, out count) && r.Call(f, c, count, to);
			});
			Method(o, "construct", 2, (r, at, n, to) =>
			{
				Value f = r.Argument(at, n, 0), list = r.Argument(at, n, 1), target = n > 2 ? r.Argument(at, n, 2) : f;
				int c, count;

				if (!f.IsFunction || !((JsFunction)f.Object).IsConstructor)
					return r.FailType(r.TextOf(f) + " is not a constructor");

				if (!target.IsFunction || !((JsFunction)target.Object).IsConstructor)
					return r.FailType(r.TextOf(target) + " is not a constructor");

				return r.Reserve(1, out c) && r.ReserveList(list, out count) && r.Construct((JsFunction)f.Object, c, count, (JsFunction)target.Object, to);
			});
			Method(o, "defineProperty", 3, (r, at, n, to) =>
			{
				JsObject x;
				Value key = r.Argument(at, n, 1);
				int place;
				Name name;
				Descriptor d;
				bool done;
				return r.ReflectTarget(at, n, "defineProperty", out x) && r.KeyOf(ref key, true, out place, out name) && r.ReadDescriptor(r.Argument(at, n, 2), out d)
					&& r.DefineOwn(x, place, name, ref d, false, out done) && r.Return(to, Value.Of(done));
			});
			Method(o, "deleteProperty", 2, (r, at, n, to) =>
			{
				JsObject x;
				Value key = r.Argument(at, n, 1), self = r.Argument(at, n, 0);
				int place;
				Name name;
				Descriptor d;

				if (!r.ReflectTarget(at, n, "deleteProperty", out x) || !r.KeyOf(ref key, true, out place, out name))
					return false;

				if (r.GetOwn(x, place, name, out d) && (d.Flags & Flags.Configurable) == 0)
					return r.Return(to, Value.Of(false));

				key = place >= 0 ? Value.Of((double)place) : r.KeyValue(name);
				return r.DeleteElement(ref self, ref key, to);
			});
			Method(o, "get", 2, (r, at, n, to) =>
			{
				JsObject x;
				Value key = r.Argument(at, n, 1), self = n > 2 ? r.Argument(at, n, 2) : r.Argument(at, n, 0);
				int place;
				Name name;

				if (!r.ReflectTarget(at, n, "get", out x) || !r.KeyOf(ref key, false, out place, out name))
					return false;

				for (; x != null; x = x.Shape.Proto)
				{
					Descriptor d;

					if (r.GetOwn(x, place, name, out d))
						return d.Getter != null ? r.CallWith(d.Getter, self, 0, default(Value), to) : r.Return(to, d.Value);
				}

				return r.Return(to, Value.Undefined);
			});
			Method(o, "set", 3, (r, at, n, to) =>
			{
				JsObject x;
				Value key = r.Argument(at, n, 1);
				int place;
				Name name;
				bool done;
				return r.ReflectTarget(at, n, "set", out x) && r.KeyOf(ref key, true, out place, out name)
					&& r.SetWithReceiver(x, place, name, r.Argument(at, n, 2), n > 3 ? r.Argument(at, n, 3) : r.Argument(at, n, 0), out done) && r.Return(to, Value.Of(done));
			});
			Method(o, "getOwnPropertyDescriptor", 2, (r, at, n, to) =>
			{
				JsObject x;
				Value key = r.Argument(at, n, 1);
				int place;
				Name name;
				Descriptor d;
				return r.ReflectTarget(at, n, "getOwnPropertyDescriptor", out x) && r.KeyOf(ref key, false, out place, out name)
					&& r.Return(to, r.GetOwn(x, place, name, out d) ? r.DescriptorValue(ref d) : Value.Undefined);
			});
			Method(o, "getPrototypeOf", 1, (r, at, n, to) =>
			{
				JsObject x;
				return r.ReflectTarget(at, n, "getPrototypeOf", out x) && r.Return(to, ValueOf(x.Shape.Proto));
			});
			Method(o, "setPrototypeOf", 2, (r, at, n, to) =>
			{
				JsObject x;
				Value v = r.Argument(at, n, 1);

				if (!r.ReflectTarget(at, n, "setPrototypeOf", out x))
					return false;

				if (!v.Is(Tag.Null) && !v.HasProperties)
					return r.FailType("Object prototype may only be an Object or null: " + r.TextOf(v));

				JsObject proto = r.ObjectOf(ref v);
				return r.Return(to, Value.Of(r.CanHavePrototype(x, proto) && r.SetPrototype(x, proto)));
			});
			Method(o, "has", 2, (r, at, n, to) =>
			{
				JsObject x;
				Value key = r.Argument(at, n, 1), self = r.Argument(at, n, 0);
				return r.ReflectTarget(at, n, "has", out x) && r.HasElement(ref key, ref self, to);
			});
			Method(o, "isExtensible", 1, (r, at, n, to) =>
			{
				JsObject x;
				return r.ReflectTarget(at, n, "isExtensible", out x) && r.Return(to, Value.Of(!x.IsClosed));
			});
			Method(o, "preventExtensions", 1, (r, at, n, to) =>
			{
				JsObject x;

				if (!r.ReflectTarget(at, n, "preventExtensions", out x))
					return false;

				r.Close(x);
				return r.Return(to, Value.Of(true));
			});
			Method(o, "ownKeys", 1, (r, at, n, to) =>
			{
				JsObject x;
				return r.ReflectTarget(at, n, "ownKeys", out x) && r.OwnKeyList(r.Stack[at + 1], true, true, to);
			});
		}

		bool ReflectTarget(int at, int n, string what, out JsObject o)
		{
			Value v = Argument(at, n, 0);
			o = ObjectOf(ref v);
			return o != null || FailType("Reflect." + what + " called on non-object");
		}

		// OrdinarySet: the property is searched from o on and written to the receiver.
		bool SetWithReceiver(JsObject o, int place, Name name, Value value, Value receiver, out bool done)
		{
			Descriptor d = default(Descriptor);
			bool found = false;
			done = false;

			for (; o != null && !found; o = o.Shape.Proto)
			{
				found = GetOwn(o, place, name, out d);

				// A typed array has a word on every number.
				if (o.Kind == ObjectKind.View && (place >= 0 || IsNumeral(name)) && (!found || receiver.Object == o))
				{
					done = true;
					return receiver.Object != o || WriteView(o, place, ref value);
				}
			}

			if (d.IsAccessor)
			{
				done = d.Setter != null;
				return !done || CallWith(d.Setter, receiver, 1, value, Top());
			}

			if (found && (d.Flags & Flags.Writable) == 0 || !receiver.HasProperties)
				return true;

			JsObject target = ObjectOf(ref receiver);
			Descriptor own;
			var write = new Descriptor { Has = Parts.Value, Value = value };

			if (GetOwn(target, place, name, out own))
			{
				if (own.IsAccessor || (own.Flags & Flags.Writable) == 0)
					return true;
			}
			else
			{
				write.Has |= Parts.Writable | Parts.Enumerable | Parts.Configurable;
				write.Flags = Flags.All;
			}

			return DefineOwn(target, place, name, ref write, false, out done);
		}
	}
}
