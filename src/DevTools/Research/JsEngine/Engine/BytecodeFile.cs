using System;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using JsEngine.Parsing;

namespace JsEngine
{
	// Reads a file with compiled code, for one runtime: ../Bytecode.md. A function is read at its first call (Runtime.Prepare); its head is there when the function around it is.
	//
	// Nothing in the file is believed. An index that is too large is an exception of .NET, which the border to C# makes a JsException of (Engine.Outside). Looked at here is what no such exception
	// would show: how large something becomes, and that code goes back only where the limits count it.
	sealed class BytecodeFile : CodeFile
	{
		readonly Runtime m_Runtime;
		readonly byte[] m_Bytes;
		readonly int m_Kind, m_FileAt, m_LinesAt, m_SourceText;
		readonly int[] m_Texts; // where each begins, and where the last one ends
		readonly int[] m_Starts, m_Inner; // of each function: its record, and the first of the functions in it, which end where those of the next one begin
		readonly Name[] m_Names; // of the texts that somebody asked for
		readonly Name[] m_Privates;
		readonly int[] m_Lowest = new int[Bytecode.Kinds.Length], m_Sizes = new int[Bytecode.Kinds.Length]; // what an operand of each kind can be, in the function that is read
		char[] m_Characters = new char[64];
		string m_Source;
		int m_At, m_CellCount;
		bool m_HasFailed; // Error of the runtime says why: a limit

		public readonly string Name;

		static readonly Instr[] s_NoCode = new Instr[0];
		static readonly EvalSite[] s_NoSites = new EvalSite[0];

		public bool IsModule { get { return (m_Kind & Bytecode.IsModule) != 0; } }
		public bool IsText { get { return (m_Kind & Bytecode.IsText) != 0; } }
		public bool IsTypeScript { get { return (m_Kind & Bytecode.IsTypeScript) != 0; } }
		public JsBytecode Parts { get { return (JsBytecode)m_Bytes[7]; } }

		public static int VersionOf(byte[] bytes)
		{
			return bytes.Length > Bytecode.Header && BitConverter.ToInt32(bytes, 0) == Bytecode.Magic ? bytes[4] | bytes[5] << 8 : -1;
		}

		// name: of a module, else null: the one in the file.
		public BytecodeFile(Runtime runtime, byte[] bytes, string name)
		{
			int version = VersionOf(bytes);

			if (version < 0)
				throw new DamagedException((name ?? "This") + " is no bytecode");

			if (version != Bytecode.Version)
				throw new DamagedException((name ?? "This") + " is bytecode of version " + version + ", and this engine reads version " + Bytecode.Version + ": compile it again, or give the engine the text");

			if (BitConverter.ToInt32(bytes, 8) != bytes.Length || BitConverter.ToUInt64(bytes, 12) != Bytecode.HashOf(bytes))
				throw new DamagedException("The bytecode" + (name != null ? " of " + name : "") + " is damaged: its hash is another one");

			m_Runtime = runtime;
			m_Bytes = bytes;
			m_Kind = bytes[6];

			if ((m_Kind & Bytecode.HasBigIntegers) != 0 && runtime.BigInts == null)
				throw new DamagedException((name ?? "This") + " has big integers, and the engine does not: JsLibrary.BigIntegers in EngineOptions.Libraries (" + Library.BigInts.Missing + ")");

			m_At = Bytecode.Header;
			runtime.CountOnly(bytes.Length >> 5);
			m_Texts = new int[Count(12) + 1];
			m_Names = new Name[m_Texts.Length - 1];

			for (int k = 0; k < m_Names.Length; k++)
				m_Texts[k] = Number();

			// From lengths to places.
			for (int k = 0; k < m_Texts.Length; k++)
			{
				int length = m_Texts[k];
				m_Texts[k] = m_At;
				m_At += length;

				if (m_At < 0 || m_At > bytes.Length)
					throw Damaged();
			}

			m_Starts = new int[Count(8)];
			m_Inner = new int[m_Starts.Length + 1];
			int next = Math.Min(1, m_Starts.Length), deep = 0, end = next;

			for (int k = 0; k < m_Starts.Length; k++)
			{
				m_Starts[k] = Number();
				m_Inner[k] = next;

				if (k == end)
				{
					deep++;
					end = next;
				}

				// Each function stands after the one that has it, so no function has itself.
				if (k >= next || deep > Bytecode.MostDeep)
					throw Damaged();

				next += Number();

				if (next < 0 || next > m_Starts.Length)
					throw Damaged();
			}

			m_Inner[m_Starts.Length] = next;

			if (next != m_Starts.Length)
				throw Damaged();

			Name = Text(Number());
			Name = name ?? Name;
			m_SourceText = Number() - 1;

			if (m_SourceText >= m_Names.Length)
				throw Damaged();

			m_Privates = new Name[Count(8)];

			for (int k = 0; k < m_Privates.Length; k++)
			{
				string text = Text(Number());
				m_Privates[k] = new Name(null, text, text.GetHashCode() + k, true);
			}

			for (int k = 0; k < m_Privates.Length; k++)
			{
				int brand = Number();
				m_Privates[k].Brand = brand > 0 ? m_Privates[brand - 1] : null;
			}

			int start = Number();
			m_FileAt = m_At;
			start += m_At;

			for (int k = 0; k < m_Starts.Length; k++)
			{
				int length = m_Starts[k];
				m_Starts[k] = start;
				start += length;

				if (start < 0 || start > bytes.Length)
					throw Damaged();
			}

			m_LinesAt = start;
		}

		// ---- the parts of a file ----

		DamagedException Damaged() { return new DamagedException("The bytecode" + (Name != null ? " of " + Name : "") + " is damaged"); }

		int Number()
		{
			int b = m_Bytes[m_At++];
			return b < 128 ? b : More(b);
		}

		int More(int b)
		{
			int n = b & 127;

			for (int shift = 7; shift < 35; shift += 7)
			{
				b = m_Bytes[m_At++];
				n |= (b & 127) << shift;

				if (b < 128)
					break;
			}

			return b < 128 && n >= 0 ? n : throw Damaged();
		}

		static int Signed(int n) { return n >> 1 ^ -(n & 1); }

		// How many of something follow, each with a byte at least; `size` bytes of memory for each are asked for.
		int Count(int size)
		{
			int n = Number();

			if (n > m_Bytes.Length - m_At)
				throw Damaged();

			m_Runtime.Charge((int)Math.Min(24 + (long)n * size, int.MaxValue));
			return n;
		}

		string Characters(int text)
		{
			int at = m_Texts[text], end = m_Texts[text + 1], length = 0;

			if (end - at > m_Characters.Length)
				m_Characters = new char[Math.Max(end - at, 2 * m_Characters.Length)];

			char[] to = m_Characters;
			byte[] bytes = m_Bytes;

			while (at < end)
			{
				int c = bytes[at++];

				if (c >= 128)
					c = c < 224 ? (c & 31) << 6 | bytes[at++] & 63 : (c & 15) << 12 | (bytes[at++] & 63) << 6 | bytes[at++] & 63;

				to[length++] = (char)c;
			}

			m_Runtime.Charge(24 + 2 * length);
			return new string(to, 0, length);
		}

		Name NameAt(int text) { return m_Names[text] ?? (m_Names[text] = m_Runtime.NameOf(Characters(text), true)); }

		string Text(int text) { return NameAt(text).Text; }

		string TextOrNull()
		{
			int text = Number();
			return text > 0 ? Text(text - 1) : null;
		}

		// The name of a property, or a #name.
		Name AnyName()
		{
			int n = Number();
			return (n & 1) == 0 ? NameAt(n >> 1) : m_Privates[n >> 1];
		}

		Name[] AnyNames()
		{
			var all = new Name[Count(8)];

			for (int k = 0; k < all.Length; k++)
				all[k] = AnyName();

			return all;
		}

		public bool IsPackage; // a module of CommonJS
		public Action<FunctionCode> Seen; // or null; ModuleSource.Compiled
		public override string Importer { get { return IsModule || IsPackage ? Name : ""; } }

		public override string Source
		{
			get
			{
				if (m_Source == null && m_SourceText >= 0)
				{
					m_Source = Characters(m_SourceText);
					m_Characters = new char[64];
				}

				return m_Source;
			}
		}

		// Whether it was compiled from this text, whose string it takes then.
		public bool IsOf(string text)
		{
			if (m_SourceText < 0)
				return false;

			int at = m_Texts[m_SourceText], end = m_Texts[m_SourceText + 1], k = 0;
			byte[] bytes = m_Bytes;
			ReadOnlySpan<byte> all = bytes, letters = MemoryMarshal.AsBytes(text.AsSpan());

			// Four letters of ASCII at a time, which nearly all are. Not a span of ulong: they are not aligned, which some processors do not take.
			while (at < end)
			{
				for (; k + 4 <= text.Length && at + 4 <= end; k += 4, at += 4)
				{
					ulong c4 = BinaryPrimitives.ReadUInt64LittleEndian(letters.Slice(2 * k));

					if ((c4 & 0xFF80FF80FF80FF80) != 0)
						break;

					c4 = (c4 | c4 >> 8) & 0x0000FFFF0000FFFF;

					if ((uint)(c4 | c4 >> 16) != BinaryPrimitives.ReadUInt32LittleEndian(all.Slice(at)))
						break;
				}

				// Up to where the next four can be ASCII again.
				for (int stop = k + 4; k < stop && k < text.Length && at < end; k++)
				{
					int c = bytes[at++];

					if (c >= 128)
						c = c < 224 ? (c & 31) << 6 | bytes[at++] & 63 : (c & 15) << 12 | (bytes[at++] & 63) << 6 | bytes[at++] & 63;

					if (c != text[k])
						return false;
				}

				if (k == text.Length)
					break;
			}

			if (k != text.Length || at != end)
				return false;

			m_Source = text;
			return true;
		}

		public static bool IsTextOnly(byte[] bytes) { return (bytes[6] & Bytecode.IsText) != 0; }

		public override void LineOf(int position, out int line, out int column)
		{
			line = column = 0;

			if (Parts == JsBytecode.Code)
				return;

			if (Source != null)
			{
				Places.LineOf(Source, position, out line, out column);
				return;
			}

			try
			{
				m_At = m_LinesAt;
				int start = 0;
				line = 1;

				for (int more = Number(); more > 0; more--)
				{
					int next = start + Number();

					if (next > position)
						break;

					start = next;
					line++;
				}

				column = position - start + 1;
			}
			catch (Exception)
			{
				line = 0;
			}
		}

		// Null if the file has none.
		public int[] LineStarts()
		{
			if (Parts != JsBytecode.Places)
				return null;

			m_At = m_LinesAt;
			var starts = new int[Count(4)];

			for (int k = 0; k < starts.Length; k++)
				starts[k] = Number() + (k > 0 ? starts[k - 1] : 0);

			return starts;
		}

		public override void Visit(MemoryMeter meter)
		{
			meter.Count(200 + m_Bytes.Length + 4 * m_Texts.Length + 8 * m_Names.Length + 8 * m_Starts.Length + 2 * m_Characters.Length);
			meter.Add(m_Source);
		}

		// ---- what the file itself has ----

		// The function of the file, read. Null: a limit.
		FunctionCode Top(int cells)
		{
			m_CellCount = cells;
			FunctionCode code = Head(0, null);
			code.IsTop = true;
			code.Name = IsModule ? Name : "";
			return Read(code, true) ? code : null;
		}

		// As Compiler.CompileScript. Null: a limit.
		public JsFunction Script()
		{
			m_At = m_FileAt;
			var record = new ScriptRecord { Names = new string[Count(8)] };
			record.Kinds = new VariableKind[record.Names.Length];

			for (int k = 0; k < record.Names.Length; k++)
			{
				record.Names[k] = Text(Number());
				record.Kinds[k] = (VariableKind)Number();
			}

			record.Cells = new string[Count(16)];

			for (int k = 0; k < record.Cells.Length; k++)
				record.Cells[k] = Text(Number());

			FunctionCode code = Top(record.Cells.Length);

			if (code == null)
				return null;

			code.Record = record;
			var added = new Many<ScriptVariable>();

			for (int k = 0; k < record.Names.Length; k++)
			{
				VariableKind kind = record.Kinds[k];
				bool isGlobal = kind == VariableKind.Var || kind == VariableKind.Function;
				m_Runtime.CheckDeclaration(record.Names[k], isGlobal);

				if (!isGlobal)
					added.Add(new ScriptVariable
					{
						Variable = new Variable { Name = record.Names[k], Kind = kind, Captured = true, IsExternal = true, NeedsCheck = true }, IsConstant = kind == VariableKind.Const,
						Cell = new Cell { Value = Value.Of(Tag.Hole, null) }
					});
			}

			var cells = new Cell[record.Cells.Length];

			for (int k = 0; k < cells.Length; k++)
			{
				ScriptVariable other = null;

				for (int j = 0; j < added.Count && other == null; j++)
					if (added[j].Variable.Name == record.Cells[k])
						other = added[j];

				if (other == null && !m_Runtime.FindScriptVariable(record.Cells[k], out other))
					throw new DamagedException(Name + " was compiled after a script that declares '" + record.Cells[k] + "', and no script of this engine does");

				cells[k] = other.Cell;
			}

			m_Runtime.Declare(added);
			return new JsFunction { Code = code, Cells = cells, Name = "" };
		}

		// As Compiler.CompileModule. False: a limit.
		public bool Into(Module module)
		{
			m_At = m_FileAt;

			for (int count = Count(50); count > 0; count--)
			{
				module.Requests.Add(Text(Number()));
				module.Types.Add(TextOrNull());
			}

			module.Cells = new ModuleImport[Count(60)];

			for (int k = 0; k < module.Cells.Length; k++)
				module.Cells[k] = Import(module);

			for (int count = Count(60); count > 0; count--)
				module.Checks.Add(Import(module));

			for (int count = Count(100); count > 0; count--)
			{
				string name = Text(Number());
				module.Exports[name] = Import(module);
			}

			for (int count = Count(8); count > 0; count--)
				module.Stars.Add(Number());

			module.Code = Top(module.Cells.Length);
			return module.Code != null;
		}

		ModuleImport Import(Module module)
		{
			var i = new ModuleImport { From = Number() - 1, Name = TextOrNull(), Own = TextOrNull() };
			int bits = Number();
			i.StartsEmpty = (bits & 1) != 0;
			i.IsMeta = (bits & 2) != 0;
			i.At = Number();
			return i.From < module.Requests.Count ? i : throw Damaged();
		}

		// ---- functions ----

		// What a closure needs of the function; the rest comes at its first call.
		FunctionCode Head(int index, FunctionCode outer)
		{
			m_At = m_Starts[index];
			m_Runtime.Charge(400);
			string name = TextOrNull();
			int bits = Number(), kind = Number(), parameters = Number(), registers = Number();
			var code = new FunctionCode
			{
				From = this, Index = index, IsUnread = true, File = Name, Name = name, Kind = (FunctionKind)kind, Parameters = parameters, FrameSize = registers, Length = Number(), PlainCount = -1,
				HasRest = (bits & Bytecode.HasRest) != 0, RestOnStack = (bits & Bytecode.RestOnStack) != 0, ArgumentsStay = (bits & Bytecode.ArgumentsStay) != 0, Strict = (bits & Bytecode.Strict) != 0, IsAsync = (bits & Bytecode.Async) != 0,
				IsGenerator = (bits & Bytecode.Generator) != 0, HasPlainArguments = (bits & Bytecode.PlainArguments) != 0, Arguments = Number() - 1, Generator = Number() - 1, Start = Number(),
				Code = s_NoCode, Sites = s_NoSites, Names = Array.Empty<Name>(), K = Array.Empty<Value>(), Functions = Array.Empty<FunctionCode>(), Caches = Array.Empty<PropertyCache>(), Handlers = Array.Empty<Handler>(),
				Objects = Array.Empty<ObjectLiteral>(), Patterns = Array.Empty<PatternCode>(), Classes = Array.Empty<ClassCode>(),
			};

			if ((bits & Bytecode.StrictPlaces) != 0)
				code.StrictPlaces = Array.Empty<int>(); // the body has them

			int length = Number();
			code.End = length > 0 ? code.Start + length - 1 : 0;
			code.IsConstructor = code.Kind == FunctionKind.Function && code.Generator < 0 || code.Kind >= FunctionKind.Constructor;

			if (registers > short.MaxValue + 1 || parameters + (code.HasRest ? 1 : 0) >= registers || code.Arguments >= registers || code.Generator >= registers || code.Generator < 0 && (code.IsAsync || code.IsGenerator)
				|| code.ArgumentsStay && (code.HasRest || code.RestOnStack || code.Arguments >= 0 || code.Generator >= 0))
				throw Damaged();

			code.Captures = Captures(outer == null ? 0 : outer.Index == 0 ? m_CellCount : outer.Captures.Length, outer);
			code.Values = Captures(outer == null ? 0 : outer.Values.Length, outer);
			code.BodyAt = m_At;
			return code;
		}

		// Each from a register of the function around it, or one of what that has captured itself.
		Capture[] Captures(int captured, FunctionCode outer)
		{
			int count = Count(8);

			if (count == 0)
				return Array.Empty<Capture>();

			var all = new Capture[count];

			for (int k = 0; k < count; k++)
			{
				int n = Number();
				all[k].From = (CaptureFrom)(n & 3);
				all[k].Index = n >> 2;

				if (outer == null || n >> 2 >= (all[k].From == CaptureFrom.Cells ? captured : outer.FrameSize))
					throw Damaged();
			}

			return all;
		}

		// The rest of the function. asks: false when it is over a limit. Else the next check of the limits finds that.
		public override bool Read(FunctionCode code, bool asks)
		{
			m_At = code.BodyAt;
			int count = Number(), constants = Number(), names = Number(), objects = Number(), patterns = Number(), classes = Number(), handlers = Number();
			int first = m_Inner[code.Index], inner = m_Inner[code.Index + 1] - first, made = 0;

			if (count > ushort.MaxValue || Math.Max(Math.Max(constants, names), Math.Max(Math.Max(objects, patterns), Math.Max(classes, inner))) > short.MaxValue
				|| (long)count + constants + names + objects + patterns + classes + handlers > m_Bytes.Length - m_At)
				throw Damaged();

			long bytes = 8L * count + 16L * constants + 48L * names + 160L * objects + 280L * (patterns + classes) + 16L * handlers; // as FunctionCode.Visit counts them once they are there
			m_Runtime.CountOnly(count + inner);

			if (asks && !m_Runtime.Room(bytes))
				return false;

			if (!asks)
				m_Runtime.Charge((int)bytes);

			var k = new Value[constants];
			m_HasFailed = false;

			for (int j = 0; j < k.Length && !m_HasFailed; j++)
				Constant(ref k[j], 0);

			if (m_HasFailed)
				return false;

			code.K = k;
			code.Names = new Name[names];
			code.Caches = new PropertyCache[names];

			for (int j = 0; j < names; j++)
				code.Names[j] = AnyName();

			code.Objects = new ObjectLiteral[objects];

			for (int j = 0; j < objects; j++)
				code.Objects[j] = new ObjectLiteral { Keys = AnyNames() };

			code.Patterns = new PatternCode[patterns];

			for (int j = 0; j < patterns; j++)
				code.Patterns[j] = Pattern(code.FrameSize);

			code.Classes = new ClassCode[classes];

			for (int j = 0; j < classes; j++)
				code.Classes[j] = Class();

			code.Handlers = new Handler[handlers];

			for (int j = 0; j < handlers; j++)
			{
				var h = new Handler { From = Number() };
				h.To = h.From + Number();
				h.Target = h.To + Number(); // never before the end of what it is for: an error in a loop of a handler alone would never count
				h.Register = Number();
				code.Handlers[j] = h;

				if (h.Target < 0 || h.Target > count || h.Register >= code.FrameSize)
					throw Damaged();
			}

			if (code.StrictPlaces != null)
			{
				code.StrictPlaces = new int[Count(4)];

				for (int j = 0; j < code.StrictPlaces.Length; j++)
					code.StrictPlaces[j] = Number();
			}

			m_Lowest[Bytecode.RegisterOrConstant] = -constants;
			m_Lowest[Bytecode.RegisterOrConstant + 1] = -1;
			m_Lowest[Bytecode.RegisterOrConstant + 2] = short.MinValue;
			Array.Clear(m_Sizes, 0, m_Sizes.Length);
			m_Sizes[Bytecode.Register] = code.FrameSize;
			m_Sizes[2] = constants;
			m_Sizes[3] = constants + 1;
			m_Sizes[4] = inner;
			m_Sizes[5] = classes;
			m_Sizes[6] = objects;
			m_Sizes[7] = patterns;
			m_Sizes[8] = code.Index == 0 ? m_CellCount : code.Captures.Length;
			m_Sizes[9] = code.Values.Length;
			m_Sizes[10] = short.MaxValue;
			m_Sizes[11] = 3;
			m_Sizes[12] = code.FrameSize + 1;
			m_Sizes[Bytecode.RegisterOrConstant] = constants + code.FrameSize;
			m_Sizes[Bytecode.RegisterOrConstant + 1] = code.FrameSize + 1;
			m_Sizes[Bytecode.RegisterOrConstant + 2] = 1 << 16;
			m_Sizes[Bytecode.Jump] = m_Sizes[Bytecode.Forward] = count;
			m_Sizes[Bytecode.NameOf] = names;
			var all = new Instr[count];
			int cache = 0;

			for (int pc = 0; pc < all.Length; pc++)
			{
				ref Instr i = ref all[pc];
				int op = m_Bytes[m_At++], form = Bytecode.Forms[op], most = form >> 15;

				if (form < 0)
					throw Damaged();

				i.Op = (Op)op;

				if ((form & 31) != 0)
					i.A = (short)Operand(form & 31, pc, ref cache);

				if ((form >> 5 & 31) != 0)
					i.B = (short)Operand(form >> 5 & 31, pc, ref cache);

				if ((form >> 10 & 31) != 0)
					i.C = (short)Operand(form >> 10 & 31, pc, ref cache);

				if (most != 0)
				{
					i.N = (sbyte)m_Bytes[m_At++];

					if (most != Bytecode.AnyN && (uint)i.N > (uint)most)
						throw Damaged();
				}

				switch (i.Op)
				{
					// The loop asks for their memory only at the next jump or call. Compiled code has filled each of the registers by an instruction.
					case Op.NewArray:
					case Op.AddItems:
					case Op.HandOver:
					case Op.MapArguments:
						made += i.C;
						break;
					case Op.NewObject:
						made += code.Objects[i.C].Keys.Length;
						break;
					case Op.KnownCall:
					case Op.MakeArguments:
						// Those of `arguments` look at the stack under the frame.
						if (!code.ArgumentsStay && (i.Op == Op.MakeArguments || i.N == 3 || i.N >= 5 && i.N <= 7) || i.N == 6 && i.B >= code.FrameSize)
							throw Damaged();

						break;
					case Op.Unpack:
						if (code.Patterns[i.B].After <= pc)
							throw Damaged();

						break;
				}
			}

			if (made > 4 * count + 64)
				throw Damaged();

			code.PlacesAt = m_At;
			code.Code = all;
			var functions = new FunctionCode[inner];

			for (int j = 0; j < inner; j++)
				functions[j] = Head(first + j, code);

			code.Functions = functions;
			code.IsPlain = !code.HasRest && !code.RestOnStack && !code.ArgumentsStay && code.Arguments < 0;
			code.PlainCount = code.IsPlain ? code.Parameters : -1;
			code.IsUnread = false;

			if (Seen != null)
				Seen(code);

			return true;
		}

		int Operand(int kind, int pc, ref int cache)
		{
			int n = Number();

			if (kind >= Bytecode.FirstSigned)
			{
				n = Signed(n);

				if (kind == Bytecode.NameOf)
				{
					n += cache;
					cache = n + 1;
				}
				else if (kind >= Bytecode.Jump)
				{
					if (n <= 0 && kind == Bytecode.Forward)
						throw Damaged();

					n += pc;
				}
			}

			return (uint)(n - m_Lowest[kind]) < (uint)m_Sizes[kind] ? n : throw Damaged();
		}

		PatternCode Pattern(int registers)
		{
			int count = Count(16);
			var pattern = new PatternCode { Registers = new int[count >> 1], Keys = (count & 1) != 0 ? new Name[count >> 1] : null };

			for (int k = 0; k < pattern.Registers.Length; k++)
			{
				pattern.Registers[k] = Number() - 1;

				if (pattern.Registers[k] >= registers)
					throw Damaged();

				if (pattern.Keys != null)
					pattern.Keys[k] = AnyName();
			}

			pattern.After = Number();
			return pattern;
		}

		ClassCode Class()
		{
			var c = new ClassCode { Name = TextOrNull(), Constructor = Number(), Init = Number() - 1, Names = AnyNames() };
			c.Functions = new int[c.Names.Length];
			c.Kinds = new MemberKind[c.Names.Length];
			c.Statics = new bool[c.Names.Length];

			for (int k = 0; k < c.Names.Length; k++)
			{
				int n = Number();
				c.Statics[k] = (n & 1) != 0;
				c.Kinds[k] = (MemberKind)(n >> 1 & 3);
				c.Functions[k] = n >> 3;
			}

			c.Privates = AnyNames();

			if (c.Privates.Length == 0)
				c.Privates = null;

			return c;
		}

		// v is a new one. How many values it has, those inside too.
		int Constant(ref Value v, int deep)
		{
			int kind = Number();

			switch (kind)
			{
				case Bytecode.Undefined: v.SetEmpty(Tag.Undefined); return 1;
				case Bytecode.Null: v.SetEmpty(Tag.Null); return 1;
				case Bytecode.True: v.SetBoolean(true); return 1;
				case Bytecode.False: v.SetBoolean(false); return 1;
				case Bytecode.Hole: v.SetEmpty(Tag.Hole); return 1;
				case Bytecode.Whole: v.SetNumber(Signed(Number())); return 1;
				case Bytecode.Text: v.SetObject(Tag.String, Text(Number())); return 1;
				case Bytecode.GlobalObject: v = Value.Of(m_Runtime.Global); return 1;
				case Bytecode.Decorator: v = Value.Of(m_Runtime.Decorator); return 1;
				case Bytecode.PrivateName: v.SetObject(Tag.Symbol, m_Privates[Number()]); return 1;
				case Bytecode.Double:
					{
						double d = BitConverter.ToDouble(m_Bytes, m_At);
						m_At += 8;
						v.SetNumber(double.IsNaN(d) ? double.NaN : d); // the bits of another one can be a tag
						return 1;
					}
				case Bytecode.Ones:
					v.SetNumber(-1);
					v.Object = "~";
					return 1;
				case Bytecode.BigInteger:
					{
						bool isNegative = Number() != 0;
						BigInt n = m_Runtime.BigInts.Read(Text(Number()));
						m_HasFailed |= n == null;
						v.SetObject(Tag.BigInt, n == null || !isNegative ? n : n.Long != null ? new BigInt(n.Long, true) : new BigInt(n.High, n.Low, true));
						return 1;
					}
				case Bytecode.Expression:
					{
						Pattern p;
						string source = Text(Number()), flags = Text(Number());
						m_HasFailed |= !m_Runtime.MakePattern(source, flags, out p);
						v.SetObject(Tag.Literal, p);
						return 1;
					}
				case Bytecode.Member:
					{
						int bits = Number(), name = Number();
						v.SetObject(Tag.Literal, new DecoratedMember { Kind = (DecoratedKind)(bits >> 1), IsStatic = (bits & 1) != 0, Private = name > 0 ? m_Privates[name - 1] : null });
						return 1;
					}
				case Bytecode.Template:
					{
						var raw = new string[Count(50)];
						var cooked = new string[raw.Length];

						for (int k = 0; k < raw.Length; k++)
						{
							raw[k] = Text(Number());
							cooked[k] = TextOrNull();
						}

						v = m_Runtime.TemplateObject(cooked, raw);
						return 1;
					}
				case Bytecode.Literal:
					{
						bool isObject = Number() != 0;
						var d = new DataLiteral { Count = 1 };

						if (deep > Bytecode.MostDeep)
							throw Damaged();

						if (isObject)
							d.Object = new ObjectLiteral { Keys = AnyNames() };

						d.Items = new Value[isObject ? d.Object.Keys.Length : Count(16)];

						for (int k = 0; k < d.Items.Length; k++)
							d.Count += Constant(ref d.Items[k], deep + 1);

						v.SetObject(Tag.Literal, d);
						return d.Count;
					}
				default:
					throw Damaged();
			}
		}

		// The places of the instructions, which nobody wants until there is an error, also outside of the call that made it. So these two never fail: a file that is wrong has no places.
		public override byte[] PlacesOf(FunctionCode code)
		{
			if (Parts == JsBytecode.Code || code.IsUnread)
				return Array.Empty<byte>();

			try
			{
				m_At = code.PlacesAt;
				var places = new byte[Count(1)];
				Array.Copy(m_Bytes, m_At, places, 0, places.Length);
				return Places.AreIn(places, Source != null ? Source.Length : int.MaxValue) ? places : Array.Empty<byte>();
			}
			catch (Exception)
			{
				return Array.Empty<byte>();
			}
		}

		// All functions, for BytecodeWriter: also those that nobody has called yet.
		public static void ReadAll(Runtime runtime, FunctionCode code)
		{
			if (code.IsUnread)
				code.From.Read(code, false);

			if (code.Late != null)
				Compiler.CompileLate(runtime, code);

			foreach (FunctionCode inner in code.Functions)
				ReadAll(runtime, inner);
		}
	}
}
