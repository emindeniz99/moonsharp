#if !JSENGINE_NO_PROXY // a tick of a Unity game: LeftOut.cs
using System;
using System.Collections.Generic;

namespace JsEngine
{
	// The Data of a proxy, and for one of a function the target of its Native too. The object itself has a shape of its own without names or a prototype. So the caches
	// remember nothing of it, a search along the prototypes ends there, and only then somebody asks whether the last one was a proxy.
	sealed class ProxyTarget : IHeld
	{
		public JsObject Target, Handler; // null in the one that an object has after revoke()

		public bool Call(Runtime r, int at, int count, int to) { return r.CallProxy(this, at, count, to); }

		public void Visit(MemoryMeter meter)
		{
			meter.Count(80);
			meter.Add(Target);
			meter.Add(Handler);
		}
	}

	sealed partial class Runtime
	{
		bool m_HasProxy; // there has been one

		void SetupProxy()
		{
			JsFunction constructor = Method(Global, "Proxy", 2, (r, at, n, to) =>
				r.NewTarget == null ? r.FailType("Constructor Proxy requires 'new'") : r.MakeProxy(r.Argument(at, n, 0), r.Argument(at, n, 1), to));
			constructor.Constructs = true;
			Method(PropertiesOf(constructor), "revocable", 2, (r, at, n, to) =>
			{
				int c;

				if (!r.Reserve(1, out c) || !r.MakeProxy(r.Argument(at, n, 0), r.Argument(at, n, 1), c))
					return false;

				Value made = r.Stack[c];
				ProxyTarget p = ProxyOf(r.ObjectOf(ref made));
				var o = new PlainObject(r.ObjectShape);
				r.Charge(PlainObject.Bytes + JsFunction.Bytes);
				r.Define(o, r.NameOf("proxy", true), Flags.All, r.Stack[c]);
				r.Define(o, r.NameOf("revoke", true), Flags.All, Value.Of(new JsFunction
				{
					Name = "",
					Native = (x, a, m, t) =>
					{
						// Another one: a trap that is asked for right now goes on with what the proxy had.
						if (p != null)
						{
							JsObject proxy = x.ObjectOf(ref made);
							var none = new ProxyTarget();
							proxy.Data = none;

							if (proxy is JsFunction)
								((JsFunction)proxy).Native = none.Call;

							p = null;
							made = Value.Undefined;
						}

						return x.Return(t, Value.Undefined);
					}
				}));
				return r.Return(to, o);
			});
		}

		bool MakeProxy(Value target, Value handler, int to)
		{
			if (!target.HasProperties || !handler.HasProperties)
				return FailType("Cannot create proxy with a non-object as target or handler");

			if (!Room(PlainObject.Bytes + 2 * Shape.Bytes + 80))
				return false;

			m_HasProxy = true;
			var p = new ProxyTarget { Target = ObjectOf(ref target), Handler = ObjectOf(ref handler) };
			Shape shape = new Shape((JsObject)null).Copy();
			return Return(to, target.IsFunction ? Value.Of(new JsFunction { Data = p, Shape = shape, Native = p.Call, Constructs = ((JsFunction)target.Object).IsConstructor, Name = "" })
				: Value.Of(new PlainObject(shape) { Data = p }));
		}

		static ProxyTarget ProxyOf(JsObject o) { return o != null ? o.Data as ProxyTarget : null; }

		// Whether a search along the prototypes that finds nothing ends at a proxy.
		bool EndsAtProxy(JsObject o)
		{
			if (!m_HasProxy)
				return false;

			while (o.Shape.Proto != null)
				o = Above(o);

			return ProxyOf(o) != null;
		}

		// ---- traps ----

		// Proxies of proxies nest C# calls. Each way in counts one and Leave takes it back.
		bool Trap(ProxyTarget p, string what, out JsFunction trap)
		{
			int own;
			trap = null;

			if (p.Handler == null)
				return FailType("Cannot perform '" + what + "' on a proxy that has been revoked");

			if (IsTooDeep)
				return Fail("RangeError", "Maximum call stack size exceeded");

			Value handler = ValueOf(p.Handler);

			if (!Work(4) || !Spare(1, out own))
				return false;

			// The handler can be a proxy too.
			m_NativeDepth++;

			if (!Deeper(Get(ref handler, NameOf(what, true), own)))
				return false;

			if (Stack[own].IsNullish)
				return true;

			if (!Stack[own].IsFunction)
				return FailType(TextOf(Stack[own]) + " returned for property '" + what + "' of object '#<Object>' is not a function");

			trap = (JsFunction)Stack[own].Object;
			return true;
		}

		bool CallTrap(ProxyTarget p, JsFunction trap, out Value result, int count, Value a, Value b = default(Value), Value c = default(Value), Value d = default(Value))
		{
			int at, before;
			result = Value.Undefined;

			if (!Hold(6, out at, out before))
				return false;

			Stack[at] = ValueOf(p.Handler);
			Stack[at + 1] = a;
			Stack[at + 2] = b;
			Stack[at + 3] = c;
			Stack[at + 4] = d;
			bool ok = Call(trap, at, count, at);
			result = Stack[at];
			m_NativeTop = before;
			return ok;
		}

		bool Deeper(bool ok)
		{
			m_NativeDepth--;
			return ok;
		}

		Value KeyArgument(int at, Name name) { return at >= 0 ? Value.Of(NumberText(at)) : KeyValue(name); }

		bool Wrong(string trap, int at, Name name, string why) { return FailType("'" + trap + "' on proxy: " + why + " for property '" + KeyText(at, name) + "'"); }

		// start[key], where a getter gets the receiver.
		bool GetKey(JsObject start, int at, Name name, Value receiver, int to)
		{
			for (JsObject o = start; o != null; o = Above(o))
			{
				Descriptor d;

				if (ProxyOf(o) != null)
					return ProxyGet(ProxyOf(o), at, name, receiver, to);

				if (GetOwn(o, at, name, out d))
					return d.Getter != null ? CallWith(d.Getter, receiver, 0, default(Value), to) : Return(to, d.Value);

				if (o.Kind == ObjectKind.View && (at >= 0 || IsNumeral(name)))
					break;
			}

			return Return(to, Value.Undefined);
		}

		bool ProxyGet(ProxyTarget p, int at, Name name, Value receiver, int to)
		{
			JsFunction trap;
			Value v;
			Descriptor d;
			bool found;

			if (!Trap(p, "get", out trap))
				return false;

			JsObject target = p.Target;
			m_NativeDepth++;

			if (trap == null)
				return Deeper(GetKey(target, at, name, receiver, to));

			if (!Deeper(CallTrap(p, trap, out v, 3, ValueOf(target), KeyArgument(at, name), receiver)) || !FindOwn(target, at, name, out d, out found))
				return false;

			if (found && (d.Flags & Flags.Configurable) == 0 && (d.IsAccessor ? d.Getter == null && !v.IsUndefined : (d.Flags & Flags.Writable) == 0 && !SameValue(ref v, ref d.Value)))
				return Wrong("get", at, name, "the target has another value that cannot change");

			return Return(to, v);
		}

		bool ProxySet(ProxyTarget p, int at, Name name, Value value, Value receiver, out bool done)
		{
			JsFunction trap;
			Value v;
			Descriptor d;
			bool found;
			done = false;

			if (!Trap(p, "set", out trap))
				return false;

			JsObject target = p.Target;
			m_NativeDepth++;

			if (trap == null)
				return Deeper(SetWithReceiver(target, at, name, value, receiver, out done));

			if (!Deeper(CallTrap(p, trap, out v, 4, ValueOf(target), KeyArgument(at, name), value, receiver)))
				return false;

			done = v.Truthy;

			if (!done)
				return true;

			if (!FindOwn(target, at, name, out d, out found))
				return false;

			return !found || (d.Flags & Flags.Configurable) != 0 || (d.IsAccessor ? d.Setter != null : (d.Flags & Flags.Writable) != 0 || SameValue(ref value, ref d.Value))
				|| Wrong("set", at, name, "the target has a value that cannot change");
		}

		// A write to a proxy or to an object that has one among its prototypes.
		bool PutThrough(JsObject start, int at, Name name, Value value, Value receiver)
		{
			bool done;
			return SetWithReceiver(start, at, name, value, receiver, out done) && (done || Refuse("'set' on proxy: trap returned falsish for property '" + KeyText(at, name) + "'"));
		}

		// Whether the global object or its prototypes have a name.
		bool HasGlobal(Name name, out bool found)
		{
			if (m_HasProxy)
				return HasKey(Global, -1, name, out found);

			found = false;

			for (JsObject o = Global; o != null && !found; o = Above(o))
				found = o.Shape.Find(name) >= 0;

			return true;
		}

		internal bool HasKey(JsObject start, int at, Name name, out bool found)
		{
			found = false;

			for (JsObject o = start; o != null && !found; o = Above(o))
			{
				Descriptor d;

				if (ProxyOf(o) != null)
					return ProxyHas(ProxyOf(o), at, name, out found);

				found = GetOwn(o, at, name, out d);
			}

			return true;
		}

		bool ProxyHas(ProxyTarget p, int at, Name name, out bool found)
		{
			JsFunction trap;
			Value v;
			Descriptor d;
			bool own, open;
			found = false;

			if (!Trap(p, "has", out trap))
				return false;

			JsObject target = p.Target;
			m_NativeDepth++;

			if (trap == null)
				return Deeper(HasKey(target, at, name, out found));

			if (!Deeper(CallTrap(p, trap, out v, 2, ValueOf(target), KeyArgument(at, name))))
				return false;

			found = v.Truthy;

			if (found)
				return true;

			return FindOwn(target, at, name, out d, out own) && (!own || IsExtensible(target, out open) && ((d.Flags & Flags.Configurable) != 0 && open || Wrong("has", at, name, "trap returned falsish")));
		}

		bool DeleteKey(JsObject o, int at, Name name, out bool done)
		{
			Descriptor d;
			int own;
			done = false;

			if (ProxyOf(o) != null)
				return ProxyDelete(ProxyOf(o), at, name, out done);

			if (GetOwn(o, at, name, out d) && (d.Flags & Flags.Configurable) == 0)
				return true;

			done = true;
			Value self = ValueOf(o), key = KeyArgument(at, name);
			return Spare(1, out own) && DeleteElement(ref self, ref key, own);
		}

		bool ProxyDelete(ProxyTarget p, int at, Name name, out bool done)
		{
			JsFunction trap;
			Value v;
			Descriptor d;
			bool found, open;
			done = false;

			if (!Trap(p, "deleteProperty", out trap))
				return false;

			JsObject target = p.Target;
			m_NativeDepth++;

			if (trap == null)
				return Deeper(DeleteKey(target, at, name, out done));

			if (!Deeper(CallTrap(p, trap, out v, 2, ValueOf(target), KeyArgument(at, name))))
				return false;

			done = v.Truthy;

			if (!done)
				return true;

			return FindOwn(target, at, name, out d, out found) && (!found || IsExtensible(target, out open) && ((d.Flags & Flags.Configurable) != 0 && open || Wrong("deleteProperty", at, name, "trap returned truish")));
		}

		// GetOwn for everything; false is an error.
		internal bool FindOwn(JsObject o, int at, Name name, out Descriptor d, out bool found)
		{
			ProxyTarget p = m_HasProxy ? ProxyOf(o) : null;
			JsFunction trap;
			Value v;
			Descriptor old;
			bool there, open;

			if (p == null)
			{
				found = GetOwn(o, at, name, out d);
				return !found || !(o.Data is NamespaceCells) || IsThere((NamespaceCells)o.Data, name);
			}

			d = default(Descriptor);
			found = false;

			if (!Trap(p, "getOwnPropertyDescriptor", out trap))
				return false;

			JsObject target = p.Target;
			m_NativeDepth++;

			if (trap == null)
				return Deeper(FindOwn(target, at, name, out d, out found));

			if (!Deeper(CallTrap(p, trap, out v, 2, ValueOf(target), KeyArgument(at, name))))
				return false;

			if (!v.IsUndefined && !v.HasProperties)
				return Wrong("getOwnPropertyDescriptor", at, name, "trap returned neither object nor undefined");

			if (!FindOwn(target, at, name, out old, out there))
				return false;

			if (v.IsUndefined && !there)
				return true;

			if (!IsExtensible(target, out open))
				return false;

			if (v.IsUndefined)
				return (old.Flags & Flags.Configurable) != 0 && open || Wrong("getOwnPropertyDescriptor", at, name, "trap returned undefined");

			if (!ReadDescriptor(v, out d))
				return false;

			if (!IsCompatible(ref d, there, ref old, open) || (d.Flags & Flags.Configurable) == 0 && (!there || (old.Flags & Flags.Configurable) != 0 || !d.IsAccessor && (d.Flags & Flags.Writable) == 0 && (old.Flags & Flags.Writable) != 0))
				return Wrong("getOwnPropertyDescriptor", at, name, "trap returned a descriptor that does not fit the target");

			if ((d.Has & Parts.Value) == 0)
				d.Value = Value.Undefined;

			d.Has = Parts.Enumerable | Parts.Configurable | (d.IsAccessor ? Parts.Getter | Parts.Setter : Parts.Value | Parts.Writable);
			return found = true;
		}

		// What DefineOwn would say of d on a property like old.
		static bool IsCompatible(ref Descriptor d, bool exists, ref Descriptor old, bool isOpen)
		{
			if (!exists)
				return isOpen;

			if ((old.Flags & Flags.Configurable) != 0)
				return true;

			Parts given = d.Has & (Parts)Flags.All;

			if ((given & (Parts)d.Flags & Parts.Configurable) != 0 || (given & Parts.Enumerable) != 0 && ((old.Flags ^ d.Flags) & Flags.Enumerable) != 0)
				return false;

			if (d.IsAccessor)
				return old.IsAccessor && ((d.Has & Parts.Getter) == 0 || d.Getter == old.Getter) && ((d.Has & Parts.Setter) == 0 || d.Setter == old.Setter);

			if ((d.Has & (Parts.Value | Parts.Writable)) == 0)
				return true;

			return !old.IsAccessor && ((old.Flags & Flags.Writable) != 0 || (given & (Parts)d.Flags & Parts.Writable) == 0 && ((d.Has & Parts.Value) == 0 || SameValue(ref d.Value, ref old.Value)));
		}

		bool ProxyDefine(ProxyTarget p, int at, Name name, ref Descriptor d, bool mustDo, out bool done)
		{
			JsFunction trap;
			Value v;
			Descriptor old;
			bool there, open;
			done = false;

			if (!Trap(p, "defineProperty", out trap))
				return false;

			JsObject target = p.Target;
			m_NativeDepth++;

			if (trap == null)
				return Deeper(DefineOwn(target, at, name, ref d, mustDo, out done));

			if (!Deeper(CallTrap(p, trap, out v, 3, ValueOf(target), KeyArgument(at, name), GivenParts(ref d))))
				return false;

			done = v.Truthy;

			if (!done)
				return !mustDo || Wrong("defineProperty", at, name, "trap returned falsish");

			if (!FindOwn(target, at, name, out old, out there) || !IsExtensible(target, out open))
				return false;

			bool isFixed = (d.Has & Parts.Configurable) != 0 && (d.Flags & Flags.Configurable) == 0;
			bool isWrong = !IsCompatible(ref d, there, ref old, open) || isFixed && (!there || (old.Flags & Flags.Configurable) != 0)
				|| there && !old.IsAccessor && (old.Flags & (Flags.Configurable | Flags.Writable)) == Flags.Writable && (d.Has & Parts.Writable) != 0 && (d.Flags & Flags.Writable) == 0;
			return !isWrong || Wrong("defineProperty", at, name, "trap returned truish");
		}

		// The object of a descriptor with only what it says.
		Value GivenParts(ref Descriptor d)
		{
			var o = new PlainObject(ObjectShape);
			Charge(PlainObject.Bytes);

			if ((d.Has & Parts.Value) != 0)
				Define(o, NameValue, Flags.All, d.Value);

			if ((d.Has & Parts.Writable) != 0)
				Define(o, NameWritable, Flags.All, Value.Of((d.Flags & Flags.Writable) != 0));

			if ((d.Has & Parts.Getter) != 0)
				Define(o, NameGet, Flags.All, FunctionOrUndefined(d.Getter));

			if ((d.Has & Parts.Setter) != 0)
				Define(o, NameSet, Flags.All, FunctionOrUndefined(d.Setter));

			if ((d.Has & Parts.Enumerable) != 0)
				Define(o, NameEnumerable, Flags.All, Value.Of((d.Flags & Flags.Enumerable) != 0));

			if ((d.Has & Parts.Configurable) != 0)
				Define(o, NameConfigurable, Flags.All, Value.Of((d.Flags & Flags.Configurable) != 0));

			return Value.Of(o);
		}

		bool ProxyKeys(ProxyTarget p, Rows<Value> keys)
		{
			long held = m_HeldBytes;
			bool ok = AskForKeys(p, keys);
			m_HeldBytes = held;
			return ok;
		}

		bool AskForKeys(ProxyTarget p, Rows<Value> keys)
		{
			JsFunction trap;
			Value v;
			double length;
			int own;
			bool open;

			if (!Trap(p, "ownKeys", out trap))
				return false;

			JsObject target = p.Target;
			m_NativeDepth++;

			if (trap == null)
				return Deeper(OwnKeysOf(target, keys, true, true));

			if (!Deeper(CallTrap(p, trap, out v, 1, ValueOf(target))))
				return false;

			if (!v.HasProperties)
				return FailType("CreateListFromArrayLike called on non-object");

			if (!Spare(1, out own) || !Get(ref v, NameLength, own) || !ToNumber(ref Stack[own], out length))
				return false;

			var seen = new HashSet<object>();

			for (int k = 0; k < length; k++)
			{
				Value key = Value.Of((double)k);

				if (!Work(4) || !Room(64) || !ReadElement(ref v, ref key, own))
					return false;

				key = Stack[own];

				if (!key.IsText && !key.Is(Tag.Symbol))
					return FailType(TextOf(key) + " is not a valid property name");

				if (key.IsText)
				{
					key = Value.Of(Rope.TextOf(key.Object));

					if (!HoldText((string)key.Object))
						return false;
				}

				if (!seen.Add(key.Object))
					return FailType("'ownKeys' on proxy: trap returned duplicate entries");

				keys.Add(key);
			}

			var needed = new Rows<Value>();

			if (!IsExtensible(target, out open) || !OwnKeysOf(target, needed, true, true))
				return false;

			int count = 0;

			for (int k = 0; k < needed.Count; k++)
			{
				Value key = needed.Items[k];
				int at;
				Name name;
				Descriptor d;
				bool found;

				if (!KeyOf(ref key, true, out at, out name) || !FindOwn(target, at, name, out d, out found))
					return false;

				if (seen.Contains(key.IsText ? Rope.TextOf(key.Object) : key.Object))
					count++;
				else if (found && (!open || (d.Flags & Flags.Configurable) == 0))
					return FailType("'ownKeys' on proxy: trap result did not include '" + KeyText(at, name) + "'");
			}

			return open || count == seen.Count || FailType("'ownKeys' on proxy: trap returned extra keys but proxy target is non-extensible");
		}

		// ---- the object as a whole ----

		internal bool PrototypeOf(JsObject o, out JsObject proto)
		{
			ProxyTarget p = m_HasProxy ? ProxyOf(o) : null;
			JsFunction trap;
			Value v;
			bool open;
			proto = o.Shape.Proto;

			if (p == null)
				return true;

			if (!Trap(p, "getPrototypeOf", out trap))
				return false;

			JsObject target = p.Target, real;
			m_NativeDepth++;

			if (trap == null)
				return Deeper(PrototypeOf(target, out proto));

			if (!Deeper(CallTrap(p, trap, out v, 1, ValueOf(target))))
				return false;

			if (!v.HasProperties && !v.Is(Tag.Null))
				return FailType("'getPrototypeOf' on proxy: trap returned neither object nor null");

			proto = ObjectOf(ref v);
			return IsExtensible(target, out open) && (open || PrototypeOf(target, out real) && (real == proto || FailType("'getPrototypeOf' on proxy: proxy target is non-extensible but the trap did not return its actual prototype")));
		}

		// Object.setPrototypeOf without an error when the object does not want it.
		bool ChangePrototype(JsObject o, JsObject proto, out bool done)
		{
			ProxyTarget p = ProxyOf(o);
			JsFunction trap;
			Value v;
			bool open;
			done = false;

			if (p == null)
			{
				done = CanHavePrototype(o, proto);
				return !done || SetPrototype(o, proto);
			}

			if (!Trap(p, "setPrototypeOf", out trap))
				return false;

			JsObject target = p.Target, real;
			m_NativeDepth++;

			if (trap == null)
				return Deeper(ChangePrototype(target, proto, out done));

			if (!Deeper(CallTrap(p, trap, out v, 2, ValueOf(target), ValueOf(proto))))
				return false;

			done = v.Truthy;
			return !done || IsExtensible(target, out open) && (open || PrototypeOf(target, out real) && (real == proto || FailType("'setPrototypeOf' on proxy: trap returned truish for a target that is not extensible")));
		}

		bool IsExtensible(JsObject o, out bool open)
		{
			ProxyTarget p = m_HasProxy ? ProxyOf(o) : null;
			JsFunction trap;
			Value v;
			open = !o.IsClosed;

			if (p == null)
				return true;

			if (!Trap(p, "isExtensible", out trap))
				return false;

			JsObject target = p.Target;
			m_NativeDepth++;

			if (trap == null)
				return Deeper(IsExtensible(target, out open));

			return Deeper(CallTrap(p, trap, out v, 1, ValueOf(target)) && IsExtensible(target, out open)) && (open == v.Truthy || FailType("'isExtensible' on proxy: trap result does not reflect extensibility of proxy target"));
		}

		bool PreventExtensions(JsObject o, out bool done)
		{
			ProxyTarget p = ProxyOf(o);
			JsFunction trap;
			Value v;
			bool open;
			done = true;

			if (p == null)
			{
				// Elements that can come later are new properties.
				if (done = !HasLooseLength(o))
					Close(o);

				return true;
			}

			if (!Trap(p, "preventExtensions", out trap))
				return false;

			JsObject target = p.Target;
			m_NativeDepth++;

			if (trap == null)
				return Deeper(PreventExtensions(target, out done));

			if (!Deeper(CallTrap(p, trap, out v, 1, ValueOf(target))))
				return false;

			done = v.Truthy;
			return !done || IsExtensible(target, out open) && (!open || FailType("'preventExtensions' on proxy: trap returned truish but the proxy target is extensible"));
		}

		// Object.freeze and Object.seal of a proxy.
		bool RestrictProxy(JsObject o, bool frozen)
		{
			var keys = new Rows<Value>();
			bool done;

			if (!PreventExtensions(o, out done))
				return false;

			if (!done)
				return FailType("'preventExtensions' on proxy: trap returned falsish");

			if (!OwnKeysOf(o, keys, true, true))
				return false;

			for (int k = 0; k < keys.Count; k++)
			{
				int at;
				Name name;
				Descriptor old, d = new Descriptor { Has = Parts.Configurable };
				bool found;

				if (!KeyOf(ref keys.Items[k], true, out at, out name))
					return false;

				if (frozen)
				{
					if (!FindOwn(o, at, name, out old, out found))
						return false;

					if (!found)
						continue;

					if (!old.IsAccessor)
						d.Has |= Parts.Writable;
				}

				if (!DefineOwn(o, at, name, ref d, true, out done))
					return false;
			}

			return true;
		}

		bool IsProxyRestricted(JsObject o, bool frozen, out bool yes)
		{
			var keys = new Rows<Value>();
			bool open;
			yes = false;

			if (!IsExtensible(o, out open))
				return false;

			if (open)
				return true;

			if (!OwnKeysOf(o, keys, true, true))
				return false;

			for (int k = 0; k < keys.Count; k++)
			{
				int at;
				Name name;
				Descriptor d;
				bool found;

				if (!KeyOf(ref keys.Items[k], true, out at, out name) || !FindOwn(o, at, name, out d, out found))
					return false;

				if (found && ((d.Flags & Flags.Configurable) != 0 || frozen && !d.IsAccessor && (d.Flags & Flags.Writable) != 0))
					return true;
			}

			return yes = true;
		}

		// Array.isArray: a proxy of an array is one.
		bool IsList(Value v, out bool yes)
		{
			yes = v.IsArray;

			if (yes || !m_HasProxy || !v.HasProperties)
				return true;

			JsObject o = (JsObject)v.Object;

			for (ProxyTarget p; (p = ProxyOf(o)) != null; o = p.Target, m_Countdown--)
				if (p.Target == null)
					return FailType("Cannot perform 'IsArray' on a proxy that has been revoked");

			yes = o.Kind == ObjectKind.Array;
			return true;
		}

		public bool CallProxy(ProxyTarget p, int at, int n, int to)
		{
			JsFunction target = NewTarget, trap;
			Value v;
			int c;

			if (!Trap(p, target == null ? "apply" : "construct", out trap))
				return false;

			var f = (JsFunction)p.Target;

			if (trap == null)
			{
				if (!Reserve(1 + n, out c))
					return false;

				Array.Copy(Stack, at, Stack, c, n + 1);
				return target == null ? Call(f, c, n, to) : Construct(f, c, n, target, to);
			}

			if (!Room(JsArray.Bytes + 16 * n))
				return false;

			Value list = Value.Of(ArrayOf(at + 1, n));

			if (!CallTrap(p, trap, out v, 3, Value.Of(f), target == null ? Stack[at] : list, target == null ? list : Value.Of(target)))
				return false;

			return target != null && !v.HasProperties ? FailType("proxy [[Construct]] must return an object") : Return(to, v);
		}
	}
}
#else // left out
namespace JsEngine
{
	sealed class ProxyTarget
	{
		public readonly JsObject Target = null, Handler = null;
	}

	// No object is a proxy: what is left is what each does with any other object.
	sealed partial class Runtime
	{
		bool m_HasProxy { get { return false; } }
		void SetupProxy() { }
		static ProxyTarget ProxyOf(JsObject o) { return null; }
		bool EndsAtProxy(JsObject o) { return false; }
		bool PutThrough(JsObject start, int at, Name name, Value value, Value receiver) { throw LeftOut.Never(); }
		bool ProxySet(ProxyTarget p, int at, Name name, Value value, Value receiver, out bool done) { throw LeftOut.Never(); }
		bool ProxyDefine(ProxyTarget p, int at, Name name, ref Descriptor d, bool mustDo, out bool done) { throw LeftOut.Never(); }
		bool ProxyKeys(ProxyTarget p, Rows<Value> keys) { throw LeftOut.Never(); }
		bool RestrictProxy(JsObject o, bool frozen) { throw LeftOut.Never(); }
		bool IsProxyRestricted(JsObject o, bool frozen, out bool yes) { throw LeftOut.Never(); }

		bool GetKey(JsObject start, int at, Name name, Value receiver, int to)
		{
			Descriptor d;

			for (JsObject o = start; o != null; o = Above(o))
				if (GetOwn(o, at, name, out d))
					return d.Getter != null ? CallWith(d.Getter, receiver, 0, default(Value), to) : Return(to, d.Value);

			return Return(to, Value.Undefined);
		}

		internal bool HasKey(JsObject start, int at, Name name, out bool found)
		{
			Descriptor d;
			found = false;

			for (JsObject o = start; o != null && !found; o = Above(o))
				found = GetOwn(o, at, name, out d);

			return true;
		}

		bool DeleteKey(JsObject o, int at, Name name, out bool done)
		{
			Descriptor d;
			int own;
			done = false;

			if (GetOwn(o, at, name, out d) && (d.Flags & Flags.Configurable) == 0)
				return true;

			done = true;
			Value self = ValueOf(o), key = at >= 0 ? Value.Of(NumberText(at)) : KeyValue(name);
			return Spare(1, out own) && DeleteElement(ref self, ref key, own);
		}

		internal bool FindOwn(JsObject o, int at, Name name, out Descriptor d, out bool found)
		{
			found = GetOwn(o, at, name, out d);
			return true;
		}

		internal bool PrototypeOf(JsObject o, out JsObject proto)
		{
			proto = o.Shape.Proto;
			return true;
		}

		bool ChangePrototype(JsObject o, JsObject proto, out bool done)
		{
			done = CanHavePrototype(o, proto);
			return !done || SetPrototype(o, proto);
		}

		bool HasGlobal(Name name, out bool found)
		{
			found = false;

			for (JsObject o = Global; o != null && !found; o = Above(o))
				found = o.Shape.Find(name) >= 0;

			return true;
		}

		bool IsExtensible(JsObject o, out bool open)
		{
			open = !o.IsClosed;
			return true;
		}

		bool PreventExtensions(JsObject o, out bool done)
		{
			Close(o);
			return done = true;
		}

		bool IsList(Value v, out bool yes)
		{
			yes = v.IsArray;
			return true;
		}
	}
}
#endif
