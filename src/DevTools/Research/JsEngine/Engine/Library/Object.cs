using System;
using System.Collections.Generic;

namespace JsEngine
{
	sealed partial class Runtime
	{
		void SetupObject()
		{
			JsObject o = PropertiesOf(Constructor("Object", 1, ObjectProto, (r, at, n, to) => r.Return(to, n > 0 && r.Stack[at + 1].HasProperties ? r.Stack[at + 1] : Value.Of(new PlainObject(r.ObjectShape)))));
			Method(o, "keys", 1, (r, at, n, to) => r.Keys(at, n, to));
			Method(o, "getPrototypeOf", 1, (r, at, n, to) =>
			{
				JsObject x;
				return r.ObjectArgument(at, n, 0, out x) && r.Return(to, ValueOf(x.Shape.Proto));
			});
			Method(o, "setPrototypeOf", 2, (r, at, n, to) =>
			{
				JsObject x;

				if (!r.ObjectArgument(at, n, 0, out x) || n < 2 || !r.Stack[at + 2].Is(Tag.Null) && !r.Stack[at + 2].HasProperties)
					return r.FailType("Object prototype may only be an Object or null: " + (n < 2 ? "undefined" : r.TextOf(r.Stack[at + 2])));

				return r.SetPrototype(x, r.ObjectOf(ref r.Stack[at + 2])) && r.Return(to, r.Stack[at + 1]);
			});
			Method(o, "create", 2, (r, at, n, to) =>
			{
				if (n < 1 || !r.Stack[at + 1].Is(Tag.Null) && !r.Stack[at + 1].HasProperties)
					return r.FailType("Object prototype may only be an Object or null: " + (n < 1 ? "undefined" : r.TextOf(r.Stack[at + 1])));

				r.Charge(PlainObject.Bytes + 100);
				return r.Return(to, Value.Of(new PlainObject(r.NewRoot(r.ObjectOf(ref r.Stack[at + 1])))));
			});
			Method(o, "freeze", 1, (r, at, n, to) =>
			{
				JsObject x = n > 0 ? r.ObjectOf(ref r.Stack[at + 1]) : null;

				if (x != null)
				{
					if (ElementsOf(x) != null)
						return r.FailType("Object.freeze of an object with elements is not there yet");

					for (int k = 0; k < x.Shape.Count; k++)
						r.Rebuild(x, x.Shape.Proto, k, false, x.Shape.FlagsOf(k) & (Flags.Enumerable | Flags.Accessor));

					x.IsClosed = true;
				}

				return r.Return(to, n > 0 ? r.Stack[at + 1] : Value.Undefined);
			});
			Method(o, "defineProperty", 3, (r, at, n, to) => r.DefineProperty(at, n, to));

			Method(ObjectProto, "toString", 0, (r, at, n, to) => r.Return(to, Value.Of(r.Stack[at].IsNullish ? r.Stack[at].Is(Tag.Null) ? "[object Null]" : "[object Undefined]"
				: r.Stack[at].IsArray ? "[object Array]" : r.Stack[at].IsFunction ? "[object Function]" : "[object Object]")));
			Method(ObjectProto, "valueOf", 0, (r, at, n, to) => r.Return(to, r.Stack[at]));
			Method(ObjectProto, "hasOwnProperty", 1, (r, at, n, to) =>
			{
				Value key = n > 0 ? r.Stack[at + 1] : Value.Undefined;
				int place;
				Name name;
				Value item;

				if (!r.KeyOf(ref key, false, out place, out name))
					return false;

				JsObject x = r.ObjectOf(ref r.Stack[at]);
				return r.Return(to, Value.Of(x != null && (place >= 0 ? FindItem(x, place, out item) : name != null && (x.Shape.Find(name) >= 0 || x.Kind == ObjectKind.Array && name == r.NameLength))));
			});
		}

		bool Keys(int at, int count, int to)
		{
			JsObject o;

			if (!ObjectArgument(at, count, 0, out o) || !Room(JsArray.Bytes))
				return false;

			var items = new List<Value>();
			return OwnKeys(o, items, null) && Return(to, Value.Of(MakeArray(items.ToArray(), items.Count)));
		}

		bool DefineProperty(int at, int count, int to)
		{
			JsObject o, description;
			int place;
			Name name;

			if (!ObjectArgument(at, count, 0, out o) || !ObjectArgument(at, count, 2, out description) || !KeyOf(ref Stack[at + 2], true, out place, out name))
				return false;

			if (place >= 0 || o.Kind == ObjectKind.Array && name == NameLength)
				return FailType("Object.defineProperty for an element or the length of an array is not there yet");

			int slot = o.Shape.Find(name);
			Flags before = slot >= 0 ? o.Shape.FlagsOf(slot) : Flags.None, flags = before;

			if (slot < 0 && o.IsClosed || slot >= 0 && (before & Flags.Configurable) == 0)
				return FailType("Cannot redefine property: " + name);

			// Its value, getter and setter follow the arguments: the frame of a library function is as long as it wants, up to Top.
			int end = Top();
			m_NativeTop = end + 6;

			if (end + 7 > Stack.Length && !Grow(end + 7))
				return false;

			string[] names = { "enumerable", "configurable", "writable", "value", "get", "set" };
			var has = new bool[6];

			for (int k = 0; k < 6; k++)
			{
				Name key = NameOf(names[k], true);

				for (JsObject x = description; x != null && !has[k]; x = x.Shape.Proto)
					has[k] = x.Shape.Find(key) >= 0;

				if (!Get(ref Stack[at + 3], key, end + k))
					return false;
			}

			if (has[0]) flags = Stack[end].Truthy ? flags | Flags.Enumerable : flags & ~Flags.Enumerable;
			if (has[1]) flags = Stack[end + 1].Truthy ? flags | Flags.Configurable : flags & ~Flags.Configurable;

			if (has[4] || has[5])
			{
				if (has[2] || has[3])
					return FailType("Invalid property descriptor. Cannot both specify accessors and a value or writable attribute");

				DefineAccessors(ref Stack[at + 1], name, ref Stack[end + 4], ref Stack[end + 5], flags & ~Flags.Writable);
			}
			else
			{
				if (has[2]) flags = Stack[end + 2].Truthy ? flags | Flags.Writable : flags & ~Flags.Writable;

				if ((has[2] || has[3]) && (flags & Flags.Accessor) != 0)
				{
					flags &= ~Flags.Accessor;
					slot = -1;
				}

				Define(o, name, flags, has[3] || slot < 0 ? Stack[end + 3] : o.Slot(slot));
			}

			return Return(to, Stack[at + 1]);
		}
	}
}
