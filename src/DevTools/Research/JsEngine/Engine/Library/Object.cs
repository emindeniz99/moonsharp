using System;
using System.Collections.Generic;

namespace JsEngine
{
	sealed partial class Runtime
	{
		Name NameWritable, NameEnumerable, NameConfigurable, NameGet, NameSet;
		Shape m_DataDescriptorShape, m_AccessorDescriptorShape;

		void SetupObject()
		{
			NameWritable = NameOf("writable", true);
			NameEnumerable = NameOf("enumerable", true);
			NameConfigurable = NameOf("configurable", true);
			NameGet = NameOf("get", true);
			NameSet = NameOf("set", true);
			m_DataDescriptorShape = ObjectShape.With(NameValue).With(NameWritable).With(NameEnumerable).With(NameConfigurable);
			m_AccessorDescriptorShape = ObjectShape.With(NameGet).With(NameSet).With(NameEnumerable).With(NameConfigurable);
			JsFunction constructor = null;
			JsObject o = PropertiesOf(constructor = Constructor("Object", 1, ObjectProto, (r, at, n, to) =>
			{
				Value v = r.Argument(at, n, 0);
				JsObject x;

				if (v.IsNullish || r.NewTarget != null && r.NewTarget != constructor)
				{
					r.Charge(PlainObject.Bytes);
					return r.Return(to, new PlainObject(r.ObjectShape));
				}

				return r.ToObject(v, out x) && r.Return(to, x);
			}));

			// ---- keys and values ----

			Method(o, "keys", 1, (r, at, n, to) => r.Entries(r.Argument(at, n, 0), true, false, to));
			Method(o, "values", 1, (r, at, n, to) => r.Entries(r.Argument(at, n, 0), false, true, to));
			Method(o, "entries", 1, (r, at, n, to) => r.Entries(r.Argument(at, n, 0), true, true, to));
			Method(o, "getOwnPropertyNames", 1, (r, at, n, to) => r.OwnKeyList(r.Argument(at, n, 0), true, false, to));
			Method(o, "getOwnPropertySymbols", 1, (r, at, n, to) => r.OwnKeyList(r.Argument(at, n, 0), false, true, to));
			Method(o, "assign", 2, (r, at, n, to) =>
			{
				JsObject target;
				int c;

				if (!r.ToObject(r.Argument(at, n, 0), out target) || !r.Reserve(1, out c))
					return false;

				Value result = r.Stack[c] = Value.Of(target);

				for (int k = 1; k < n; k++)
					if (!r.Assign(result, r.Stack[at + 1 + k]))
						return false;

				return r.Return(to, result);
			});
			Method(o, "fromEntries", 1, (r, at, n, to) =>
			{
				int c;

				if (r.Argument(at, n, 0).IsNullish)
					return r.FailType(r.TextOf(r.Argument(at, n, 0)) + " is not iterable");

				if (!r.Reserve(5, out c))
					return false;

				r.Charge(PlainObject.Bytes);
				var made = new PlainObject(r.ObjectShape);
				r.Stack[c] = Value.Of(made);
				r.Stack[c + 1] = r.Stack[at + 1];

				if (!r.OpenIterator(c + 1))
					return false;

				for (int more; (more = r.StepIterator(c + 1, c + 3)) != 0;)
				{
					if (more < 0)
						return false;

					Value entry = r.Stack[c + 3], zero = Value.Of(0.0), one = Value.Of(1.0);
					bool ok = entry.HasProperties || r.FailType("Iterator value " + r.TextOf(entry) + " is not an entry object");

					if (!ok || !r.ReadElement(ref entry, ref zero, c + 3) || !r.ReadElement(ref entry, ref one, c + 4) || !r.CreateProperty(made, r.Stack[c + 3], r.Stack[c + 4]) || !r.Work(8))
						return r.CloseIterator(c + 1, true);
				}

				return r.Return(to, made);
			});
			Method(o, "groupBy", 2, (r, at, n, to) =>
			{
				JsFunction f;
				int c, place;
				Name name;

				if (r.Argument(at, n, 0).IsNullish)
					return r.FailType(r.TextOf(r.Argument(at, n, 0)) + " is not iterable");

				if ((f = r.FunctionArgument(at, n, 1)) == null || !r.Reserve(7, out c))
					return false;

				r.Charge(PlainObject.Bytes + 100);
				var made = new PlainObject(r.NewRoot(null));
				r.Stack[c] = Value.Of(made);
				r.Stack[c + 1] = r.Stack[at + 1];

				if (!r.OpenIterator(c + 1))
					return false;

				int more;

				for (int k = 0; (more = r.StepIterator(c + 1, c + 3)) != 0; k++)
				{
					if (more < 0)
						return false;

					Value item = r.Stack[c + 3];
					r.Stack[c + 4].SetEmpty(Tag.Undefined);
					r.Stack[c + 5] = item;
					r.Stack[c + 6].SetNumber(k);

					if (!r.Call(f, c + 4, 2, c + 4) || !r.KeyOf(ref r.Stack[c + 4], true, out place, out name))
						return r.CloseIterator(c + 1, true);

					Descriptor d;
					JsArray group;

					if (r.GetOwn(made, place, name, out d))
						group = (JsArray)d.Value.Object;
					else
					{
						r.Charge(JsArray.Bytes + 40);
						group = r.MakeArray(new Value[1], 0);
						Value key = place >= 0 ? Value.Of((double)place) : r.KeyValue(name);

						if (!r.CreateProperty(made, key, Value.Of(group)))
							return false;
					}

					if (!r.SetItem(group, group.Length, ref item) || !r.Work(8))
						return false;
				}

				return r.Return(to, made);
			});

			// ---- the prototype ----

			Method(o, "create", 2, (r, at, n, to) =>
			{
				Value proto = r.Argument(at, n, 0), properties = r.Argument(at, n, 1);

				if (!proto.Is(Tag.Null) && !proto.HasProperties)
					return r.FailType("Object prototype may only be an Object or null: " + r.TextOf(proto));

				int c;

				if (!r.Reserve(1, out c))
					return false;

				r.Charge(PlainObject.Bytes + 100);
				var made = new PlainObject(r.NewRoot(r.ObjectOf(ref proto)));
				r.Stack[c] = Value.Of(made);
				return (properties.IsUndefined || r.DefineProperties(made, properties)) && r.Return(to, made);
			});
			Method(o, "getPrototypeOf", 1, (r, at, n, to) =>
			{
				Value v = r.Argument(at, n, 0);
				JsObject x;
				return r.ToObject(v, out x) && r.PrototypeOf(x, out x) && r.Return(to, ValueOf(x));
			});
			Method(o, "setPrototypeOf", 2, (r, at, n, to) =>
			{
				Value v = r.Argument(at, n, 0), proto = r.Argument(at, n, 1);

				if (v.IsNullish)
					return r.FailType("Object.setPrototypeOf called on null or undefined");

				if (!proto.Is(Tag.Null) && !proto.HasProperties)
					return r.FailType("Object prototype may only be an Object or null: " + r.TextOf(proto));

				return (!v.HasProperties || r.SetPrototype(r.ObjectOf(ref v), r.ObjectOf(ref proto))) && r.Return(to, v);
			});

			// ---- descriptors ----

			Method(o, "defineProperty", 3, (r, at, n, to) =>
			{
				Value v = r.Argument(at, n, 0), key = r.Argument(at, n, 1), from = r.Argument(at, n, 2);
				int place;
				Name name;
				Descriptor d;
				bool done;

				if (!v.HasProperties)
					return r.FailType("Object.defineProperty called on non-object");

				return r.KeyOf(ref key, true, out place, out name) && r.ReadDescriptor(from, out d) && r.DefineOwn(r.ObjectOf(ref v), place, name, ref d, true, out done) && r.Return(to, v);
			});
			Method(o, "defineProperties", 2, (r, at, n, to) =>
			{
				Value v = r.Argument(at, n, 0);

				if (!v.HasProperties)
					return r.FailType("Object.defineProperties called on non-object");

				return r.DefineProperties(r.ObjectOf(ref v), r.Argument(at, n, 1)) && r.Return(to, v);
			});
			Method(o, "getOwnPropertyDescriptor", 2, (r, at, n, to) =>
			{
				Value key = r.Argument(at, n, 1);
				JsObject x;
				int place;
				Name name;
				Descriptor d;
				bool found;
				return r.ToObject(r.Argument(at, n, 0), out x) && r.KeyOf(ref key, r.m_HasProxy, out place, out name) && r.FindOwn(x, place, name, out d, out found)
					&& r.Return(to, found ? r.DescriptorValue(ref d) : Value.Undefined);
			});
			Method(o, "getOwnPropertyDescriptors", 1, (r, at, n, to) =>
			{
				JsObject x;
				var keys = new Rows<Value>();
				int c;

				if (!r.ToObject(r.Argument(at, n, 0), out x) || !r.OwnKeysOf(x, keys, true, true) || !r.Reserve(1, out c))
					return false;

				r.Charge(PlainObject.Bytes);
				var made = new PlainObject(r.ObjectShape);
				r.Stack[c] = Value.Of(made);

				for (int next = 0; next < keys.Count; next++)
				{
					Value one = keys.Items[next];
					Value key = one;
					int place;
					Name name;
					Descriptor d;
					bool found;

					if (!r.KeyOf(ref key, true, out place, out name) || !r.FindOwn(x, place, name, out d, out found) || found && !r.CreateProperty(made, key, r.DescriptorValue(ref d)))
						return false;
				}

				return r.Work(8 * keys.Count) && r.Return(to, made);
			});
			Method(o, "hasOwn", 2, (r, at, n, to) =>
			{
				JsObject x;
				return r.ToObject(r.Argument(at, n, 0), out x) && r.HasOwn(x, r.Argument(at, n, 1), to);
			});

			// ---- frozen, sealed, closed ----

			Method(o, "preventExtensions", 1, (r, at, n, to) =>
			{
				Value v = r.Argument(at, n, 0);

				bool done = true;
				return (!v.HasProperties || r.PreventExtensions(r.ObjectOf(ref v), out done)) && (done || r.FailType(ProxyOf(r.ObjectOf(ref v)) != null ? "'preventExtensions' on proxy: trap returned falsish" : "Cannot prevent extensions of a typed array whose length can change")) && r.Return(to, v);
			});
			Method(o, "seal", 1, (r, at, n, to) =>
			{
				Value v = r.Argument(at, n, 0);

				if (r.m_HasProxy && ProxyOf(r.ObjectOf(ref v)) != null)
					return r.RestrictProxy(r.ObjectOf(ref v), false) && r.Return(to, v);

				if (v.HasProperties && !r.MayRestrict(r.ObjectOf(ref v), "seal"))
					return false;

				if (v.HasProperties)
					r.Restrict(r.ObjectOf(ref v), Flags.Enumerable | Flags.Writable);

				return r.Return(to, v);
			});
			Method(o, "freeze", 1, (r, at, n, to) =>
			{
				Value v = r.Argument(at, n, 0);

				if (r.m_HasProxy && ProxyOf(r.ObjectOf(ref v)) != null)
					return r.RestrictProxy(r.ObjectOf(ref v), true) && r.Return(to, v);

				if (v.HasProperties && !r.MayRestrict(r.ObjectOf(ref v), "freeze"))
					return false;

				if (v.HasProperties)
					r.Restrict(r.ObjectOf(ref v), Flags.Enumerable);

				return r.Return(to, v);
			});
			Method(o, "isExtensible", 1, (r, at, n, to) =>
			{
				Value v = r.Argument(at, n, 0);
				bool open = false;
				return (!v.HasProperties || r.IsExtensible(r.ObjectOf(ref v), out open)) && r.Return(to, open);
			});
			Method(o, "isSealed", 1, (r, at, n, to) =>
			{
				Value v = r.Argument(at, n, 0);
				bool yes = false;
				return r.m_HasProxy && ProxyOf(r.ObjectOf(ref v)) != null ? r.IsProxyRestricted(r.ObjectOf(ref v), false, out yes) && r.Return(to, yes)
					: r.Return(to, !v.HasProperties || r.IsRestricted(r.ObjectOf(ref v), false));
			});
			Method(o, "isFrozen", 1, (r, at, n, to) =>
			{
				Value v = r.Argument(at, n, 0);
				bool yes = false;
				return r.m_HasProxy && ProxyOf(r.ObjectOf(ref v)) != null ? r.IsProxyRestricted(r.ObjectOf(ref v), true, out yes) && r.Return(to, yes)
					: r.Return(to, !v.HasProperties || r.IsRestricted(r.ObjectOf(ref v), true));
			});
			Method(o, "is", 2, (r, at, n, to) =>
			{
				Value a = r.Argument(at, n, 0), b = r.Argument(at, n, 1);
				return r.Return(to, a.IsNumber ? SameValue(ref a, ref b) : r.AreSame(ref a, ref b));
			});

			SetupObjectProto();
		}

		void SetupObjectProto()
		{
			m_ObjectText = Method(ObjectProto, "toString", 0, (r, at, n, to) =>
			{
				Value v = r.Stack[at], inner = Unbox(v);
				JsObject x;
				int c;

				if (v.IsNullish)
					return r.Return(to, v.Is(Tag.Null) ? "[object Null]" : "[object Undefined]");

				string kind = v.IsArray ? "Array" : v.IsFunction ? "Function" : inner.IsText ? "String" : inner.IsNumber ? "Number" : inner.IsBoolean ? "Boolean" : "Object";

				bool isList;

				if (!r.IsList(v, out isList))
					return false;

				if (isList)
					kind = "Array";
				else if (v.IsObject)
				{
					x = (JsObject)v.Object;
					kind = x.Kind == ObjectKind.Error ? "Error" : x.Kind == ObjectKind.Arguments ? "Arguments" : x.Kind == ObjectKind.RegExp ? "RegExp" : x.Data is DateData ? "Date" : kind;
				}

				if (!r.Reserve(1, out c) || !r.Get(ref v, r.SymbolToStringTag, c))
					return false;

				return r.Return(to, "[object " + (r.Stack[c].IsText ? Rope.TextOf(r.Stack[c].Object) : kind) + "]");
			});
			Method(ObjectProto, "toLocaleString", 0, (r, at, n, to) =>
			{
				Value v = r.Stack[at];
				int c;

				if (!r.Reserve(1, out c) || !r.Get(ref v, r.NameToString, c))
					return false;

				return r.Stack[c].IsFunction ? r.CallWith((JsFunction)r.Stack[c].Object, v, 0, default(Value), to) : r.FailType("toString is not a function");
			});
			Method(ObjectProto, "valueOf", 0, (r, at, n, to) =>
			{
				JsObject x;
				return r.ToObject(r.Stack[at], out x) && r.Return(to, x);
			});
			Method(ObjectProto, "hasOwnProperty", 1, (r, at, n, to) =>
			{
				Value key = r.Argument(at, n, 0);
				int place;
				Name name;
				JsObject x;

				// The key is converted before this is looked at.
				Descriptor d;
				bool found;
				return r.KeyOf(ref key, r.m_HasProxy, out place, out name) && r.ToObject(r.Stack[at], out x) && r.FindOwn(x, place, name, out d, out found) && r.Return(to, found);
			});
			Method(ObjectProto, "isPrototypeOf", 1, (r, at, n, to) =>
			{
				Value v = r.Argument(at, n, 0);
				JsObject x, start = r.ObjectOf(ref v);
				bool found = false;

				if (start == null)
					return r.Return(to, false);

				if (!r.ToObject(r.Stack[at], out x))
					return false;

				JsObject p = start;

				while (!found && p != null)
				{
					if (!r.Work(1) || !r.PrototypeOf(p, out p))
						return false;

					found = p == x;
				}

				return r.Return(to, found);
			});
			Method(ObjectProto, "propertyIsEnumerable", 1, (r, at, n, to) =>
			{
				Value key = r.Argument(at, n, 0);
				int place;
				Name name;
				JsObject x;
				Descriptor d;
				bool found;
				return r.KeyOf(ref key, r.m_HasProxy, out place, out name) && r.ToObject(r.Stack[at], out x) && r.FindOwn(x, place, name, out d, out found)
					&& r.Return(to, found && (d.Flags & Flags.Enumerable) != 0);
			});
			Getter(ObjectProto, "__proto__", (r, at, n, to) =>
			{
				JsObject x;
				return r.ToObject(r.Stack[at], out x) && r.PrototypeOf(x, out x) && r.Return(to, ValueOf(x));
			}, (r, at, n, to) =>
			{
				Value v = r.Stack[at], proto = r.Argument(at, n, 0);

				if (v.IsNullish)
					return r.FailType("Object.prototype.__proto__ called on null or undefined");

				return (!v.HasProperties || !proto.Is(Tag.Null) && !proto.HasProperties || r.SetPrototype(r.ObjectOf(ref v), r.ObjectOf(ref proto))) && r.Return(to, Value.Undefined);
			});

			foreach (bool isGetter in new[] { true, false })
			{
				string kind = isGetter ? "Getter__" : "Setter__";
				bool wantsGetter = isGetter;
				Method(ObjectProto, "__define" + kind, 2, (r, at, n, to) =>
				{
					Value key = r.Argument(at, n, 0);
					JsObject x;
					JsFunction f;
					int place;
					Name name;
					bool done;

					if (!r.ToObject(r.Stack[at], out x))
						return false;

					if (!r.Argument(at, n, 1).IsFunction)
						return r.FailType("Object.prototype.__define" + kind + ": Expecting function");

					f = (JsFunction)r.Stack[at + 2].Object;

					if (!r.KeyOf(ref key, true, out place, out name))
						return false;

					var d = new Descriptor { Has = Parts.Enumerable | Parts.Configurable | (wantsGetter ? Parts.Getter : Parts.Setter), Flags = Flags.Enumerable | Flags.Configurable, Getter = f, Setter = f };
					return r.DefineOwn(x, place, name, ref d, true, out done) && r.Return(to, Value.Undefined);
				});
				Method(ObjectProto, "__lookup" + kind, 1, (r, at, n, to) =>
				{
					Value key = r.Argument(at, n, 0);
					JsObject x;
					int place;
					Name name;

					if (!r.ToObject(r.Stack[at], out x) || !r.KeyOf(ref key, false, out place, out name))
						return false;

					while (x != null)
					{
						Descriptor d;
						bool found;

						if (!r.FindOwn(x, place, name, out d, out found) || !found && !(r.Work(1) && r.PrototypeOf(x, out x)))
							return false;

						if (found)
							return r.Return(to, FunctionOrUndefined(wantsGetter ? d.Getter : d.Setter));
					}

					return r.Return(to, Value.Undefined);
				});
			}
		}

		static Value FunctionOrUndefined(JsFunction f) { return f != null ? Value.Of(f) : Value.Undefined; }

		Value KeyValue(Name name) { return name.Text != null ? Value.Of(name.Text) : Value.Of(Tag.Symbol, name); }

		bool HasOwn(JsObject o, int place, Name name)
		{
			Descriptor d;
			return GetOwn(o, place, name, out d);
		}

		bool HasOwn(JsObject o, Value key, int to)
		{
			int place;
			Name name;
			Descriptor d;
			bool found;
			return KeyOf(ref key, m_HasProxy, out place, out name) && FindOwn(o, place, name, out d, out found) && Return(to, found);
		}

		// CreateDataProperty: o[key] = value on the object itself, whatever its prototypes have.
		bool CreateProperty(JsObject o, Value key, Value value)
		{
			int place;
			Name name;
			bool done;

			if (!KeyOf(ref key, true, out place, out name))
				return false;

			// The common case, without a descriptor.
			if (place < 0 && !o.IsClosed && o.Kind == ObjectKind.Plain && o.Shape.Find(name) < 0 && !(m_HasProxy && ProxyOf(o) != null))
			{
				AddProperty(o, name, Flags.All, value);
				return true;
			}

			var d = new Descriptor { Has = Parts.Value | Parts.Writable | Parts.Enumerable | Parts.Configurable, Flags = Flags.All, Value = value };
			return DefineOwn(o, place, name, ref d, true, out done);
		}

		// Object.keys, values and entries.
		// Entries of an object that has nothing but names with values: no script can run meanwhile.
		bool RecordEntries(JsObject o, bool wantsKeys, bool wantsValues, int to)
		{
			int count = 0, each = wantsKeys && wantsValues ? JsArray.Bytes + 32 + 16 : 16;

			for (int k = 0; k < o.Shape.Count; k++)
				if (o.Shape.KeyOf(k).Text != null && (o.Shape.FlagsOf(k) & Flags.Enumerable) != 0)
					count++;

			if (!Room(JsArray.Bytes + (long)each * count) || !Work(count))
				return false;

			var items = new Value[count];

			for (int k = 0, at = 0; at < count; k++)
			{
				string text = o.Shape.KeyOf(k).Text;

				if (text == null || (o.Shape.FlagsOf(k) & Flags.Enumerable) == 0)
					continue;

				if (!wantsValues)
					items[at++].SetObject(Tag.String, text);
				else if (!wantsKeys)
					items[at++].Set(ref o.Slot(k));
				else
				{
					var pair = new Value[2];
					pair[0].SetObject(Tag.String, text);
					pair[1].Set(ref o.Slot(k));
					items[at++].SetObject(Tag.Array, MakeArray(pair, 2));
				}
			}

			return Return(to, MakeArray(items, count));
		}

		bool Entries(Value v, bool wantsKeys, bool wantsValues, int to)
		{
			JsObject o;
			int c;
			var keys = new Rows<Value>();

			if (!ToObject(v, out o) || !Reserve(2, out c))
				return false;

			Stack[c] = Value.Of(o);

			if (!m_Names.HasFar && IsRecord(o))
				return RecordEntries(o, wantsKeys, wantsValues, to);

			// A proxy is asked for the descriptor of a key just before its value.
			bool isProxy = wantsValues && m_HasProxy && ProxyOf(o) != null;

			if (!(isProxy ? OwnKeysOf(o, keys, true, false) : OwnKeys(o, keys, null)) || !Room(JsArray.Bytes + 16L * keys.Count))
				return false;

			if (!wantsValues)
				return Return(to, MakeArray(keys.ToArray(), keys.Count));

			JsArray list = MakeArray(new Value[keys.Count], 0);
			Value self = Stack[c];
			Stack[c + 1] = Value.Of(list);

			for (int next = 0; next < keys.Count; next++)
			{
				Value one = keys.Items[next];
				Value key = one, item;
				int place, own;
				Name name;
				Descriptor d;

				// A getter before it can have taken it away.
				if (!KeyOf(ref key, false, out place, out name))
					return false;

				if (isProxy)
				{
					bool found;

					if (!FindOwn(o, place, name, out d, out found))
						return false;

					if (!found || (d.Flags & Flags.Enumerable) == 0)
						continue;

					if (!Spare(1, out own) || !GetKey(o, place, name, self, own))
						return false;

					d = new Descriptor { Value = Stack[own], Flags = Flags.All };
				}
				else if (!GetOwn(o, place, name, out d) || (d.Flags & Flags.Enumerable) == 0)
					continue;

				item = d.Value;

				if (d.Getter != null)
				{
					if (!Spare(1, out own) || !CallWith(d.Getter, self, 0, default(Value), own))
						return false;

					item = Stack[own];
				}

				if (wantsKeys)
				{
					Charge(JsArray.Bytes + 32);
					item = Value.Of(MakeArray(new[] { key, item }, 2));
				}

				if (!SetItem(list, list.Length, ref item))
					return false;
			}

			return Work(4 * keys.Count) && Return(to, list);
		}

		bool OwnKeyList(Value v, bool texts, bool symbols, int to)
		{
			JsObject o;
			var keys = new Rows<Value>();
			return ToObject(v, out o) && OwnKeysOf(o, keys, texts, symbols) && Room(JsArray.Bytes + 16L * keys.Count) && Return(to, MakeArray(keys.ToArray(), keys.Count));
		}

		// target[key] = from[key] for all own enumerable ones.
		bool Assign(Value target, Value from)
		{
			JsObject o;
			var keys = new Rows<Value>();

			if (from.IsNullish)
				return true;

			if (!ToObject(from, out o) || !OwnKeysOf(o, keys, true, true))
				return false;

			Value self = Value.Of(o);

			for (int next = 0; next < keys.Count; next++)
			{
				Value key = keys.Items[next];
				Value one = key;
				int place, own;
				Name name;
				Descriptor d;

				if (!KeyOf(ref one, true, out place, out name))
					return false;

				bool found;

				if (!FindOwn(o, place, name, out d, out found))
					return false;

				if (!found || (d.Flags & Flags.Enumerable) == 0)
					continue;

				if (m_HasProxy && ProxyOf(o) != null)
				{
					if (!Spare(1, out own) || !GetKey(o, place, name, self, own))
						return false;

					d.Value = Stack[own];
				}
				else if (d.Getter != null)
				{
					if (!Spare(1, out own) || !CallWith(d.Getter, self, 0, default(Value), own))
						return false;

					d.Value = Stack[own];
				}

				if (!PutKey(target, one, d.Value))
					return false;
			}

			return Work(4 * keys.Count);
		}

		// ---- descriptors as objects ----

		Value DescriptorValue(ref Descriptor d)
		{
			Charge(PlainObject.Bytes);
			var o = new PlainObject(d.IsAccessor ? m_AccessorDescriptorShape : m_DataDescriptorShape);
			o.Make(4);
			o.Slot(0) = d.IsAccessor ? FunctionOrUndefined(d.Getter) : d.Value;
			o.Slot(1) = d.IsAccessor ? FunctionOrUndefined(d.Setter) : Value.Of((d.Flags & Flags.Writable) != 0);
			o.Slot(2).SetBoolean((d.Flags & Flags.Enumerable) != 0);
			o.Slot(3).SetBoolean((d.Flags & Flags.Configurable) != 0);
			return Value.Of(o);
		}

		bool ReadDescriptor(Value from, out Descriptor d)
		{
			d = default(Descriptor);
			int at;

			if (!from.HasProperties)
				return FailType("Property description must be an object: " + TextOf(from));

			if (!Spare(1, out at))
				return false;

			for (int k = 0; k < 6; k++)
			{
				Name name = k == 0 ? NameEnumerable : k == 1 ? NameConfigurable : k == 2 ? NameValue : k == 3 ? NameWritable : k == 4 ? NameGet : NameSet;
				bool has;

				if (!HasKey(ObjectOf(ref from), -1, name, out has))
					return false;

				if (!has)
					continue;

				if (!Get(ref from, name, at))
					return false;

				Value v = Stack[at];

				if (k == 2)
				{
					d.Has |= Parts.Value;
					d.Value = v;
				}
				else if (k < 4)
				{
					Flags flag = k == 0 ? Flags.Enumerable : k == 1 ? Flags.Configurable : Flags.Writable;
					d.Has |= (Parts)flag;

					if (v.Truthy)
						d.Flags |= flag;
				}
				else
				{
					if (!v.IsFunction && !v.IsUndefined)
						return FailType((k == 4 ? "Getter" : "Setter") + " must be a function: " + TextOf(v));

					d.Has |= k == 4 ? Parts.Getter : Parts.Setter;

					if (k == 4)
						d.Getter = v.Object as JsFunction;
					else
						d.Setter = v.Object as JsFunction;
				}
			}

			if (d.IsAccessor && (d.Has & (Parts.Value | Parts.Writable)) != 0)
				return FailType("Invalid property descriptor. Cannot both specify accessors and a value or writable attribute, #<Object>");

			return true;
		}

		bool DefineProperties(JsObject o, Value from)
		{
			JsObject x;
			var keys = new Rows<Value>();
			var all = new Rows<KeyValuePair<Value, Descriptor>>();
			int c;

			if (!ToObject(from, out x) || !Reserve(2, out c) || !OwnKeysOf(x, keys, true, true))
				return false;

			// The values stand in a register too, where the meter of the memory sees them: a getter can have made each.
			JsArray held = MakeArray(JsObject.None, 0);
			Stack[c + 1].SetObject(Tag.Array, held);
			Value self = Value.Of(x);
			int place;
			Name name;

			// All are read before the first is defined.
			for (int next = 0; next < keys.Count; next++)
			{
				Value one = keys.Items[next];
				Value key = one;
				Descriptor d;

				if (!KeyOf(ref key, true, out place, out name))
					return false;

				bool found;

				if (!FindOwn(x, place, name, out d, out found))
					return false;

				if (!found || (d.Flags & Flags.Enumerable) == 0)
					continue;

				if (!ReadElement(ref self, ref key, c) || !ReadDescriptor(Stack[c], out d) || !SetItem(held, held.Length, ref d.Value))
					return false;

				all.Add(new KeyValuePair<Value, Descriptor>(key, d));
			}

			for (int next = 0; next < all.Count; next++)
			{
				KeyValuePair<Value, Descriptor> one = all.Items[next];
				Value key = one.Key;
				Descriptor d = one.Value;
				bool done;

				if (!KeyOf(ref key, true, out place, out name) || !DefineOwn(o, place, name, ref d, true, out done))
					return false;
			}

			return Work(8 * all.Count);
		}
	}
}
