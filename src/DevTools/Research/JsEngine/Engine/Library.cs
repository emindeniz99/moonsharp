using System;
using System.Collections.Generic;
using System.Text;

namespace JsEngine
{
	// What the loop makes, and the part of the standard library that is there.
	sealed partial class Runtime
	{
		readonly Name NameLength, NamePrototype, NameConstructor, NameToString, NameValueOf, NameMessage, NameName;
		public readonly JsObject ObjectProto, FunctionProto, ArrayProto, SymbolProto, NumberProto, BooleanProto, RegExpProto;
		public readonly PlainObject StringProto;
		public readonly PlainObject Global;
		readonly Shape ObjectShape, FunctionShape, ArrayShape;
		readonly Dictionary<string, JsObject> m_ErrorProtos = new Dictionary<string, JsObject>();
		readonly Many<JsObject> m_Joining = new Many<JsObject>();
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
			NameValue = NameOf("value", true);

			ObjectProto = new PlainObject(new Shape(null)) { IsProto = true };
			ObjectShape = new Shape(ObjectProto);
			FunctionProto = new JsFunction { Name = "", Native = (r, at, n, to) => r.Return(to, Value.Undefined), Shape = ObjectShape, IsProto = true };
			FunctionShape = new Shape(FunctionProto);
			ArrayProto = new JsArray(ObjectShape, JsObject.None, 0) { IsProto = true };
			StringProto = (PlainObject)NewProto();
			SymbolProto = NewProto();
			NumberProto = NewProto();
			BooleanProto = NewProto();
			RegExpProto = NewProto();
			ArrayShape = new Shape(ArrayProto);
			Global = new PlainObject(ObjectShape);

			SymbolDispose = NewSymbol("Symbol.dispose");
			SymbolAsyncDispose = NewSymbol("Symbol.asyncDispose");
			SymbolIterator = NewSymbol("Symbol.iterator");
			SymbolAsyncIterator = NewSymbol("Symbol.asyncIterator");
			SymbolHasInstance = NewSymbol("Symbol.hasInstance");
			SymbolToPrimitive = NewSymbol("Symbol.toPrimitive");
			SymbolToStringTag = NewSymbol("Symbol.toStringTag");
			SymbolSpecies = NewSymbol("Symbol.species");
			SymbolIsConcatSpreadable = NewSymbol("Symbol.isConcatSpreadable");
			SymbolUnscopables = NewSymbol("Symbol.unscopables");
			SymbolMatch = NewSymbol("Symbol.match");
			SymbolMatchAll = NewSymbol("Symbol.matchAll");
			SymbolReplace = NewSymbol("Symbol.replace");
			SymbolSearch = NewSymbol("Symbol.search");
			SymbolSplit = NewSymbol("Symbol.split");

			Define(FunctionProto, NameLength, Flags.Configurable, Value.Of(0.0));
			Define(FunctionProto, NameName, Flags.Configurable, Value.Of(""));
			SetupObject();
			SetupFunction();
			SetupReflect();
			SetupProxy();
			SetupError();
			SetupArray();
			SetupSymbol();
			SetupIterator();
			SetupString();
			SetupRegExp();
			SetupNumber();
			SetupBoolean();
			SetupMath();
			SetupJson();
			SetupDate();
			SetupCollections();
			SetupIteratorHelpers();
			SetupWeakRef();
			SetupUri();
			SetupPromise();
			SetupDisposable();
			SetupGlobal();
			SetupTraces();
			SetupConsole();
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
			meter.Count(m_Matcher.Bytes);
			meter.Add(m_LastText);
			meter.Add(m_LastInput.Object);

			for (int k = 0; k < m_OpenBuilders.Count; k++)
				if (m_OpenBuilders.Items[k].Key <= m_NativeDepth)
					meter.Count(2L * m_OpenBuilders.Items[k].Value.Capacity);

			VisitJobs(meter);
			VisitWeak(meter);
			VisitModules(meter);
			VisitTimers(meter);
			meter.Count(m_HeldBytes);

			if (m_SymbolsByKey != null)
				foreach (Name symbol in m_SymbolsByKey.Values)
					meter.Add(symbol);

			VisitConsole(meter);

			foreach (ScriptVariable v in m_ScriptVariables.Values)
				meter.Add(v.Cell);
		}

		// ---- for C# outside ----

		public void Define(string name, Native native) { Method(Global, name, 0, native); }

		// file: the name of the source, for the places of errors.
		public Value Evaluate(string source, bool typeScript = false, string file = "<anonymous>")
		{
			return CallFunction(Compiler.CompileScript(this, source, typeScript, false, file), Value.Of(Global));
		}

		// The let, const and class at the top of all scripts, which are no properties of the global object.
		readonly Dictionary<string, ScriptVariable> m_ScriptVariables = new Dictionary<string, ScriptVariable>();

		// A script inside a running one, such as what eval(..) called through another name runs. Its value goes to Stack[to].
		bool EvaluateInside(string source, int to)
		{
			JsFunction f = null;
			JsError refused;

			if (!MayCompile(source))
				return false;

			try
			{
				f = Compiler.CompileScript(this, source, false, true, "<anonymous>", null, null, out refused);
			}
			catch (JsError e)
			{
				refused = e;
			}
			catch (NotSupportedException e)
			{
				return Fail("SyntaxError", e.Message);
			}

			if (refused != null)
				return !m_Stopped && FailRefused(refused); // a big integer in it can meet a limit

			return CallWith(f, Value.Of(Global), 0, default(Value), to);
		}

		public object CompilerLists; // the compiler's, from one function to the next
		// Of a small game most functions are called in its first step, and to read them twice is slower. All files together count.
		public bool HasMuchText(string source) { return (m_TextLength += source.Length) >= Parsing.ParserOptions.ShortestLateText && !WantsAll; }
		public bool WantsAll; // the code is for a file, so all of it is compiled at once
		long m_TextLength;
		WeakReference m_ParserRoom; // as long as the collector lets it be

		public Parsing.ParserRoom TakeParserRoom()
		{
			var room = m_ParserRoom != null ? (Parsing.ParserRoom)m_ParserRoom.Target : null;

			if (room == null)
				return new Parsing.ParserRoom();

			m_ParserRoom.Target = null; // another parse has its own
			return room;
		}

		public void GiveBack(Parsing.ParserRoom room)
		{
			room.Reset();

			if (m_ParserRoom == null)
				m_ParserRoom = new WeakReference(room);
			else
				m_ParserRoom.Target = room;
		}

		// The first call of a function. Its text was right when it was loaded, so it can only fail for the limits.
		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		bool CompileLate(FunctionCode code)
		{
			LateCode late = code.Late;

			if (!Room(40L * (late.Function.End - late.Function.At)))
				return false;

			try
			{
#if JSENGINE_PACKAGE
				IsPackage = late.File.Compiled != null;
#endif
				Compiler.CompileLate(this, code);
				return true;
			}
			catch (JsError e)
			{
				if (m_Stopped)
					return false;

				// It was not too deep at the start: the stack is nearly used up here.
				return e.Text != null && e.Text.IndexOf("too deep", StringComparison.Ordinal) >= 0 ? Fail("RangeError", "Maximum call stack size exceeded") : FailRefused(e);
			}
			catch (NotSupportedException e)
			{
				return Fail("SyntaxError", e.Message);
			}
#if JSENGINE_PACKAGE
			finally
			{
				IsPackage = false;
			}
#endif
		}

		// A host compiles the texts of strangers too: the limits are asked before, for the memory, and by the parser and the compiler after each piece of work, for the time.
		public bool MayCompile(string source) { return Room(TreeBytes(source)); }

		Func<bool> m_CompilesOn;
		public Func<bool> CompilesOn { get { return m_CompilesOn ?? (m_CompilesOn = () => m_IsForDebugger || Work(4096)); } }
#pragma warning disable 0649 // a finished game has no debugger
		bool m_IsForDebugger; // what somebody types at a breakpoint has no limits
#pragma warning restore 0649
		public int Compiled; // statements and expressions

		// What compiling a source takes for a while: some 80 bytes for each word and each sign.
		long TreeBytes(string source)
		{
			long bytes = 20L * source.Length;
			bool inWord = false;

			// Nobody asks for the memory: as if all were signs.
			if (m_MemoryLimit == long.MaxValue)
				return bytes + 80L * source.Length;

			foreach (char c in source.AsSpan())
			{
				bool isWord = c >= '0' && c <= '9' || (c | 32) >= 'a' && (c | 32) <= 'z';

				if (c > ' ' && !(isWord && inWord))
					bytes += 80;

				inWord = isWord;
			}

			return bytes;
		}

		// The text of a value, for C#; "[object]" if a script's toString fails.
		public string TextOf(Value v)
		{
			string text;
			StartClock();
			return (text = ToText(ref v)) != null ? text : "[object]";
		}

		// ---- what the instructions make ----

		internal JsObject NewProto() { return new PlainObject(ObjectShape) { IsProto = true }; }

		// ---- for Library/*.cs: what a script finds ----

		internal JsFunction Method(JsObject o, string name, int length, Native native) { return Method(o, NameOf(name, true), name, length, native); }

		// The same for a symbol, or with other flags.
		internal JsFunction Method(JsObject o, Name key, string name, int length, Native native, Flags flags = Flags.Writable | Flags.Configurable)
		{
			var f = new JsFunction { Native = native, Name = name, Length = length };
			Define(o, key, flags, Value.Of(f));
			return f;
		}

		internal void Getter(JsObject o, string name, Native getter, Native setter = null) { Getter(o, NameOf(name, true), name, getter, setter); }

		internal void Getter(JsObject o, Name key, string name, Native getter, Native setter = null)
		{
			Value on = Value.Of(o), get = Value.Of(new JsFunction { Native = getter, Name = "get " + name });
			Value set = setter == null ? Value.Undefined : Value.Of(new JsFunction { Native = setter, Name = "set " + name, Length = 1 });
			DefineAccessors(ref on, key, ref get, ref set, Flags.Configurable);
		}

		// A global function that new can call, with proto as its prototype.
		internal JsFunction Constructor(string name, int length, JsObject proto, Native native)
		{
			JsFunction f = Method(Global, name, length, native);
			f.Constructs = true;
			Define(PropertiesOf(f), NamePrototype, Flags.None, Value.Of(proto));
			Define(proto, NameConstructor, Flags.Writable | Flags.Configurable, Value.Of(f));
			return f;
		}

		JsFunction MakeClosure(FunctionCode code, int bp, Cell[] cells, JsFunction outer)
		{
			Charge(JsFunction.Bytes + 32 + 8 * code.Captures.Length);
			var f = new JsFunction { Code = code };
			Capture[] captures = code.Captures;

#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD
			if (code.Living != null)
				code.Living.Add(f);
#endif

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

			captures = code.Values;

			if (captures.Length > 0)
			{
				Charge(24 + 16 * captures.Length);
				var values = new Value[captures.Length];

				for (int k = 0; k < values.Length; k++)
					values[k].Set(ref (captures[k].From == CaptureFrom.Value ? ref Stack[bp + captures[k].Index] : ref outer.Values[captures[k].Index]));

				f.Values = values;
			}

			if (code.Kind == Parsing.FunctionKind.Arrow)
				f.Home = outer.Home;

			return f;
		}

		FunctionCode CodeFor(FunctionCode code, Dictionary<Name, Name> names)
		{
			if (names == null)
				return code;

			FunctionCode own = code.With(names);
			Charge(own.CopiedBytes);
			return own;
		}

		// The class c, which extends R(heritage), into Stack[to].
		bool MakeClass(FunctionCode function, ClassCode c, int bp, Cell[] cells, int heritage, int to, bool hasPrivate)
		{
			Dictionary<Name, Name> names = null;

			if (hasPrivate)
			{
				if (c.WasMade)
				{
					names = new Dictionary<Name, Name>();

					foreach (Name old in c.Privates)
						names[old] = new Name(null, old.Description, unchecked(old.Hash + ++m_SymbolCount * (int)2654435769), true);

					foreach (Name old in c.Privates)
						names[old].Brand = old.Brand != null ? names[old.Brand] : null;

					Charge(100 + 90 * names.Count);
				}

				c.WasMade = true;
				Stack[to + 1] = names != null ? Value.Of(Tag.Literal, names) : Value.Undefined;
			}

			JsFunction outer = m_Frames[m_FrameCount - 1].Function;
			JsFunction f = MakeClosure(CodeFor(function.Functions[c.Constructor], names), bp, cells, outer);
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
						return FailType("Class extends value " + Shortened(TextOf(parent)) + " is not a constructor or null");

					if (!Get(ref parent, NamePrototype, to))
						return false;

					above = ObjectOf(ref Stack[to]);

					if (above == null && !Stack[to].Is(Tag.Null))
						return FailType("Class extends value does not have valid prototype property " + TextOf(Stack[to]));

					SetPrototype(f, ObjectOf(ref parent));
				}

				SetPrototype(proto, above);
			}

			for (int k = 0; k < c.Names.Length; k++)
				AddMethod(c.Statics[k] ? f : proto, names != null && c.Names[k].IsPrivate ? names[c.Names[k]] : c.Names[k], MakeClosure(CodeFor(function.Functions[c.Functions[k]], names), bp, cells, outer), c.Kinds[k], Flags.None);

			Stack[to].SetObject(Tag.Function, f);
			return true;
		}

		void AddMethod(JsObject target, Name name, JsFunction f, MemberKind kind, Flags enumerable)
		{
			Value member = Value.Of(f), none = Value.Undefined, on = Value.Of(target);
			f.Home = target;

			if (kind == MemberKind.Method)
				Define(target, name, (name.IsPrivate ? Flags.None : Flags.Writable) | Flags.Configurable | enumerable, member);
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

			// With more names than shapes have in common the shape belongs to this one object, and the next one needs its own.
			if (s.IsOwn)
			{
				Charge(80 * s.Count);
				return s;
			}

			return literal.Shape = s;
		}

		// The first argument of a tag: the same object each time that place in the source runs.
		public Value TemplateObject(string[] cooked, string[] raw)
		{
			var a = new Value[cooked.Length];
			var b = new Value[raw.Length];

			for (int k = 0; k < a.Length; k++)
			{
				a[k] = cooked[k] == null ? Value.Undefined : Value.Of(cooked[k]);
				b[k] = Value.Of(raw[k]);
			}

			JsArray made = MakeArray(a, a.Length), written = MakeArray(b, b.Length);
			Define(made, NameOf("raw", true), Flags.None, Value.Of(written));
			Restrict(written, Flags.Enumerable);
			Restrict(made, Flags.Enumerable);
			return Value.Of(made);
		}

		internal JsArray MakeArray(Value[] items, int count)
		{
			return new JsArray(ArrayShape, items, count);
		}

		// The end of the items, which begin at a, or -1.
		int SpreadItems(int a)
		{
			// A list that the compiler made of f(...a, b) is one.
			if (m_Frames[m_FrameCount - 1].Function.Code.Code[m_Pc - 1].C != 2 && !ToList(a))
				return -1;

			JsArray o = (JsArray)Stack[a].Object;

			if (!Work(o.Length >> 2) || a + o.Length + 1 > Stack.Length && !Grow(a + o.Length + 1))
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

		// ---- for Library/*.cs: arguments, results, registers ----

		// count registers after everything in use, for the rest of a library function, all undefined. A call into a script can use those after them.
		internal bool Reserve(int count, out int at)
		{
			at = m_NativeTop;

			if (at + count > Stack.Length && !Grow(at + count))
				return false;

			for (int k = 0; k < count; k++)
				Stack[at + k].SetEmpty(Tag.Undefined);

			m_NativeTop = at + count;
			m_Used = Math.Max(m_Used, m_NativeTop);
			return true;
		}

		// The same where it stands, for who writes into no argument: a Value that goes from hand to hand is a write barrier for each hand.
		ref Value ArgumentAt(int at, int count, int k)
		{
			if (k < count)
				return ref Stack[at + 1 + k];

			m_Missing.SetEmpty(Tag.Undefined);
			return ref m_Missing;
		}

		Value m_Missing;

		internal Value Argument(int at, int count, int k) { return k < count ? Stack[at + 1 + k] : Value.Undefined; }

		// The C# object behind this: `Data` of a Map, a Date ..
		bool ThisData<T>(int at, string what, out T data) where T : class
		{
			data = Stack[at].IsObject ? ((PlainObject)Stack[at].Object).Data as T : null;
			return data != null || FailType(what + " was called on something else");
		}

		internal bool Return(int to, Value v)
		{
			Stack[to].Set(ref v);
			return true;
		}

		// Without a Value in between, whose reference would be one store more.
		internal bool Return(int to, string s)
		{
			Stack[to].SetObject(Tag.String, s);
			return true;
		}

		internal bool Return(int to, JsObject o)
		{
			Stack[to].SetObject(o.Kind == ObjectKind.Array ? Tag.Array : o.Kind == ObjectKind.Function ? Tag.Function : Tag.Object, o);
			return true;
		}

		internal bool Return(int to, double d)
		{
			Stack[to].SetNumber(d);
			return true;
		}

		internal bool Return(int to, bool b)
		{
			Stack[to].SetBoolean(b);
			return true;
		}

		internal bool NumberArgument(int at, int count, int k, out double d)
		{
			if (k < count)
			{
				ref Value v = ref Stack[at + 1 + k];

				if (!v.IsNumber)
					return ToNumber(ref v, out d);

				d = v.Number;
				return true;
			}

			d = double.NaN;
			return true;
		}

		// Without its fraction; 0 for one that is missing or no number.
		bool WholeArgument(int at, int count, int k, out double d)
		{
			d = 0;

			if (k < count)
			{
				ref Value v = ref Stack[at + 1 + k];

				if (v.IsNumber && (int)v.Number == v.Number)
				{
					d = v.Number;
					return true;
				}

				if (!ToNumber(ref v, out d))
					return false;
			}

			d = double.IsNaN(d) ? 0 : Math.Truncate(d);
			return true;
		}

		// A place between 0 and length; with fromEnd negative ones count from the end.
		bool PlaceArgument(int at, int count, int k, int missing, int length, bool fromEnd, out int place)
		{
			double d;
			place = missing;

			if (k >= count)
				return true;

			ref Value v = ref Stack[at + 1 + k];

			// Most are whole numbers.
			if (v.IsNumber && (int)v.Number == v.Number)
			{
				place = (int)v.Number;

				if (fromEnd && place < 0)
					place += length;

				place = place >= length ? length : place > 0 ? place : 0;
				return true;
			}

			if (Stack[at + 1 + k].IsUndefined)
				return true;

			if (!WholeArgument(at, count, k, out d))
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

		// These give null when the error is there.
		string ThisText(int at)
		{
			ref Value v = ref Stack[at];

			if (v.IsString)
				return (string)v.Object;

			if (!v.IsNullish)
				return ToText(ref v);

			FailType("String.prototype." + NativeName(at) + " called on null or undefined");
			return null;
		}

		JsFunction FunctionArgument(int at, int count, int k)
		{
			if (k < count && Stack[at + 1 + k].IsFunction)
				return (JsFunction)Stack[at + 1 + k].Object;

			FailType((k >= count ? "undefined" : Described(ref Stack[at + 1 + k])) + " is not a function");
			return null;
		}

		JsObject ObjectArgument(int at, int count, int k)
		{
			JsObject o = k < count ? ObjectOf(ref Stack[at + 1 + k]) : null;

			if (o == null)
				FailType(k >= count || Stack[at + 1 + k].IsNullish ? "Cannot convert undefined or null to object" : NativeName(at) + " called on non-object");

			return o;
		}
	}
}
