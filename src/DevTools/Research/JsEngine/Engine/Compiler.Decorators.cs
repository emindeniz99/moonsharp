#if !JSENGINE_NO_DECORATORS // a tick of a Unity game: LeftOut.cs
using System.Collections.Generic;
using JsEngine.Parsing;

namespace JsEngine
{
	// Decorators of the standard, as TypeScript 5 has them without a flag. There is no instruction for them: a class that has some calls Runtime.Decorate at its
	// steps, with a Decoration that is in a variable no script sees. A class without any is compiled as before.
	sealed partial class Compiler
	{
		// Of a class: its Decoration. Of a field: that of its class, and its number there.
		sealed class Decorated
		{
			public Variable State;
			public int Index;
			public bool HasMethods, HasStaticMethods; // decorated ones, whose addInitializer runs before the fields
		}

		Dictionary<Node, Decorated> m_Decorated; // null until a class has decorators

		static Decorator[] DecoratorsOf(Node member)
		{
			var m = member as MethodDefinition;
			var p = member as PropertyDefinition;
			Decorator[] all = m != null ? m.Decorators : p != null ? p.Decorators : null;
			return all != null && all.Length > 0 ? all : null;
		}

		internal static bool HasDecorators(ClassNode c)
		{
			if (c.Decorators != null && c.Decorators.Length > 0)
				return true;

			foreach (Node n in c.Body)
				if (DecoratorsOf(n) != null)
					return true;

			return false;
		}

		// The registers of a call of Decorate: the function, this, the step, .. The caller fills the rest and says how many arguments there are.
		int DecorateCall(DecorateStep step, int registers)
		{
			int f = Temporary(3 + registers);
			Emit(Op.LoadK, f, Constant(Value.Of(m_Runtime.Decorator)), 0);
			Load(f + 2, ~Constant(Value.Of((double)step)));
			return f;
		}

		// Each decorator with the object that it is a method of, which is its `this`.
		void DecoratorList(Decorator[] all, int to)
		{
			foreach (Decorator d in all ?? new Decorator[0])
			{
				var m = d.Expression as MemberExpression;
				int save = m_Next;
				Note(d.Expression.Start);
				m_Position = d.Expression.Start;

				if (m != null && !m.Optional && !m.Computed && m.Object.Kind != NodeKind.Super)
				{
					int f = Temporary(2), o = Register(m.Object);
					Emit(Op.Self, f, o, Cache(m.Property != null ? Private(m.Property) : m_Runtime.NameOf(m.Name, true)));
					Move(to, f + 1);
					Move(to + 1, f);
				}
				else
				{
					Load(to, ~Constant(Value.Undefined));
					Expr(d.Expression, to + 1);
				}

				m_Next = save;
				to += 2;
			}
		}

		// Before anything else of the class. The decorators of the class see the names around it.
		Decorated Decorate(ClassNode c)
		{
			int count = c.Decorators != null ? c.Decorators.Length : 0, save = m_Next, f = DecorateCall(DecorateStep.Begin, 2 * count);
			DecoratorList(c.Decorators, f + 3);
			Emit(Op.Call, f, f, 1, 1 + 2 * count);
			var state = new Variable { Name = "the decorators of a class", Kind = VariableKind.Const, Captured = true, Scope = m_Scope };
			var d = new Decorated { State = state };
			m_Next = save + 1;
			NewVariable(state);
			WriteVariable(state, f, true);
			(m_Decorated = m_Decorated ?? new Dictionary<Node, Decorated>()).Add(c, d);
			return d;
		}

		// The decorators of one member, and its name if that is computed: both in the order of the text. named: where the name goes.
		void DecorateMember(Decorated d, Node n, Expression computed, Variable named)
		{
			Decorator[] all = DecoratorsOf(n);
			int save = m_Next;

			if (all == null)
			{
				if (computed != null)
					KeyInto(computed, named, Temporary());

				m_Next = save;
				return;
			}

			var m = n as MethodDefinition;
			var p = n as PropertyDefinition;
			Expression key = m != null ? m.Key : p.AccessorKey ?? p.Key;
			var member = new DecoratedMember
			{
				Kind = p != null ? p.AccessorKey != null ? DecoratedKind.Accessor : DecoratedKind.Field : m.MethodKind == PropertyKind.Get ? DecoratedKind.Getter : m.MethodKind == PropertyKind.Set ? DecoratedKind.Setter : DecoratedKind.Method,
				IsStatic = m != null ? m.Static : p.Static,
				Private = key.Kind == NodeKind.PrivateIdentifier ? Private(key) : null,
			};
			int f = DecorateCall(DecorateStep.Member, 3 + 2 * all.Length);
			ReadVariable(d.State, f + 3);
			Emit(Op.LoadK, f + 4, Constant(Value.Of(Tag.Literal, member)), 0);
			DecoratorList(all, f + 6);

			if (computed != null)
				KeyInto(computed, named, f + 5);
			else
				Load(f + 5, ~Constant(member.Private != null ? Value.Undefined : Value.Of(KeyText(key))));

			Emit(Op.Call, f, f, 1, 4 + 2 * all.Length);

			if (p != null)
				m_Decorated.Add(p, new Decorated { State = d.State, Index = d.Index });
			else if (m.Static)
				d.HasStaticMethods = true;
			else
				d.HasMethods = true;

			d.Index++;
			m_Next = save;
		}

		void KeyInto(Expression computed, Variable named, int to)
		{
			Expr(computed, to);
			Emit(Op.ToKey, to, 0, 0);
			WriteVariable(named, to, true);
		}

		// A step with an object, which it gives back or something in its place.
		void DecorateObject(Decorated d, DecorateStep step, int o, int names = -1)
		{
			int save = m_Next, f = DecorateCall(step, 3);
			ReadVariable(d.State, f + 3);
			Move(f + 4, o);

			if (names >= 0)
				Move(f + 5, names);

			Emit(Op.Call, f, step == DecorateStep.Apply ? o : f, 1, names >= 0 ? 4 : 3);
			m_Next = save;
		}

		// value: a register or a constant. The register with what the field gets.
		int DecorateField(Decorated d, DecorateStep step, int self, int value)
		{
			int f = DecorateCall(step, 4);
			ReadVariable(d.State, f + 3);
			Move(f + 4, self);
			Load(f + 5, ~Constant(Value.Of((double)d.Index)));
			Load(f + 6, value);
			Emit(Op.Call, f, f, 1, 5);
			return f;
		}
	}
}
#else // left out
using System.Collections.Generic;
using JsEngine.Parsing;

namespace JsEngine
{
	enum DecorateStep { Begin, Member, Apply, Methods, StaticMethods, Class, Field, FieldDone }
	enum DecoratedKind { Method }

	// In a file with compiled code that has them.
	sealed class DecoratedMember
	{
		public DecoratedKind Kind;
		public bool IsStatic;
		public Name Private;
	}

	sealed partial class Runtime
	{
		public JsFunction Decorator { get { throw LeftOut.InFile("a class with decorators", LeftOut.Decorators); } }
	}

	sealed partial class Compiler
	{
		sealed class Decorated
		{
			public readonly bool HasMethods = false, HasStaticMethods = false;
		}

		Dictionary<Node, Decorated> m_Decorated = null;

		internal static bool HasDecorators(ClassNode c)
		{
			if ((c.Decorators?.Length ?? 0) > 0)
				return true;

			foreach (Node n in c.Body)
			{
				Decorator[] all = n is MethodDefinition m ? m.Decorators : n is PropertyDefinition p ? p.Decorators : null;

				if (all != null && all.Length > 0)
					return true;
			}

			return false;
		}

		Decorated Decorate(ClassNode c) { throw Refused(LeftOut.Why("a class with decorators", LeftOut.Decorators)); }
		void DecorateMember(Decorated d, Node n, Expression computed, Variable named) { throw LeftOut.Never(); }
		void DecorateObject(Decorated d, DecorateStep step, int o, int names = -1) { throw LeftOut.Never(); }
		int DecorateField(Decorated d, DecorateStep step, int self, int value) { throw LeftOut.Never(); }

		void KeyInto(Expression computed, Variable named, int to)
		{
			Expr(computed, to);
			Emit(Op.ToKey, to, 0, 0);
			WriteVariable(named, to, true);
		}
	}
}
#endif
