using System;

namespace JsEngine
{
	// What Function.prototype.bind makes: the target of the Native of its function.
	sealed class BoundFunction : IHeld
	{
		public JsFunction Self, Target;
		public Value This;
		public Value[] Arguments;

		public bool Call(Runtime r, int at, int count, int to) { return r.CallBound(this, at, count, to); }

		public void Visit(MemoryMeter meter)
		{
			meter.Count(80);
			meter.Add(Target);
			meter.Add(This.Object);
			meter.Add(Arguments, Arguments.Length);
		}
	}

	sealed partial class Runtime
	{
		object m_HasInstance; // Function.prototype[Symbol.hasInstance], which instanceof need not call

		void SetupFunction()
		{
			Constructor("Function", 1, FunctionProto, (r, at, n, to) => r.FunctionFromText(at, n, to, "function"));
			Method(FunctionProto, "toString", 0, (r, at, n, to) => r.Stack[at].IsFunction ? r.Return(to, SourceOf((JsFunction)r.Stack[at].Object))
				: r.FailType("Function.prototype.toString requires that 'this' be a Function"));
			m_Call = Method(FunctionProto, "call", 1, (r, at, n, to) =>
			{
				if (!r.Stack[at].IsFunction)
					return r.FailType((r.m_FrameCount > 0 ? SourceAt(r.m_Frames[r.m_FrameCount - 1].Function.Code, r.m_Pc - 1) : r.TextOf(r.Stack[at])) + " is not a function"); // no frame: a promise calls it

				var f = (JsFunction)r.Stack[at].Object;

				if (n == 0)
				{
					r.Stack[at].SetEmpty(Tag.Undefined);
					return r.Call(f, at, 0, to);
				}

				return r.Call(f, at + 1, n - 1, to);
			});
			m_Apply = Method(FunctionProto, "apply", 2, (r, at, n, to) =>
			{
				if (!r.Stack[at].IsFunction)
					return r.FailType("Function.prototype.apply was called on " + r.TextOf(r.Stack[at]) + ", which is " + TypeOf(ref r.Stack[at]) + " and not a function");

				var f = (JsFunction)r.Stack[at].Object;
				int c, count = 0;
				Value list = r.Argument(at, n, 1), self = r.Argument(at, n, 0);

				if (!r.Reserve(1, out c))
					return false;

				r.Stack[c] = self;
				return (list.IsNullish || r.ReserveList(list, out count)) && r.Call(f, c, count, to);
			});
			Method(FunctionProto, "bind", 1, (r, at, n, to) => r.Bind(at, n, to));
			m_HasInstance = Method(FunctionProto, SymbolHasInstance, "[Symbol.hasInstance]", 1, (r, at, n, to) =>
			{
				Value self = r.Stack[at], v = r.Argument(at, n, 0);
				return self.IsFunction ? r.IsInstance(ref v, ref self, to) : r.Return(to, false);
			}, Flags.None);

			var thrower = new JsFunction { Name = "", Native = (r, at, n, to) => r.FailType("'caller', 'callee', and 'arguments' properties may not be accessed on strict mode functions or the arguments objects for calls to them") };
			Restrict(PropertiesOf(thrower), Flags.None);
			Value on = Value.Of(FunctionProto), pair = Value.Of(thrower);
			DefineAccessors(ref on, NameOf("caller", true), ref pair, ref pair, Flags.Configurable);
			DefineAccessors(ref on, NameOf("arguments", true), ref pair, ref pair, Flags.Configurable);
			Shape arguments = ObjectShape.With(NameLength, Flags.Writable | Flags.Configurable).With(SymbolIterator, Flags.Writable | Flags.Configurable);
			m_ArgumentsShape = arguments.With(NameOf("callee", true), Flags.Writable | Flags.Configurable);
			m_PlainArgumentsShape = arguments.With(NameOf("callee", true), Flags.Accessor);
			m_ArgumentsThrower = Value.Of(Tag.Literal, new Accessor { Getter = thrower, Setter = thrower });
		}

		Shape m_ArgumentsShape, m_PlainArgumentsShape;
		Value m_ArgumentsThrower, m_ArgumentsIterator;

		static string SourceOf(JsFunction f)
		{
			FunctionCode code = f.Code;
			return code != null && code.End > 0 && code.Source != null ? code.Source.Substring(code.Start, code.End - code.Start) : "function " + (f.Native != null && f.Native.Target is BoundFunction || !IsNameText(f.Name) ? "" : f.Name) + "() { [native code] }";
		}

		// Not that of the getter of RegExp["$&"].
		static bool IsNameText(string name)
		{
			for (int k = 0; k < name.Length; k++)
				if (!char.IsLetterOrDigit(name[k]) && name[k] != '_' && name[k] != '$' && !(k == 3 && name[k] == ' ') && name[0] != '[' && !(k >= 4 && name[4] == '['))
					return false;

			return true;
		}

		// The elements of an array or of something like one, into registers behind all that are in use: the arguments of a call.
		bool ReserveList(Value list, out int count)
		{
			int c;
			double length;
			count = 0;

			if (!list.HasProperties)
				return FailType("CreateListFromArrayLike called on non-object");

			if (list.IsArray && ((JsArray)list.Object).Odd == null && !HasProtoItems((JsArray)list.Object))
			{
				var o = (JsArray)list.Object;

				if (o.Length > MaxStack)
					return Fail("RangeError", "Maximum call stack size exceeded");

				if (!Work(o.Length >> 2) || !Reserve(o.Length, out c))
					return false;

				for (int k = 0; k < o.Length; k++)
					Stack[c + k].Set(ref Item(o, k));

				count = o.Length;
				return true;
			}

			// What a function got, passed on as it is.
			if (list.IsObject && ((PlainObject)list.Object).Kind == ObjectKind.Arguments)
			{
				var passed = (PlainObject)list.Object;
				var items = (JsArray)passed.Data;

				if (items.Odd == null && (passed.Shape == m_ArgumentsShape || passed.Shape == m_PlainArgumentsShape) && passed.Slot(0).IsNumber && passed.Slot(0).Number == items.Length && items.Length <= MaxStack && Array.FindIndex(items.Items, 0, items.Length, v => v.IsHole) < 0)
				{
					if (!Work(items.Length >> 2) || !Reserve(items.Length, out c))
						return false;

					for (int k = 0; k < items.Length; k++)
						Stack[c + k].Set(ref Item(items, k));

					count = items.Length;
					return true;
				}
			}

			if (!Spare(1, out c) || !Get(ref list, NameLength, c) || !ToNumber(ref Stack[c], out length))
				return false;

			if (length > MaxStack)
				return Fail("RangeError", "Invalid array length");

			count = length >= 1 ? (int)length : 0;

			if (!Work(count) || !Reserve(count, out c))
				return false;

			for (int k = 0; k < count; k++)
			{
				Value key = Value.Of((double)k);

				if (!ReadElement(ref list, ref key, c + k))
					return false;
			}

			return true;
		}

		// ---- bind ----

		bool Bind(int at, int n, int to)
		{
			if (!Stack[at].IsFunction)
				return FailType("Bind must be called on a function");

			var target = (JsFunction)Stack[at].Object;
			int count = Math.Max(0, n - 1), c;

			if (!Reserve(1, out c))
				return false;

			Charge(JsFunction.Bytes + 100 + 16 * count);
			var bound = new BoundFunction { Target = target, This = Argument(at, n, 0), Arguments = new Value[count] };
			Array.Copy(Stack, at + 2, bound.Arguments, 0, count);
			var f = new JsFunction { Native = bound.Call, Constructs = target.IsConstructor, Name = "" };
			bound.Self = f;
			PropertiesOf(f);
			JsObject properties = PropertiesOf(target);
			Value on = Value.Of(target);
			double length = 0;

			JsObject proto;

			if (!PrototypeOf(properties, out proto) || proto != FunctionProto && !SetPrototype(f, proto))
				return false;

			Descriptor known;
			bool hasLength;

			if (!FindOwn(properties, -1, NameLength, out known, out hasLength))
				return false;

			if (hasLength)
			{
				if (!Get(ref on, NameLength, c))
					return false;

				if (Stack[c].IsNumber)
					length = Stack[c].Number;

				length = Math.Truncate(length) - count;
				length = length > 0 ? length : 0; // neither NaN nor -0, which Math.Max of IL2CPP gives
			}

			Define(f, NameLength, Flags.Configurable, Value.Of(length));

			if (!Get(ref on, NameName, c))
				return false;

			string name = Stack[c].IsText ? Rope.TextOf(Stack[c].Object) : "";

			if (!RoomForText(name.Length + 6)) // a chain of bound functions has ever longer names
				return false;

			f.Name = "bound " + name;
			Define(f, NameName, Flags.Configurable, Value.Of(f.Name));
			return Return(to, f);
		}

		public bool CallBound(BoundFunction bound, int at, int n, int to)
		{
			JsFunction target = NewTarget;
			int count = bound.Arguments.Length, c;

			if (!Reserve(1 + count + n, out c))
				return false;

			Stack[c] = bound.This;
			Array.Copy(bound.Arguments, 0, Stack, c + 1, count);
			Array.Copy(Stack, at + 1, Stack, c + 1 + count, n);
			return target == null ? Call(bound.Target, c, count + n, to) : Construct(bound.Target, c, count + n, target == bound.Self ? bound.Target : target, to);
		}

		// new f(..) with count arguments behind Stack[at], for target, the function that new.target gives.
		bool Construct(JsFunction f, int at, int count, JsFunction target, int to)
		{
			if (IsTooDeep)
				return Fail("RangeError", "Maximum call stack size exceeded");

			int top = m_NativeTop;
			bool ok;
			m_NativeDepth++;

			// It can call a getter, whose registers have to come after the arguments.
			m_NativeTop = at + 1 + count;
			Shape shape = f.Native != null || f.Code.Kind == Parsing.FunctionKind.DerivedConstructor ? null : target.Instance ?? MakeInstance(target);

			if (f.Native != null)
			{
				NewTarget = target;
				m_ReadFor = null;
				ok = f.Native(this, at, count, to) && (target == f || f.Native.Target is BoundFunction || f.Native.Target is ProxyTarget || Adopt(to, target)); // a bound one has seen to it
			}
			else
			{
				if (f.Code.Kind == Parsing.FunctionKind.DerivedConstructor)
					Stack[at].SetEmpty(Tag.Hole); // its super() makes the object
				else if (shape != null)
				{
					var o = new PlainObject(shape);
					Charge(PlainObject.Bytes + 16 * target.InstanceSlots);
					o.Make(target.InstanceSlots);
					Stack[at].SetObject(Tag.Object, o);
				}

				m_NativeTop = 0;
				ok = (shape != null || f.Code.Kind == Parsing.FunctionKind.DerivedConstructor) && Enter(f, at, count, 0, true, true);

				if (ok)
				{
					m_Frames[m_FrameCount - 1].NewTarget = target;
					ok = RunInside();
				}

				if (ok)
					Stack[to].Set(ref m_Result);
			}

			m_NativeDepth--;
			m_NativeTop = top;
			return ok;
		}

		// ---- new Function("a", "b", "return a + b") ----

		readonly Shape[] m_SpecialShapes = new Shape[4]; // of functions that are generators (1), async (2) or both

		// The prototype and the constructor of these functions; the constructor is no global name.
		void SetupSpecial(int kind, string name, string start, JsObject instances)
		{
			JsObject proto = new PlainObject(NewRoot(FunctionProto)) { IsProto = true };
			m_SpecialShapes[kind] = new Shape(proto);
			var f = new JsFunction { Name = name, Length = 1, Constructs = true, Native = (r, at, n, to) => r.FunctionFromText(at, n, to, start) };
			Value above = Global.Slot(Global.Shape.Find(NameOf("Function", true)));
			SetPrototype(PropertiesOf(f), (JsObject)above.Object);
			Define(f, NamePrototype, Flags.None, Value.Of(proto));
			Define(proto, NameConstructor, Flags.Configurable, Value.Of(f));
			Define(proto, SymbolToStringTag, Flags.Configurable, Value.Of(name));

			if (instances == null)
				return;

			Define(proto, NamePrototype, Flags.Configurable, Value.Of(instances));
			Define(instances, NameConstructor, Flags.Configurable, Value.Of(proto));
		}

		bool FunctionFromText(int at, int n, int to, string start)
		{
			string parameters = "", body = "", text;
			long held = m_HeldBytes;

			if (!CanEvaluate())
				return false;

			for (int k = 0; k < n; k++)
			{
				if ((text = ToText(ref Stack[at + 1 + k])) == null || !HoldText(text) || !RoomForText(2L * (parameters.Length + body.Length + text.Length) + 100))
				{
					m_HeldBytes = held;
					return false;
				}

				if (k == n - 1)
					body = text;
				else
					parameters += (k > 0 ? "," : "") + text;
			}

			m_HeldBytes = held;
			// Inside, the name is not known: it is compiled without one, at the same places.
			string source = "(" + start + "          (" + parameters + "\n) {\n" + body + "\n})";

			// Each part has to be right alone: "*/) {" and "/*" are none.
			if (!RoomForText(2 * source.Length) || !Work(source.Length) || !IsFunction("(" + start + "(" + parameters + "\n) {\n})") || !IsFunction("(" + start + "(\n) {\n" + body + "\n})") || !IsFunction(source))
				return false;

			int c;

			if (!Reserve(1, out c) || !EvaluateInside(source, c))
				return false;

			var made = (JsFunction)Stack[c].Object;
			made.Name = "anonymous";
			made.Code.Source = "(" + start + " anonymous(" + parameters + "\n) {\n" + body + "\n})";
			made.Code.Start = 1;
			made.Code.End = source.Length - 1;
			return Return(to, made);
		}

		// And no more than one: "}); (function() {" would end it and begin another one.
		bool IsFunction(string source)
		{
			if (!MayCompile(source))
				return false;

			Parsing.ParseError error;
			Parsing.Program program = Parsing.Parser.Parse(source, new Parsing.ParserOptions { GoesOn = CompilesOn }, out error);

			if (program == null)
				return !m_Stopped && Fail("SyntaxError", error.Message);

			var all = program.Body.Length == 1 ? program.Body[0] as Parsing.ExpressionStatement : null;
			return all != null && all.Expression is Parsing.FunctionNode || Fail("SyntaxError", "Unexpected token '}'");
		}
	}
}
