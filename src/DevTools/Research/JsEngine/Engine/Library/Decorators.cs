#if !JSENGINE_NO_DECORATORS // a tick of a Unity game: LeftOut.cs
using System.Collections.Generic;

namespace JsEngine
{
	enum DecorateStep { Begin, Member, Apply, Methods, StaticMethods, Class, Field, FieldDone }
	enum DecoratedKind { Method, Getter, Setter, Field, Accessor }

	// What the compiler knows of a member with decorators.
	sealed class DecoratedMember : IHeld
	{
		public DecoratedKind Kind;
		public bool IsStatic;
		public Name Private; // or null

		public void Visit(MemoryMeter meter) { meter.Count(40); }
	}

	// The decorators of a class while it is made, and afterwards what they left for each object.
	sealed class Decoration : IHeld
	{
		public sealed class Member
		{
			public DecoratedMember Info;
			public Value Key;
			public Name Private;
			public Value[] Decorators; // each after its this
			public readonly List<JsFunction> Initializers = new List<JsFunction>(), Extra = new List<JsFunction>();
		}

		public Value[] Decorators;
		public readonly List<Member> Members = new List<Member>();
		public readonly List<JsFunction> ForObjects = new List<JsFunction>(), ForStatics = new List<JsFunction>(), ForClass = new List<JsFunction>();

		public void Visit(MemoryMeter meter)
		{
			meter.Count(200);
			Visit(meter, Decorators);

			foreach (List<JsFunction> list in new[] { ForObjects, ForStatics, ForClass })
				Visit(meter, list);

			foreach (Member m in Members)
			{
				meter.Count(200);
				Visit(meter, m.Decorators);
				Visit(meter, m.Initializers);
				Visit(meter, m.Extra);
			}
		}

		static void Visit(MemoryMeter meter, Value[] all)
		{
			if (all != null)
				meter.Add(all, all.Length);
		}

		static void Visit(MemoryMeter meter, List<JsFunction> all)
		{
			foreach (JsFunction f in all)
			{
				meter.Count(8);
				meter.Add(f);
			}
		}
	}

	// The rules are those of the proposal at stage 3 and of what TypeScript 5.9 writes for ES2022: `__esDecorate` and `__runInitializers`.
	sealed partial class Runtime
	{
		static readonly string[] s_DecoratedKinds = { "method", "getter", "setter", "field", "accessor" };
		JsFunction m_Decorator;

		// "bound": the stack of an error does not name it.
		public JsFunction Decorator { get { return m_Decorator ?? (m_Decorator = new JsFunction { Name = "bound decorators", Native = (r, at, n, to) => r.Decorate(at, n, to) }); } }

		// decorate(step, the Decoration, ..)
		bool Decorate(int at, int n, int to)
		{
			var step = (DecorateStep)(int)Stack[at + 1].Number;

			if (step == DecorateStep.Begin)
				return Room(200 + 16 * n) && Return(to, Value.Of(Tag.Literal, new Decoration { Decorators = Copy(at + 2, n - 1) }));

			var all = (Decoration)Stack[at + 2].Object;
			Value o = Stack[at + 3];

			switch (step)
			{
				case DecorateStep.Member:
					if (!Room(200 + 16 * n))
						return false;

					all.Members.Add(new Decoration.Member { Info = (DecoratedMember)o.Object, Key = Stack[at + 4], Decorators = Copy(at + 5, n - 4) });
					return true;
				case DecorateStep.Apply:
					return ApplyDecorators(all, o, n > 3 ? Stack[at + 4].Object as Dictionary<Name, Name> : null, to);
				case DecorateStep.Methods:
					return Initialize(all.ForObjects, ref o, false, to);
				case DecorateStep.StaticMethods:
					return Initialize(all.ForStatics, ref o, false, to);
				case DecorateStep.Class:
					return Initialize(all.ForClass, ref o, false, to);
			}

			Decoration.Member m = all.Members[(int)Stack[at + 4].Number];
			Stack[to] = Stack[at + 5];
			return step == DecorateStep.Field ? Initialize(m.Initializers, ref o, true, to) : Initialize(m.Extra, ref o, false, to);
		}

		Value[] Copy(int at, int count)
		{
			var all = new Value[count];
			System.Array.Copy(Stack, at, all, 0, count);
			return all;
		}

		// Calls each with the object as this; with a value it goes from one to the next and is left in Stack[to].
		bool Initialize(List<JsFunction> all, ref Value o, bool hasValue, int to)
		{
			Value self = o, value = hasValue ? Stack[to] : default(Value);

			for (int k = 0; k < all.Count; k++)
			{
				if (!CallWith(all[k], self, hasValue ? 1 : 0, value, to))
					return false;

				value = Stack[to];
			}

			return true;
		}

		bool ApplyDecorators(Decoration all, Value made, Dictionary<Name, Name> names, int to)
		{
			var c = (JsFunction)made.Object;
			var proto = (JsObject)c.Slot(c.Shape.Find(NamePrototype)).Object;
			Value metadata = Value.Undefined;
			Name key = null;
			int top;

			if (!Reserve(1, out top))
				return false;

			// Only for a script that brings Symbol.metadata itself, as tsc does it.
			Value symbol = Value.Of(Global.Slot(Global.Shape.Find(NameOf("Symbol", true))).Object as JsFunction ?? c);

			if (!Get(ref symbol, NameOf("metadata", true), top))
				return false;

			if (Stack[top].Is(Tag.Symbol))
			{
				key = (Name)Stack[top].Object;
				Value above = c.Shape.Proto != null ? ValueOf(c.Shape.Proto) : Value.Undefined;

				if (above.HasProperties && !Get(ref above, key, top))
					return false;

				var data = new PlainObject(ObjectShape);
				Charge(PlainObject.Bytes);
				SetPrototype(data, above.HasProperties && Stack[top].HasProperties ? ObjectOf(ref Stack[top]) : null);
				metadata = Value.Of(data);
			}

			// Methods and accessors before fields, static ones first.
			for (int round = 0; round < 4; round++)
				foreach (Decoration.Member m in all.Members)
				{
					bool isField = m.Info.Kind == DecoratedKind.Field;

					if (isField != round >= 2 || m.Info.IsStatic != (round % 2 == 0))
						continue;

					m.Private = m.Info.Private != null && names != null ? names[m.Info.Private] : m.Info.Private;

					if (!DecorateMember(m, m.Info.IsStatic ? c : proto, isField || m.Info.Kind == DecoratedKind.Accessor ? m.Extra : m.Info.IsStatic ? all.ForStatics : all.ForObjects, metadata))
						return false;
				}

			for (int k = all.Decorators.Length - 2; k >= 0; k -= 2)
			{
				Value result;

				if (!CallDecorator(all.Decorators, k, made, null, Value.Of(c.Name ?? ""), metadata, all.ForClass, out result))
					return false;

				if (!result.IsUndefined)
				{
					if (!result.IsFunction)
						return FailType("A class decorator must return a function or undefined");

					made = result;
				}
			}

			if (key != null)
				Define(ObjectOf(ref made), key, Flags.All, metadata);

			all.Decorators = null;

			foreach (Decoration.Member m in all.Members)
				m.Decorators = null;

			return Return(to, made);
		}

		bool DecorateMember(Decoration.Member m, JsObject target, List<JsFunction> extra, Value metadata)
		{
			DecoratedKind kind = m.Info.Kind;
			var d = default(Descriptor);
			int at = -1;
			Name name = m.Private;

			if (kind != DecoratedKind.Field)
			{
				if (name == null && !KeyOf(ref m.Key, true, out at, out name))
					return false;

				if (!GetOwn(target, at, name, out d))
					return FailType("The decorated member is not there");
			}

			for (int k = m.Decorators.Length - 2; k >= 0; k -= 2)
			{
				Value value = kind == DecoratedKind.Method ? d.Value : kind == DecoratedKind.Getter ? FunctionOrNothing(d.Getter) : kind == DecoratedKind.Setter ? FunctionOrNothing(d.Setter) : Value.Undefined, result;

				if (kind == DecoratedKind.Accessor)
				{
					var pair = new PlainObject(ObjectShape);
					Charge(PlainObject.Bytes);
					Define(pair, NameOf("get", true), Flags.All, FunctionOrNothing(d.Getter));
					Define(pair, NameOf("set", true), Flags.All, FunctionOrNothing(d.Setter));
					value = Value.Of(pair);
				}

				if (!CallDecorator(m.Decorators, k, value, m, m.Private != null ? Value.Of(m.Private.Description) : m.Key, metadata, extra, out result))
					return false;

				if (result.IsUndefined)
					continue;

				if (kind == DecoratedKind.Accessor)
				{
					JsFunction get, set, init;

					if (!result.HasProperties)
						return FailType("The decorator of an accessor must return an object or undefined");

					if (!FunctionOf(ref result, "get", out get) || !FunctionOf(ref result, "set", out set) || !FunctionOf(ref result, "init", out init))
						return false;

					d.Getter = get ?? d.Getter;
					d.Setter = set ?? d.Setter;

					if (init != null)
						m.Initializers.Insert(0, init);

					continue;
				}

				if (!result.IsFunction)
					return FailType("A decorator must return a function or undefined: those of `experimentalDecorators`, which get a target and a key, are not supported");

				var f = (JsFunction)result.Object;

				if (kind == DecoratedKind.Field)
					m.Initializers.Insert(0, f);
				else if (kind == DecoratedKind.Method)
					d.Value = result;
				else if (kind == DecoratedKind.Getter)
					d.Getter = f;
				else
					d.Setter = f;
			}

			bool done;

			// A later member of the same name took its place.
			if (kind == DecoratedKind.Field || d.IsAccessor == (kind == DecoratedKind.Method))
				return true;

			// A private method cannot be written, but this is where it is made.
			if (m.Private == null)
				return DefineOwn(target, at, name, ref d, true, out done);

			if (kind != DecoratedKind.Method)
				d.Value = Value.Of(Tag.Literal, new Accessor { Getter = d.Getter, Setter = d.Setter });

			target.Slot(target.Shape.Find(name)).Set(ref d.Value);

			Changed(target);
			return true;
		}

		static Value FunctionOrNothing(JsFunction f) { return f != null ? Value.Of(f) : Value.Undefined; }

		bool FunctionOf(ref Value o, string name, out JsFunction f)
		{
			int c;
			f = null;

			if (!Reserve(1, out c) || !Get(ref o, NameOf(name, true), c))
				return false;

			if (Stack[c].IsUndefined)
				return true;

			f = Stack[c].Object as JsFunction;
			return f != null || FailType("'" + name + "' of what the decorator of an accessor returns must be a function");
		}

		// m: null for a class.
		bool CallDecorator(Value[] all, int k, Value value, Decoration.Member m, Value name, Value metadata, List<JsFunction> extra, out Value result)
		{
			result = default(Value);

			if (!all[k + 1].IsFunction)
				return FailType("A decorator must be a function");

			var context = new PlainObject(ObjectShape);
			bool done = false;
			int c;
			Charge(1000);
			Define(context, NameOf("kind", true), Flags.All, Value.Of(m != null ? s_DecoratedKinds[(int)m.Info.Kind] : "class"));
			Define(context, NameName, Flags.All, name);

			if (m != null)
			{
				Define(context, NameOf("static", true), Flags.All, Value.Of(m.Info.IsStatic));
				Define(context, NameOf("private", true), Flags.All, Value.Of(m.Private != null));
				Define(context, NameOf("access", true), Flags.All, Value.Of(AccessOf(m)));
			}

			Define(context, NameOf("metadata", true), Flags.All, metadata);
			Access(context, "addInitializer", 1, (r, at, n, to) =>
			{
				Value f = r.Argument(at, n, 0);

				if (done)
					return r.FailType("Cannot add initializers after decoration has completed");

				if (!f.IsFunction)
					return r.FailType("An initializer must be a function");

				r.Charge(16);
				extra.Add((JsFunction)f.Object);
				return r.Return(to, Value.Undefined);
			});

			if (!Reserve(4, out c))
				return false;

			Stack[c] = all[k];
			Stack[c + 1] = value;
			Stack[c + 2] = Value.Of(context);
			bool ok = Call((JsFunction)all[k + 1].Object, c, 2, c);
			done = true;
			result = ok ? Stack[c] : result;
			return ok;
		}

		// has, get and set of a member, for any object that has it.
		JsObject AccessOf(Decoration.Member m)
		{
			var access = new PlainObject(ObjectShape);
			DecoratedKind kind = m.Info.Kind;
			Value key = m.Key;
			Name own = m.Private;
			Access(access, "has", 1, (r, at, n, to) =>
			{
				Value o = r.Argument(at, n, 0), k = own != null ? Value.Of(Tag.Symbol, own) : key;
				return r.HasElement(ref k, ref o, to);
			});

			if (kind != DecoratedKind.Setter)
				Access(access, "get", 1, (r, at, n, to) =>
				{
					Value o = r.Argument(at, n, 0), k = key;
					return own == null ? r.ReadElement(ref o, ref k, to) : o.HasProperties ? r.ReadPrivate(r.ObjectOf(ref o), o, own, to) : r.FailType("Cannot read private member " + own + " from a value that is no object");
				});

			if (kind != DecoratedKind.Method && kind != DecoratedKind.Getter)
				Access(access, "set", 2, (r, at, n, to) =>
				{
					Value o = r.Argument(at, n, 0), k = key, value = r.Argument(at, n, 1);
					return (own == null ? r.WriteElement(ref o, ref k, ref value) : o.HasProperties ? r.WritePrivate(r.ObjectOf(ref o), o, own, ref value) : r.FailType("Cannot write private member " + own + " to a value that is no object"))
						&& r.Return(to, Value.Undefined);
				});

			return access;
		}

		void Access(JsObject o, string name, int length, Native f) { Define(o, NameOf(name, true), Flags.All, Value.Of(new JsFunction { Name = name, Length = length, Native = f })); }
	}
}
#endif
