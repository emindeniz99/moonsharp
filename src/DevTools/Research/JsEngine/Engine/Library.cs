using System;
using System.Collections.Generic;
using System.Text;

namespace JsEngine
{
	// What the loop makes, and the part of the standard library that is there.
	sealed partial class Runtime
	{
		readonly Name NameLength, NamePrototype, NameConstructor, NameToString, NameValueOf, NameMessage, NameName;
		public readonly JsObject ObjectProto, FunctionProto, ArrayProto, StringProto, NumberProto, BooleanProto, RegExpProto;
		public readonly PlainObject Global;
		readonly Shape ObjectShape, FunctionShape, ArrayShape, RegExpShape, MatchShape;
		readonly Dictionary<string, JsObject> m_ErrorProtos = new Dictionary<string, JsObject>();
		readonly List<JsArray> m_Joining = new List<JsArray>();
		readonly string[] m_Numbers = new string[1024];
		readonly string[] m_Characters = new string[128];

		public Runtime()
		{
			NameLength = NameOf("length", true);
			NamePrototype = NameOf("prototype", true);
			NameConstructor = NameOf("constructor", true);
			NameToString = NameOf("toString", true);
			NameValueOf = NameOf("valueOf", true);
			NameMessage = NameOf("message", true);
			NameName = NameOf("name", true);

			ObjectProto = new PlainObject(new Shape(null)) { IsProto = true };
			ObjectShape = new Shape(ObjectProto);
			FunctionProto = NewProto();
			FunctionShape = new Shape(FunctionProto);
			ArrayProto = NewProto();
			StringProto = NewProto();
			NumberProto = NewProto();
			BooleanProto = NewProto();
			RegExpProto = NewProto();
			ArrayShape = new Shape(ArrayProto);
			RegExpShape = new Shape(RegExpProto).With(NameOf("lastIndex", true), Flags.Writable);
			MatchShape = ArrayShape.With(NameOf("index", true)).With(NameOf("input", true)).With(NameOf("groups", true));
			Global = new PlainObject(ObjectShape);

			AddObjects();
			AddErrors();
			AddArrays();
			AddTexts();
			Define(RegExpProto, "exec", Exec);
		}

		public void Visit(MemoryMeter meter)
		{
			meter.Add(Stack, m_Used);
			meter.Add(Global);
			meter.Add(m_Result.Object);
			meter.Add(Error.Object);

			for (int k = 0; k < m_FrameCount; k++)
				meter.Add(m_Frames[k].Function);

			m_Names.Visit(meter);
		}

		// ---- for C# outside ----

		public void Define(string name, Native native) { Define(Global, name, native); }

		public Value Evaluate(string source, bool typeScript = false)
		{
			return CallFunction(new JsFunction { Code = Compiler.Compile(this, source, typeScript), Name = "" }, Value.Undefined);
		}

		// The text of a value, for C#; "[object]" if a script's toString fails.
		public string TextOf(Value v)
		{
			string text;
			return ToText(ref v, out text) ? text : "[object]";
		}

		// ---- what the instructions make ----

		JsObject NewProto() { return new PlainObject(ObjectShape) { IsProto = true }; }

		JsFunction Define(JsObject o, string name, Native native)
		{
			var f = new JsFunction { Native = native, Name = name };
			Define(o, NameOf(name, true), Flags.Writable | Flags.Configurable, Value.Of(f));
			return f;
		}

		JsFunction DefineConstructor(string name, JsObject proto, Native native)
		{
			JsFunction f = Define(Global, name, native);
			f.Constructs = true;
			Define(PropertiesOf(f), NamePrototype, Flags.None, Value.Of(proto));
			Define(proto, NameConstructor, Flags.Writable | Flags.Configurable, Value.Of(f));
			return f;
		}

		JsFunction MakeClosure(FunctionCode code, int bp, Cell[] cells, JsFunction outer)
		{
			Charge(JsFunction.Bytes + 32 + 8 * code.Captures.Length);
			var f = new JsFunction { Code = code, Name = code.Name };
			Capture[] captures = code.Captures;

			if (captures.Length > 0)
			{
				var own = new Cell[captures.Length];

				for (int k = 0; k < own.Length; k++)
				{
					int from = captures[k].Index;

					if (captures[k].From == CaptureFrom.Cells)
						own[k] = cells[from];
					else if (captures[k].From == CaptureFrom.Cell)
						own[k] = (Cell)Stack[bp + from].Object;
					else
					{
						Charge(40);
						own[k] = new Cell();
						own[k].Value.Set(ref Stack[bp + from]);
					}
				}

				f.Cells = own;
			}

			if (code.Kind == Parsing.FunctionKind.Arrow)
				f.Home = outer.Home;

			return f;
		}

		// The class c, which extends R(heritage), into Stack[to].
		bool MakeClass(FunctionCode function, ClassCode c, int bp, Cell[] cells, int heritage, int to)
		{
			JsFunction outer = m_Frames[m_FrameCount - 1].Function;
			JsFunction f = MakeClosure(function.Functions[c.Constructor], bp, cells, outer);
			f.Name = c.Name;
			f.IsClass = true;
			PropertiesOf(f);
			var proto = (JsObject)f.Slot(f.Shape.Find(NamePrototype)).Object;
			f.Home = proto;

			if (heritage >= 0)
			{
				Value parent = Stack[bp + heritage];
				JsObject above = null;

				if (!parent.Is(Tag.Null))
				{
					if (!parent.IsFunction || !((JsFunction)parent.Object).IsConstructor)
						return FailType("Class extends value " + (parent.HasProperties ? "" : TextOf(parent) + " ") + "is not a constructor or null");

					if (!Get(ref parent, NamePrototype, to))
						return false;

					above = ObjectOf(ref Stack[to]);

					if (above == null && !Stack[to].Is(Tag.Null))
						return FailType("Class extends value does not have valid prototype property");

					SetPrototype(f, ObjectOf(ref parent));
				}

				SetPrototype(proto, above);
			}

			for (int k = 0; k < c.Names.Length; k++)
				AddMethod(c.Statics[k] ? f : proto, c.Names[k], MakeClosure(function.Functions[c.Functions[k]], bp, cells, outer), c.Kinds[k], Flags.None);

			Stack[to].SetObject(Tag.Function, f);
			return true;
		}

		void AddMethod(JsObject target, Name name, JsFunction f, MemberKind kind, Flags enumerable)
		{
			Value member = Value.Of(f), none = Value.Undefined, on = Value.Of(target);
			f.Home = target;

			if (kind == MemberKind.Method)
				Define(target, name, Flags.Writable | Flags.Configurable | enumerable, member);
			else if (kind == MemberKind.Getter)
				DefineAccessors(ref on, name, ref member, ref none, Flags.Configurable | enumerable);
			else
				DefineAccessors(ref on, name, ref none, ref member, Flags.Configurable | enumerable);
		}

		Shape MakeLiteral(ObjectLiteral literal)
		{
			Shape s = ObjectShape;

			foreach (Name key in literal.Keys)
				s = s.With(key);

			return literal.Shape = s;
		}

		JsObject MakeRegExp(RegExpProgram program)
		{
			Charge(PlainObject.Bytes + 40);
			var o = new PlainObject(RegExpShape, ObjectKind.RegExp) { Data = program };
			o.Make(1);
			o.Slot(0).SetNumber(0);
			return o;
		}

		static string SourceOf(JsFunction f)
		{
			FunctionCode code = f.Code;
			return code != null && code.End > 0 ? code.Source.Substring(code.Start, code.End - code.Start) : "function " + f.Name + "() { [native code] }";
		}

		JsArray MakeArray(Value[] items, int count)
		{
			return new JsArray(ArrayShape, items, count);
		}

		// The end of the items, which begin at a, or -1.
		int SpreadItems(int a)
		{
			if (!ToList(a))
				return -1;

			JsArray o = (JsArray)Stack[a].Object;

			if (a + o.Length + 1 > Stack.Length && !Grow(a + o.Length + 1))
				return -1;

			for (int k = 0; k < o.Length; k++)
				Stack[a + k].Set(ref Item(o, k));

			m_Used = Math.Max(m_Used, a + o.Length);
			return a + o.Length;
		}

		Value m_Undefined = Value.Undefined;

		// An element as a script reads it, for the methods of arrays: a hole is undefined. (No prototype with elements is asked.)
		ref Value Item(JsArray o, int k)
		{
			if (k >= o.Length || o.Items[k].IsHole)
				return ref m_Undefined;

			return ref o.Items[k];
		}

		// ---- arguments of library functions ----

		bool Return(int to, Value v)
		{
			Stack[to].Set(ref v);
			return true;
		}

		bool NumberArgument(int at, int count, int k, out double d)
		{
			d = double.NaN;
			return k >= count || ToNumber(ref Stack[at + 1 + k], out d);
		}

		// A place between 0 and length; with fromEnd negative ones count from the end.
		bool PlaceArgument(int at, int count, int k, int missing, int length, bool fromEnd, out int place)
		{
			double d;
			place = missing;

			if (k >= count || Stack[at + 1 + k].IsUndefined)
				return true;

			if (!ToNumber(ref Stack[at + 1 + k], out d))
				return false;

			if (fromEnd && d < 0)
				d += length;

			place = d >= length ? length : d > 0 ? (int)d : 0;
			return true;
		}

		bool ThisArray(int at, out JsArray o)
		{
			o = Stack[at].IsArray ? (JsArray)Stack[at].Object : null;
			return o != null || FailType("the methods of arrays are there for arrays only");
		}

		bool ThisText(int at, out string s)
		{
			s = null;
			return Stack[at].IsNullish ? FailType("String.prototype method called on null or undefined") : ToText(ref Stack[at], out s);
		}

		bool FunctionArgument(int at, int count, int k, out JsFunction f)
		{
			f = k < count && Stack[at + 1 + k].IsFunction ? (JsFunction)Stack[at + 1 + k].Object : null;
			return f != null || FailType((k < count ? TypeOf(ref Stack[at + 1 + k]) : "undefined") + " is not a function");
		}

		bool ObjectArgument(int at, int count, int k, out JsObject o)
		{
			o = k < count ? ObjectOf(ref Stack[at + 1 + k]) : null;
			return o != null || FailType("this function wants an object");
		}

		// ---- Object, Function, Number, Math ----

		void AddObjects()
		{
			JsObject o = PropertiesOf(DefineConstructor("Object", ObjectProto, (r, at, n, to) => r.Return(to, n > 0 && r.Stack[at + 1].HasProperties ? r.Stack[at + 1] : Value.Of(new PlainObject(r.ObjectShape)))));
			DefineConstructor("Function", FunctionProto, (r, at, n, to) => r.FailType("a function from a text is not there yet"));
			Define(o, "keys", (r, at, n, to) => r.Keys(at, n, to));
			Define(o, "getPrototypeOf", (r, at, n, to) =>
			{
				JsObject x;
				return r.ObjectArgument(at, n, 0, out x) && r.Return(to, ValueOf(x.Shape.Proto));
			});
			Define(o, "setPrototypeOf", (r, at, n, to) =>
			{
				JsObject x;

				if (!r.ObjectArgument(at, n, 0, out x) || n < 2 || !r.Stack[at + 2].Is(Tag.Null) && !r.Stack[at + 2].HasProperties)
					return r.FailType("Object prototype may only be an Object or null");

				return r.SetPrototype(x, r.ObjectOf(ref r.Stack[at + 2])) && r.Return(to, r.Stack[at + 1]);
			});
			Define(o, "create", (r, at, n, to) =>
			{
				if (n < 1 || !r.Stack[at + 1].Is(Tag.Null) && !r.Stack[at + 1].HasProperties)
					return r.FailType("Object prototype may only be an Object or null");

				r.Charge(PlainObject.Bytes + 100);
				return r.Return(to, Value.Of(new PlainObject(r.NewRoot(r.ObjectOf(ref r.Stack[at + 1])))));
			});
			Define(o, "freeze", (r, at, n, to) =>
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
			Define(o, "defineProperty", (r, at, n, to) => r.DefineProperty(at, n, to));

			Define(ObjectProto, "toString", (r, at, n, to) => r.Return(to, Value.Of(r.Stack[at].IsNullish ? r.Stack[at].Is(Tag.Null) ? "[object Null]" : "[object Undefined]"
				: r.Stack[at].IsArray ? "[object Array]" : r.Stack[at].IsFunction ? "[object Function]" : "[object Object]")));
			Define(ObjectProto, "valueOf", (r, at, n, to) => r.Return(to, r.Stack[at]));
			Define(ObjectProto, "hasOwnProperty", (r, at, n, to) =>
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
			Define(FunctionProto, "toString", (r, at, n, to) => r.Return(to, Value.Of(r.Stack[at].IsFunction ? SourceOf((JsFunction)r.Stack[at].Object) : "function () { }")));
			Define(FunctionProto, "call", (r, at, n, to) =>
			{
				if (!r.Stack[at].IsFunction)
					return r.FailType("Function.prototype.call was called on something else");

				var f = (JsFunction)r.Stack[at].Object;

				if (n == 0)
				{
					r.Stack[at].SetEmpty(Tag.Undefined);
					return r.Call(f, at, 0, to);
				}

				return r.Call(f, at + 1, n - 1, to);
			});

			JsObject number = PropertiesOf(DefineConstructor("Number", NumberProto, (r, at, n, to) =>
			{
				double d = 0;

				if (r.NewTarget != null)
					return r.FailType("new Number is not there yet");

				return (n == 0 || r.ToNumber(ref r.Stack[at + 1], out d)) && r.Return(to, Value.Of(d));
			}));
			Define(number, "isNaN", (r, at, n, to) => r.Return(to, Value.Of(n > 0 && r.Stack[at + 1].IsNumber && double.IsNaN(r.Stack[at + 1].Number))));

			var math = new PlainObject(ObjectShape);
			Define(math, "floor", (r, at, n, to) =>
			{
				double d;

				if (!r.NumberArgument(at, n, 0, out d))
					return false;

				r.Stack[to].SetNumber(Math.Floor(d));
				return true;
			});
			Define(math, NameOf("PI", true), Flags.None, Value.Of(Math.PI));
			Define(Global, NameOf("Math", true), Flags.Writable | Flags.Configurable, Value.Of(math));
			Define(Global, NameOf("NaN", true), Flags.None, Value.Of(double.NaN));
			Define(Global, NameOf("Infinity", true), Flags.None, Value.Of(double.PositiveInfinity));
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

		// ---- errors ----

		void AddErrors()
		{
			foreach (string kind in new[] { "Error", "TypeError", "RangeError", "ReferenceError", "SyntaxError" })
			{
				string name = kind;
				JsObject proto = name == "Error" ? NewProto() : new PlainObject(NewRoot(m_ErrorProtos["Error"])) { IsProto = true };
				m_ErrorProtos[name] = proto;
				DefineConstructor(name, proto, (r, at, n, to) =>
				{
					string message = "";
					return (n == 0 || r.Stack[at + 1].IsUndefined || r.ToText(ref r.Stack[at + 1], out message)) && r.Return(to, Value.Of(r.MakeError(r.m_ErrorProtos[name], message)));
				});
				Define(proto, NameName, Flags.Writable | Flags.Configurable, Value.Of(name));
				Define(proto, NameMessage, Flags.Writable | Flags.Configurable, Value.Of(""));
			}

			Define(m_ErrorProtos["Error"], "toString", (r, at, n, to) =>
			{
				string name, message;
				int end = r.Top();

				if (end + 2 > r.Stack.Length && !r.Grow(end + 2) || !r.Get(ref r.Stack[at], r.NameName, end) || !r.ToText(ref r.Stack[end], out name) || !r.Get(ref r.Stack[at], r.NameMessage, end)
					|| !r.ToText(ref r.Stack[end], out message))
					return false;

				return r.Return(to, Value.Of(message.Length == 0 ? name : name.Length == 0 ? message : name + ": " + message));
			});
		}

		JsObject ErrorProto(string kind) { return m_ErrorProtos[kind]; }

		JsObject MakeError(JsObject proto, string message)
		{
			Charge(PlainObject.Bytes + 100);
			Shape shape;

			if (!m_ErrorShapes.TryGetValue(proto, out shape))
				m_ErrorShapes[proto] = shape = new Shape(proto).With(NameMessage, Flags.Writable | Flags.Configurable);

			var o = new PlainObject(shape, ObjectKind.Error);
			o.Make(1);
			o.Slot(0).SetObject(Tag.String, message);
			return o;
		}

		readonly Dictionary<JsObject, Shape> m_ErrorShapes = new Dictionary<JsObject, Shape>();

		// ---- arrays ----

		void AddArrays()
		{
			JsFunction array = DefineConstructor("Array", ArrayProto, (r, at, n, to) => n == 0 ? r.Return(to, Value.Of(r.MakeArray(new Value[0], 0))) : r.FailType("Array with arguments is not there yet"));
			Define(PropertiesOf(array), "isArray", (r, at, n, to) => r.Return(to, Value.Of(n > 0 && r.Stack[at + 1].IsArray)));
			Define(ArrayProto, "push", (r, at, n, to) =>
			{
				JsArray o;

				if (!r.ThisArray(at, out o))
					return false;

				for (int k = 1; k <= n; k++)
					if (!r.SetItem(o, o.Length, ref r.Stack[at + k]))
						return false;

				r.Stack[to].SetNumber(o.Length);
				return true;
			});
			Define(ArrayProto, "pop", (r, at, n, to) =>
			{
				JsArray o;

				if (!r.ThisArray(at, out o))
					return false;

				r.Stack[to].Set(ref r.Item(o, o.Length - 1 < 0 ? 0 : o.Length - 1));

				if (o.Length > 0)
					o.Items[--o.Length].SetEmpty(Tag.Undefined);

				return true;
			});
			Define(ArrayProto, "slice", (r, at, n, to) =>
			{
				JsArray o;
				int from, end;

				if (!r.ThisArray(at, out o) || !r.PlaceArgument(at, n, 0, 0, o.Length, true, out from) || !r.PlaceArgument(at, n, 1, o.Length, o.Length, true, out end))
					return false;

				int count = Math.Max(0, Math.Min(end, o.Length) - from);

				if (!r.Room(JsArray.Bytes + 16L * count) || !r.Work(count >> 3))
					return false;

				var items = new Value[count];
				Array.Copy(o.Items, from, items, 0, count);
				return r.Return(to, Value.Of(r.MakeArray(items, count)));
			});
			Define(ArrayProto, "indexOf", (r, at, n, to) =>
			{
				JsArray o;

				if (!r.ThisArray(at, out o))
					return false;

				int found = -1;
				Value wanted = n > 0 ? r.Stack[at + 1] : Value.Undefined;

				for (int k = 0; k < o.Length && found < 0; k++)
					if (!o.Items[k].IsHole && Value.StrictEquals(ref o.Items[k], ref wanted))
						found = k;

				r.Stack[to].SetNumber(found);
				return r.Work((found < 0 ? o.Length : found) >> 2);
			});
			Define(ArrayProto, "forEach", (r, at, n, to) => r.Each(at, n, to, false));
			Define(ArrayProto, "map", (r, at, n, to) => r.Each(at, n, to, true));
			Define(ArrayProto, "join", Join);
			Define(ArrayProto, "toString", (r, at, n, to) => Join(r, at, 0, to));
		}

		bool Each(int at, int count, int to, bool collects)
		{
			JsArray o, result = null;
			JsFunction f;

			if (!ThisArray(at, out o) || !FunctionArgument(at, count, 0, out f))
				return false;

			int length = o.Length, call = m_NativeTop + 1;
			Value self = count > 1 ? Stack[at + 2] : Value.Undefined;

			if (collects)
			{
				if (!Room(JsArray.Bytes + 16L * length))
					return false;

				result = MakeArray(new Value[length], length);

				for (int k = 0; k < length; k++)
					result.Items[k].SetEmpty(Tag.Hole);
			}

			// The result is where the meter of the memory sees it, in a register before those of the call.
			m_NativeTop = call;

			for (int k = 0; k < length; k++)
			{
				if (k >= o.Length || o.Items[k].IsHole)
					continue;

				if (call + 5 > Stack.Length && !Grow(call + 5))
					return false;

				if (k == 0 || m_Used < call)
				{
					m_Used = Math.Max(m_Used, call);
					Stack[call - 1] = collects ? Value.Of(result) : Value.Undefined;
				}

				Stack[call].Set(ref self);
				Stack[call + 1].Set(ref o.Items[k]);
				Stack[call + 2].SetNumber(k);
				Stack[call + 3].Set(ref Stack[at]);

				if (!Call(f, call, 3, call) || !Work(1))
					return false;

				if (collects)
					result.Items[k].Set(ref Stack[call]);
			}

			return Return(to, collects ? Value.Of(result) : Value.Undefined);
		}

		static bool Join(Runtime r, int at, int count, int to)
		{
			JsArray o;
			string separator = ",", text;

			if (!r.ThisArray(at, out o) || count > 0 && !r.Stack[at + 1].IsUndefined && !r.ToText(ref r.Stack[at + 1], out separator))
				return false;

			return r.JoinItems(o, separator, out text) && r.Return(to, Value.Of(text));
		}

		bool JoinItems(JsArray o, string separator, out string text)
		{
			text = "";

			// An array inside itself is empty there.
			if (m_Joining.Contains(o))
				return true;

			if (!Room(24 + 8L * o.Length) || !Work(o.Length))
				return false;

			var parts = new string[o.Length];
			long length = 0;
			m_Joining.Add(o);
			bool ok = true;

			for (int k = 0; k < parts.Length && ok; k++)
			{
				ref Value item = ref Item(o, k);
				parts[k] = "";
				ok = item.IsNullish || ToText(ref item, out parts[k]);

				if (ok)
					length += parts[k].Length + separator.Length;
			}

			m_Joining.Remove(o);

			if (!ok || !RoomForText(length))
				return false;

			text = string.Join(separator, parts);
			return true;
		}

		// ---- texts and regular expressions ----

		void AddTexts()
		{
			DefineConstructor("String", StringProto, (r, at, n, to) =>
			{
				string s = "";
				return (n == 0 || r.ToText(ref r.Stack[at + 1], out s)) && r.Return(to, Value.Of(s));
			}).Constructs = false;
			Define(StringProto, "toString", (r, at, n, to) => r.Stack[at].IsText ? r.Return(to, r.Stack[at]) : r.FailType("String.prototype.toString was called on something else"));
			Define(StringProto, "valueOf", (r, at, n, to) => r.Stack[at].IsText ? r.Return(to, r.Stack[at]) : r.FailType("String.prototype.valueOf was called on something else"));
			Define(StringProto, "substring", (r, at, n, to) =>
			{
				string s;
				int from, end;

				if (!r.ThisText(at, out s) || !r.PlaceArgument(at, n, 0, 0, s.Length, false, out from) || !r.PlaceArgument(at, n, 1, s.Length, s.Length, false, out end))
					return false;

				if (from > end)
				{
					int k = from;
					from = end;
					end = k;
				}

				r.Charge(24 + 2 * (end - from));
				r.Stack[to].SetObject(Tag.String, end - from == 1 ? r.Character(s[from]) : s.Substring(from, end - from));
				return true;
			});
			Define(StringProto, "toUpperCase", (r, at, n, to) =>
			{
				string s;
				return r.ThisText(at, out s) && r.RoomForText(s.Length) && r.Work(s.Length >> 4) && r.Return(to, Value.Of(s.ToUpperInvariant()));
			});
			Define(NumberProto, "toString", (r, at, n, to) => r.Stack[at].IsNumber && (n == 0 || r.Stack[at + 1].IsUndefined) ? r.Return(to, Value.Of(r.NumberText(r.Stack[at].Number)))
				: r.FailType("Number.prototype.toString of something else, or with a radix, is not there yet"));
		}

		static bool Exec(Runtime r, int at, int count, int to)
		{
			JsObject o = r.Stack[at].Object as JsObject;
			RegExpProgram program = o != null ? o.Data as RegExpProgram : null;
			string s = "undefined";
			double last = 0;
			int[] places = null;

			if (program == null)
				return r.FailType("RegExp.prototype.exec called on something else");

			if (count > 0 && !r.ToText(ref r.Stack[at + 1], out s) || program.Global && !r.ToNumber(ref o.Slot(0), out last))
				return false;

			int from = last > 0 ? last > s.Length ? s.Length + 1 : (int)last : 0;

			if (from <= s.Length && !program.Match(r, s, from, out places))
				return false;

			if (places == null)
			{
				o.Slot(0).SetNumber(0);
				r.Stack[to].SetEmpty(Tag.Null);
				return true;
			}

			if (program.Global)
				o.Slot(0).SetNumber(places[1]);

			r.Charge(JsArray.Bytes + 80 + 40 * program.Groups);
			var items = new Value[program.Groups];

			for (int k = 0; k < items.Length; k++)
			{
				if (places[2 * k + 1] >= 0)
				{
					r.Charge(2 * (places[2 * k + 1] - places[2 * k]));
					items[k].SetObject(Tag.String, s.Substring(places[2 * k], places[2 * k + 1] - places[2 * k]));
				}
				else
					items[k].SetEmpty(Tag.Undefined);
			}

			var result = new JsArray(r.MatchShape, items, items.Length) { Slots = new Value[3] };
			result.Slot(0).SetNumber(places[0]);
			result.Slot(1).SetObject(Tag.String, s);
			result.Slot(2).SetEmpty(Tag.Undefined);
			r.Stack[to].SetObject(Tag.Array, result);
			return true;
		}
	}
}
