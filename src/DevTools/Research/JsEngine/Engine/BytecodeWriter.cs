using System;
using System.Collections.Generic;
using JsEngine.Parsing;

namespace JsEngine
{
	// Writes compiled code as a file: ../Bytecode.md. It goes through everything twice: the first time to see which texts there are, so that those that come most often get the shortest numbers.
	sealed class BytecodeWriter
	{
		sealed class Entry
		{
			public string Text;
			public int Uses, First, Number;
		}

		readonly Runtime m_Runtime;
		readonly JsBytecode m_Parts;
		readonly bool m_IsModule;
		readonly string m_Name;
		readonly Dictionary<string, Entry> m_Texts = new Dictionary<string, Entry>(StringComparer.Ordinal);
		readonly List<Name> m_Privates = new List<Name>();
		Rows<byte> m_Bytes = new Rows<byte>();

		// module: null for a script.
		public static byte[] Write(Runtime runtime, FunctionCode top, Module module, JsBytecode parts)
		{
			if (top.Debug != null || top.Living != null)
				throw new InvalidOperationException("The code of an engine with a debugger or HotReload cannot be saved: compile it in one without");

			if (top.From != null && top.From.Parts < parts)
				throw new InvalidOperationException("The script came from a file that has less in it: " + top.From.Parts);

			BytecodeFile.ReadAll(top);
			return new BytecodeWriter(runtime, top, module != null, parts).Write(top, module);
		}

		// The text itself, for a script with eval.
		public static byte[] WriteText(string source, string name, bool isModule)
		{
			return new BytecodeWriter(null, null, isModule, JsBytecode.Source, name).Write(null, null, source);
		}

		BytecodeWriter(Runtime runtime, FunctionCode top, bool isModule, JsBytecode parts, string name = null)
		{
			m_Runtime = runtime;
			m_Parts = parts;
			m_IsModule = isModule;
			m_Name = name ?? top.File;
		}

		// ---- bytes ----

		void Number(int n)
		{
			for (; (uint)n > 127; n = (int)((uint)n >> 7))
				m_Bytes.Add((byte)(n | 128));

			m_Bytes.Add((byte)n);
		}

		void Signed(int n) { Number(n << 1 ^ n >> 31); }

		void Fixed(ulong n, int bytes)
		{
			for (int k = 0; k < bytes; k++)
				m_Bytes.Add((byte)(n >> 8 * k));
		}

		void Append(Rows<byte> other)
		{
			for (int k = 0; k < other.Count; k++)
				m_Bytes.Add(other.Items[k]);
		}

		int NumberOf(string text)
		{
			Entry e;

			if (!m_Texts.TryGetValue(text, out e))
				m_Texts[text] = e = new Entry { Text = text, First = m_Texts.Count };

			e.Uses++;
			return e.Number;
		}

		void Text(string text) { Number(NumberOf(text)); }

		void TextOrNull(string text) { Number(text == null ? 0 : NumberOf(text) + 1); }

		int PrivateNumber(Name name)
		{
			int k = m_Privates.IndexOf(name);

			if (k >= 0)
				return k;

			m_Privates.Add(name);
			k = m_Privates.Count - 1;

			if (name.Brand != null)
				PrivateNumber(name.Brand);

			return k;
		}

		void AnyName(Name name) { Number(name.IsPrivate ? PrivateNumber(name) << 1 | 1 : NumberOf(name.Text) << 1); }

		void AnyNames(Name[] names)
		{
			Number(names.Length);

			foreach (Name name in names)
				AnyName(name);
		}

		// ---- the file ----

		byte[] Write(FunctionCode top, Module module, string text = null)
		{
			// Those in one function stand together.
			var functions = new List<FunctionCode>();

			if (top != null)
				functions.Add(top);

			for (int k = 0; k < functions.Count; k++)
				functions.AddRange(functions[k].Functions);

			string source = text ?? (m_Parts == JsBytecode.Source ? top.Source : null);
			Body(functions, module, source);
			var texts = new List<Entry>(m_Texts.Values);
			texts.Sort((a, b) => a.Uses != b.Uses ? b.Uses.CompareTo(a.Uses) : a.First.CompareTo(b.First));

			for (int k = 0; k < texts.Count; k++)
				texts[k].Number = k;

			Rows<byte> body = Body(functions, module, source);
			m_Bytes = new Rows<byte>();
			Fixed(Bytecode.Magic, 4);
			Fixed(Bytecode.Version, 2);
			Fixed((m_IsModule ? Bytecode.IsModule : 0u) | (text != null ? Bytecode.IsText : 0u) | (Engine.IsTypeScript(m_Name) ? Bytecode.IsTypeScript : 0u) | (HasBigIntegers(functions) ? Bytecode.HasBigIntegers : 0u), 1);
			Fixed((ulong)m_Parts, 1);
			Fixed(0, 12);
			Number(texts.Count);

			foreach (Entry e in texts)
				Number(e.Text.Length << 1 | (IsWide(e.Text) ? 1 : 0));

			foreach (Entry e in texts)
			{
				int bytes = IsWide(e.Text) ? 2 : 1;

				foreach (char c in e.Text)
					Fixed(c, bytes);
			}

			Append(body);
			byte[] file = m_Bytes.ToArray();
			BitConverter.GetBytes(file.Length).CopyTo(file, 8);
			BitConverter.GetBytes(Bytecode.HashOf(file)).CopyTo(file, 12);
			return file;
		}

		static bool IsWide(string s)
		{
			foreach (char c in s)
				if (c > 255)
					return true;

			return false;
		}

		static bool HasBigIntegers(List<FunctionCode> functions)
		{
			foreach (FunctionCode f in functions)
				foreach (Value v in f.K)
					if (v.Is(Tag.BigInt))
						return true;

			return false;
		}

		// Everything after the texts.
		Rows<byte> Body(List<FunctionCode> functions, Module module, string source)
		{
			m_Bytes = new Rows<byte>();
			var ends = new int[functions.Count];

			for (int k = 0; k < ends.Length; k++)
			{
				Function(functions[k], k == 0);
				ends[k] = m_Bytes.Count;
			}

			Rows<byte> records = m_Bytes, file = m_Bytes = new Rows<byte>();

			if (module != null)
				ModuleRecord(module);
			else if (ends.Length > 0)
				Script((ScriptRecord)functions[0].Record);

			m_Bytes = new Rows<byte>();
			Number(ends.Length);

			for (int k = 0; k < ends.Length; k++)
			{
				Number(ends[k] - (k > 0 ? ends[k - 1] : 0));
				Number(functions[k].Functions.Length);
			}

			Text(m_Name);
			TextOrNull(source);
			Number(m_Privates.Count);

			foreach (Name name in m_Privates)
				Text(name.Description);

			foreach (Name name in m_Privates)
				Number(name.Brand == null ? 0 : m_Privates.IndexOf(name.Brand) + 1);

			Number(file.Count);
			Append(file);
			Append(records);

			if (m_Parts == JsBytecode.Places)
				Lines(functions[0]);

			return m_Bytes;
		}

		void Lines(FunctionCode top)
		{
			int[] starts = top.From != null ? top.From.LineStarts() : null;

			if (starts == null)
				starts = Places.Lines(top.Source);

			Number(starts.Length);

			for (int k = 0; k < starts.Length; k++)
				Number(starts[k] - (k > 0 ? starts[k - 1] : 0));
		}

		void Script(ScriptRecord record)
		{
			Number(record.Names.Length);

			for (int k = 0; k < record.Names.Length; k++)
			{
				Text(record.Names[k]);
				Number((int)record.Kinds[k]);
			}

			Number(record.Cells.Length);

			foreach (string name in record.Cells)
				Text(name);
		}

		void ModuleRecord(Module m)
		{
			Number(m.Requests.Count);

			for (int k = 0; k < m.Requests.Count; k++)
			{
				Text(m.Requests[k]);
				TextOrNull(m.Types[k]);
			}

			Number(m.Cells.Length);

			foreach (ModuleImport i in m.Cells)
				Import(i);

			Number(m.Checks.Count);

			foreach (ModuleImport i in m.Checks)
				Import(i);

			Number(m.Exports.Count);

			foreach (KeyValuePair<string, ModuleImport> one in m.Exports)
			{
				Text(one.Key);
				Import(one.Value);
			}

			Number(m.Stars.Count);

			foreach (int star in m.Stars)
				Number(star);
		}

		void Import(ModuleImport i)
		{
			Number(i.From + 1);
			TextOrNull(i.Name);
			TextOrNull(i.Own);
			Number((i.StartsEmpty ? 1 : 0) | (i.IsMeta ? 2 : 0));
			Number(m_Parts == JsBytecode.Code ? 0 : i.At);
		}

		// ---- functions ----

		void Function(FunctionCode f, bool isTop)
		{
			TextOrNull(isTop ? null : f.Name);
			Number((f.HasRest ? Bytecode.HasRest : 0) | (f.RestOnStack ? Bytecode.RestOnStack : 0) | (f.Strict ? Bytecode.Strict : 0) | (f.IsAsync ? Bytecode.Async : 0) | (f.IsGenerator ? Bytecode.Generator : 0)
				| (f.HasPlainArguments ? Bytecode.PlainArguments : 0));
			Number((int)f.Kind);
			Number(f.Parameters);
			Number(f.FrameSize);
			Number(f.Length);
			Number(f.Arguments + 1);
			Number(f.Generator + 1);
			Number(m_Parts == JsBytecode.Code ? 0 : f.Start);
			Number(m_Parts == JsBytecode.Source && f.End > 0 ? f.End - f.Start + 1 : 0);
			Captures(f.Captures);
			Captures(f.Values);

			Number(f.Code.Length);
			Number(f.K.Length);
			Number(f.Names.Length);
			Number(f.Objects.Length);
			Number(f.Patterns.Length);
			Number(f.Classes.Length);
			Number(f.Handlers.Length);

			for (int k = 0; k < f.K.Length; k++)
				if (m_IsModule && IsFileName(f, k))
					Number(Bytecode.FileName);
				else
					Constant(ref f.K[k]);

			foreach (Name name in f.Names)
				AnyName(name);

			foreach (ObjectLiteral o in f.Objects)
				AnyNames(o.Keys);

			foreach (PatternCode p in f.Patterns)
			{
				Number(p.Registers.Length << 1 | (p.Keys != null ? 1 : 0));

				for (int k = 0; k < p.Registers.Length; k++)
				{
					Number(p.Registers[k] + 1);

					if (p.Keys != null)
						AnyName(p.Keys[k]);
				}

				Number(p.After);
			}

			foreach (ClassCode c in f.Classes)
			{
				TextOrNull(c.Name);
				Number(c.Constructor);
				Number(c.Init + 1);
				AnyNames(c.Names);

				for (int k = 0; k < c.Names.Length; k++)
					Number((c.Statics[k] ? 1 : 0) | (int)c.Kinds[k] << 1 | c.Functions[k] << 3);

				AnyNames(c.Privates ?? Array.Empty<Name>());
			}

			foreach (Handler h in f.Handlers)
			{
				Number(h.From);
				Number(h.To - h.From);
				Number(h.Target - h.To);
				Number(h.Register);
			}

			int cache = 0;

			for (int pc = 0; pc < f.Code.Length; pc++)
				Instruction(f.Code[pc], pc, ref cache);

			if (m_Parts == JsBytecode.Code)
				return;

			byte[] places = f.Places;
			Number(places.Length);

			foreach (byte b in places)
				m_Bytes.Add(b);
		}

		void Captures(Capture[] all)
		{
			Number(all.Length);

			foreach (Capture c in all)
				Number(c.Index << 2 | (int)c.From);
		}

		// The name of the module in import(), which is another one when somebody loads the file under another name. The same text can be a constant of the script besides: then it is a text.
		static bool IsFileName(FunctionCode f, int constant)
		{
			bool found = false;

			if (!f.K[constant].IsText)
				return false;

			foreach (Instr i in f.Code)
			{
				int form = Bytecode.Forms[(int)i.Op];

				if (i.Op == Op.Import && i.C == ~constant)
					found = true;
				else if (form != Bytecode.Refused && (IsConstant(form & 31, i.A, constant) || IsConstant(form >> 5 & 31, i.B, constant) || IsConstant(form >> 10 & 31, i.C, constant)))
					return false;
			}

			return found;
		}

		static bool IsConstant(int kind, int operand, int constant)
		{
			return kind == Bytecode.RegisterOrConstant ? operand == ~constant : (kind == Bytecode.SomeConstant || kind == Bytecode.SomeConstant + 1) && operand == constant;
		}

		void Instruction(Instr i, int pc, ref int cache)
		{
			int form = Bytecode.Forms[(int)i.Op], most = form >> 15;

			if (form == Bytecode.Refused || most != Bytecode.AnyN && (uint)i.N > (uint)most)
				throw new InvalidOperationException("Bytecode.Table does not know " + i.Op + " with N " + i.N);

			m_Bytes.Add((byte)i.Op);
			Operand(form & 31, i.A, pc, i.Op, ref cache);
			Operand(form >> 5 & 31, i.B, pc, i.Op, ref cache);
			Operand(form >> 10 & 31, i.C, pc, i.Op, ref cache);

			if (most != 0)
				m_Bytes.Add((byte)i.N);
		}

		void Operand(int kind, int n, int pc, Op op, ref int cache)
		{
			if (kind == 0 ? n != 0 && op != Op.Closure : kind < Bytecode.FirstSigned && n < 0 || kind == Bytecode.Forward && (n & 0xffff) <= pc)
				throw new InvalidOperationException("Bytecode.Table does not know the operand " + n + " of " + op + " at " + pc);

			if (kind == Bytecode.NameOf)
			{
				Signed(n - cache);
				cache = n + 1;
			}
			else if (kind == Bytecode.Jump || kind == Bytecode.Forward)
				Signed((n & 0xffff) - pc);
			else if (kind >= Bytecode.FirstSigned)
				Signed(n);
			else if (kind > 0)
				Number(n);
		}

		void Constant(ref Value v)
		{
			switch (v.Type)
			{
				case Tag.Number:
					{
						double d = v.Number;

						if (v.Object != null)
							Number(Bytecode.Ones);
						else if (d == (int)d && !(d == 0 && 1 / d < 0) && Math.Abs(d) < 1 << 30)
						{
							Number(Bytecode.Whole);
							Signed((int)d);
						}
						else
						{
							Number(Bytecode.Double);
							Fixed((ulong)BitConverter.DoubleToInt64Bits(d), 8);
						}
					}
					break;
				case Tag.Undefined: Number(Bytecode.Undefined); break;
				case Tag.Null: Number(Bytecode.Null); break;
				case Tag.Hole: Number(Bytecode.Hole); break;
				case Tag.Boolean: Number(v.IsTrue ? Bytecode.True : Bytecode.False); break;
				case Tag.String:
					Number(Bytecode.Text);
					Text((string)v.Object);
					break;
				case Tag.Symbol:
					Number(Bytecode.PrivateName);
					Number(PrivateNumber((Name)v.Object));
					break;
				case Tag.BigInt:
					{
						string digits;
						m_Runtime.BigInts.ToText((BigInt)v.Object, 16, out digits);
						Number(Bytecode.BigInteger);
						Number(digits[0] == '-' ? 1 : 0);
						Text("0x" + digits.TrimStart('-'));
					}
					break;
				case Tag.Array: // the only one that the compiler makes
					{
						var cooked = (JsArray)v.Object;
						var raw = (JsArray)cooked.Slot(cooked.Shape.Find(m_Runtime.NameOf("raw", true))).Object;
						Number(Bytecode.Template);
						Number(cooked.Length);

						for (int k = 0; k < cooked.Length; k++)
						{
							Text((string)raw.Items[k].Object);
							TextOrNull((string)cooked.Items[k].Object);
						}
					}
					break;
				case Tag.Literal when v.Object is Pattern p:
					Number(Bytecode.Expression);
					Text(p.Program.Source);
					Text(p.Flags);
					break;
				case Tag.Literal when v.Object is DecoratedMember m:
					Number(Bytecode.Member);
					Number((int)m.Kind << 1 | (m.IsStatic ? 1 : 0));
					Number(m.Private != null ? PrivateNumber(m.Private) + 1 : 0);
					break;
				case Tag.Literal when v.Object is DataLiteral d:
					Number(Bytecode.Literal);
					Number(d.Object != null ? 1 : 0);

					if (d.Object != null)
						AnyNames(d.Object.Keys);
					else
						Number(d.Items.Length);

					for (int k = 0; k < d.Items.Length; k++)
						Constant(ref d.Items[k]);

					break;
				default:
					if (v.Object == m_Runtime.Global)
						Number(Bytecode.GlobalObject);
					else if (v.Object == m_Runtime.Decorator)
						Number(Bytecode.Decorator);
					else
						throw new InvalidOperationException("Bytecode has no constant for " + v.Type);

					break;
			}
		}
	}
}
