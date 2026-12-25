using System;
using System.Collections.Generic;
using System.Text;
using JavaScriptRegExp;

namespace JsEngine
{
	// A compiled pattern: the constant of a literal, and the Data of a RegExp object.
	sealed class Pattern : ObjectPart, IHeld
	{
		public override ObjectKind Kind { get { return ObjectKind.RegExp; } }
		public readonly RegExpProgram Program;
		public readonly string Flags, Asked; // in the order of the flags property, and as they were given
		public readonly bool Moves; // g or y: lastIndex counts
		public Shape Groups; // of the object with the named groups

		public Pattern(string source, string flags)
		{
			Program = new RegExpProgram(source, flags);
			Asked = flags;
			RegExpFlags all = Program.Flags;
			Moves = (all & (RegExpFlags.Global | RegExpFlags.Sticky)) != 0;
			Flags = "";

			for (int k = 0; k < 8; k++)
				if (((int)all & 1 << k) != 0)
					Flags += "dgimsuvy"[k];
		}

		public void Visit(MemoryMeter meter)
		{
			meter.Count(300 + 4 * (Program.Code.Length + Program.Data.Length));
			meter.Add(Program.Source);
			meter.Add(Groups);
		}

		public bool Has(RegExpFlags flag) { return (Program.Flags & flag) != 0; }
	}

	// Regular expressions: the engine is that of ../JavaScriptRegExp/Engine. The methods for match, replace, search, split and test have a short way for an
	// object that a script changed nothing of, and the way of the standard, by the properties exec, flags and lastIndex, for the others. Shorter than the
	// standard: split and matchAll of a class that extends RegExp do not call its constructor.
	sealed partial class Runtime : IRegExpHost
	{
		// A step of the matcher is as much as so many instructions; it counts that many steps before it asks.
		const int StepWork = 4, StepTurn = 1024;
		int m_StepTurn; // fewer for a pattern so long that one step can run through thousands of instructions

		readonly RegExpMatcher m_Matcher = new RegExpMatcher();
		static readonly string[] None = new string[0];
		Shape m_RegExpShape, m_MatchShape, m_IndicesShape, m_RegExpProtoShape;
		Name NameLastIndex, NameExec, NameFlags, NameIndex, NameGroups;
		int m_ExecSlot, m_FlagsSlot, m_ConstructorSlot, m_SpeciesSlot;
		JsFunction m_RegExp, m_Match, m_MatchAll, m_Search;
		object m_Species;
		object m_Exec, m_Flags;

		static readonly Func<int, bool, bool> s_IsNewerName = (c, start) =>
		{
			CharSet set;
			List<int[]> strings;
			return RegExpProgram.Properties.Find(start ? "ID_Start" : "ID_Continue", null, false, out set, out strings) && set.Contains(c);
		};

		void SetupRegExp()
		{
			RegExpUnicode.Use();
			Parsing.Lexer.IsNewerName = s_IsNewerName;
			m_Matcher.Host = this;
			NameLastIndex = NameOf("lastIndex", true);
			NameExec = NameOf("exec", true);
			NameFlags = NameOf("flags", true);
			NameIndex = NameOf("index", true);
			NameGroups = NameOf("groups", true);
			m_RegExpShape = new Shape(RegExpProto).With(NameLastIndex, Flags.Writable);
			m_IndicesShape = ArrayShape.With(NameGroups);
			m_MatchShape = ArrayShape.With(NameIndex).With(NameOf("input", true)).With(NameGroups);

			JsFunction constructor = Constructor("RegExp", 2, RegExpProto, NewRegExp);
			Method(PropertiesOf(constructor), "escape", 1, (r, at, n, to) => n > 0 && r.Stack[at + 1].IsText ? r.Escape(Rope.TextOf(r.Stack[at + 1].Object), to) : r.FailType("Input is not a string"));

			Method(RegExpProto, "exec", 1, (r, at, n, to) =>
			{
				JsObject o;
				string s;
				bool found;

				if ((o = r.ThisRegExp(at, "exec")) == null || (s = r.TextArgument(at, n, 0)) == null || !r.Exec(o, s, out found))
					return false;

				if (found)
					return r.Return(to, r.MakeMatch((Pattern)o.Data, s));

				r.Stack[to].SetEmpty(Tag.Null);
				return true;
			});
			Method(RegExpProto, "test", 1, (r, at, n, to) =>
			{
				string s;
				bool found;

				if (!r.Stack[at].HasProperties)
					return r.FailType("Method RegExp.prototype.test called on incompatible receiver " + r.TextOf(r.Stack[at]));

				if ((s = r.TextArgument(at, n, 0)) == null)
					return false;

				if (r.IsUntouched(ref r.Stack[at]))
				{
					if (!r.Exec((JsObject)r.Stack[at].Object, s, out found))
						return false;
				}
				else
				{
					int c;

					if (!r.Reserve(2, out c))
						return false;

					r.Stack[c].Set(ref r.Stack[at]);

					if (!r.ExecOf(c, s, c + 1))
						return false;

					found = !r.Stack[c + 1].Is(Tag.Null);
				}

				r.Stack[to].SetBoolean(found);
				return true;
			});
			m_Match = Method(RegExpProto, SymbolMatch, "[Symbol.match]", 1, (r, at, n, to) => r.PatternMethod(at, n, to, "@@match"));
			m_MatchAll = Method(RegExpProto, SymbolMatchAll, "[Symbol.matchAll]", 1, (r, at, n, to) => r.PatternMethod(at, n, to, "@@matchAll"));
			m_Search = Method(RegExpProto, SymbolSearch, "[Symbol.search]", 1, (r, at, n, to) => r.PatternMethod(at, n, to, "@@search"));
			Method(RegExpProto, SymbolReplace, "[Symbol.replace]", 2, (r, at, n, to) => r.PatternMethod(at, n, to, "@@replace"));
			Method(RegExpProto, SymbolSplit, "[Symbol.split]", 2, (r, at, n, to) => r.PatternMethod(at, n, to, "@@split"));
			Getter(constructor, SymbolSpecies, "[Symbol.species]", (r, at, n, to) => r.Return(to, r.Stack[at]));
			Method(RegExpProto, "toString", 0, (r, at, n, to) =>
			{
				int c;
				string source, flags;

				if (!r.Stack[at].HasProperties)
					return r.FailType("Method RegExp.prototype.toString called on incompatible receiver " + r.TextOf(r.Stack[at]));

				return r.Reserve(1, out c) && r.GetText(at, r.NameOf("source", true), c, out source) && r.GetText(at, r.NameFlags, c, out flags) && r.Return(to, "/" + source + "/" + flags);
			});
			Method(RegExpProto, "compile", 2, (r, at, n, to) =>
			{
				JsObject o;
				Pattern p;

				if ((o = r.ThisRegExp(at, "compile")) == null)
					return false;

				Value source = r.Argument(at, n, 0), flags = r.Argument(at, n, 1);
				var from = (source.Object as JsObject)?.Data as Pattern;

				if (from != null && !flags.IsUndefined)
					return r.FailType("Invalid flags supplied to RegExp constructor");

				if (from != null ? !r.MakePattern(from.Program.Source, from.Flags, out p) : !r.MakePattern(source, flags, out p))
					return false;

				o.Data = p;
				return r.SetLastIndex(o, 0) && r.Return(to, r.Stack[at]);
			});

			Getter(RegExpProto, "flags", (r, at, n, to) => r.ReadFlags(at, to));
			Getter(RegExpProto, "source", (r, at, n, to) => r.Stack[at].Object is JsObject o && o.Data is Pattern p ? r.Return(to, SourceText(p.Program.Source))
				: r.Stack[at].Object == r.RegExpProto ? r.Return(to, "(?:)") : r.FailType("RegExp.prototype.source getter called on non-RegExp object"));

			for (int k = 0; k < s_FlagNames.Length; k++)
			{
				var flag = (RegExpFlags)(1 << k);
				string name = s_FlagNames[k];
				Getter(RegExpProto, name, (r, at, n, to) => r.Stack[at].Object is JsObject o && o.Data is Pattern p ? r.Return(to, p.Has(flag))
					: r.Stack[at].Object == r.RegExpProto ? r.Return(to, Value.Undefined) : r.FailType("RegExp.prototype." + name + " getter called on non-RegExp object"));
			}

			m_RegExpProtoShape = RegExpProto.Shape;
			m_ExecSlot = m_RegExpProtoShape.Find(NameExec);
			m_FlagsSlot = m_RegExpProtoShape.Find(NameFlags);
			m_ConstructorSlot = m_RegExpProtoShape.Find(NameConstructor);
			m_RegExp = constructor;
			m_SpeciesSlot = m_RegExp.Shape.Find(SymbolSpecies);
			m_Species = m_RegExp.Slot(m_SpeciesSlot).Object;
			m_Exec = RegExpProto.Slot(m_ExecSlot).Object;
			m_Flags = RegExpProto.Slot(m_FlagsSlot).Object;

			for (int k = 0; k < s_FlagNames.Length; k++)
				m_FlagGetters[k] = RegExpProto.Slot(m_RegExpProtoShape.Find(NameOf(s_FlagNames[k], true))).Object;

			SetupRegExpStatics();
			m_SpeciesSlot = m_RegExp.Shape.Find(SymbolSpecies);
		}

		static readonly string[] s_FlagNames = { "hasIndices", "global", "ignoreCase", "multiline", "dotAll", "unicode", "unicodeSets", "sticky" };
		readonly object[] m_FlagGetters = new object[8];
		int m_FlagsEpoch = -1;

		// Whether the getters of the flags are those of the library; the prototype has the names that it had.
		bool HasPlainFlags()
		{
			if (m_FlagsEpoch == Epoch)
				return true;

			for (int k = 0; k < s_FlagNames.Length; k++)
				if (RegExpProto.Slot(m_RegExpProtoShape.Find(NameOf(s_FlagNames[k], true))).Object != m_FlagGetters[k])
					return false;

			m_FlagsEpoch = Epoch;
			return true;
		}

		// The flags as a text: each is asked by its property, which a class can have changed.
		bool ReadFlags(int at, int to)
		{
			Value self = Stack[at];
			string flags = "";
			int c;

			if (!self.HasProperties)
				return FailType("RegExp.prototype.flags getter called on non-object " + TextOf(self));

			if (IsUntouched(ref self))
				return Return(to, ((Pattern)((JsObject)self.Object).Data).Flags);

			if (!Reserve(1, out c))
				return false;

			for (int k = 0; k < s_FlagNames.Length; k++)
			{
				if (!Get(ref self, NameOf(s_FlagNames[k], true), c))
					return false;

				if (Stack[c].Truthy)
					flags += "dgimsuvy"[k];
			}

			return Return(to, flags);
		}

		// Set(o, "lastIndex", v, true)
		bool SetLastIndex(JsObject o, double at)
		{
			if ((o.Shape.FlagsOf(0) & Flags.Writable) == 0)
				return FailType("Cannot assign to read only property 'lastIndex' of object '[object RegExp]'");

			o.Slot(0).SetNumber(at);
			return true;
		}

		// Nothing that the methods ask for is other than it was: no property of its own, no other prototype, exec or flags.
		bool IsUntouched(ref Value v)
		{
			return v.IsObject && ((JsObject)v.Object).Shape == m_RegExpShape && RegExpProto.Shape == m_RegExpProtoShape
				&& ReferenceEquals(RegExpProto.Slot(m_ExecSlot).Object, m_Exec) && ReferenceEquals(RegExpProto.Slot(m_FlagsSlot).Object, m_Flags) && HasPlainFlags();
		}

		// Whether the constructor of an untouched object is RegExp, and RegExp[Symbol.species] what it was.
		bool MakesPlainCopies()
		{
			return ReferenceEquals(RegExpProto.Slot(m_ConstructorSlot).Object, m_RegExp) && m_RegExp.Shape.Find(SymbolSpecies) == m_SpeciesSlot && ReferenceEquals(m_RegExp.Slot(m_SpeciesSlot).Object, m_Species);
		}

		// Symbol.match decides, then what it is.
		bool IsRegExp(Value v, out bool result)
		{
			int c;
			result = false;

			if (!v.HasProperties)
				return true;

			if (!Reserve(1, out c) || !Get(ref v, SymbolMatch, c))
				return false;

			result = Stack[c].IsUndefined ? ((JsObject)v.Object).Data is Pattern : Stack[c].Truthy;
			return true;
		}

		// The text of the k-th argument; "undefined" when there is none.
		string TextArgument(int at, int count, int k)
		{
			return k >= count ? "undefined" : ToText(ref Stack[at + 1 + k]);
		}

		JsObject ThisRegExp(int at, string method)
		{
			var o = Stack[at].Object as JsObject;

			if (o != null && o.Data is Pattern)
				return o;

			FailType("Method RegExp.prototype." + method + " called on incompatible receiver " + (Stack[at].HasProperties ? "[object Object]" : TextOf(Stack[at])));
			return null;
		}

		// ---- making one ----

		JsObject MakeRegExp(Pattern pattern)
		{
			Charge(PlainObject.Bytes);
			var o = new PlainObject(m_RegExpShape) { Data = pattern };
			o.Make(1);
			o.Slot(0).SetNumber(0);
			return o;
		}

		static bool NewRegExp(Runtime r, int at, int count, int to)
		{
			Value source = r.Argument(at, count, 0), flags = r.Argument(at, count, 1);
			bool isCall = r.NewTarget == null, isPattern;
			int c;
			Pattern p;

			if (!r.IsRegExp(source, out isPattern) || !r.Reserve(2, out c))
				return false;

			// RegExp(r) is r.
			if (isCall && isPattern && flags.IsUndefined)
			{
				if (!r.Get(ref source, r.NameConstructor, c))
					return false;

				if (r.Stack[c].Object == r.m_RegExp)
					return r.Return(to, source);
			}

			var from = (source.Object as JsObject)?.Data as Pattern;

			if (from != null)
			{
				source = Value.Of(from.Program.Source);
				flags = flags.IsUndefined ? Value.Of(from.Flags) : flags;
			}
			else if (isPattern)
			{
				if (!r.Get(ref source, r.NameOf("source", true), c) || flags.IsUndefined && !r.Get(ref source, r.NameFlags, c + 1))
					return false;

				source = r.Stack[c];
				flags = flags.IsUndefined ? r.Stack[c + 1] : flags;
			}

			return r.MakePattern(source, flags, out p) && r.Return(to, r.MakeRegExp(p));
		}

		bool MakePattern(Value source, Value flags, out Pattern p)
		{
			string text = "", letters = "";
			p = null;
			return (source.IsUndefined || (text = ToText(ref source)) != null) && (flags.IsUndefined || (letters = ToText(ref flags)) != null) && MakePattern(text, letters, out p);
		}

		// The last short patterns: scripts write new RegExp("\\b" + word) into a loop, and load a file again.
		readonly Pattern[] m_Patterns = new Pattern[512];

		public Pattern PatternOf(string source, string flags)
		{
			ref Pattern known = ref m_Patterns[Names.HashOf(source) & (m_Patterns.Length - 1)];

			if (known != null && known.Program.Source == source && known.Asked == flags)
				return known;

			var p = new Pattern(source, flags);

			if (source.Length + p.Program.Code.Length + p.Program.Data.Length < 1000)
				known = p;

			return p;
		}

		// For a pattern that a script makes. The compiled program is up to some 40 bytes for a character.
		bool MakePattern(string source, string flags, out Pattern p)
		{
			p = null;

			if (!Room(400 + 40L * source.Length) || !Work(100 + 4 * source.Length))
				return false;

			try
			{
				p = PatternOf(source, flags);
			}
			catch (RegExpSyntaxException e)
			{
				return Fail("SyntaxError", e.Message == "Invalid regular expression flags" ? "Invalid flags supplied to RegExp constructor '" + flags + "'" : e.Message);
			}

			// Classes like \p{L} in it are many numbers.
			return Room(4L * (p.Program.Code.Length + p.Program.Data.Length)) && Work(p.Program.Cost >> 2);
		}

		// What a literal with this pattern would have between its slashes.
		static string SourceText(string source)
		{
			if (source.Length == 0)
				return "(?:)";

			StringBuilder text = null;
			bool inClass = false;

			for (int k = 0; k < source.Length; k++)
			{
				char c = source[k];
				string other = c == '\n' ? "\\n" : c == '\r' ? "\\r" : c == '\u2028' ? "\\u2028" : c == '\u2029' ? "\\u2029" : c == '/' && !inClass ? "\\/" : null;

				if (c == '\\' && k + 1 < source.Length)
				{
					// A backslash before the end of a line: the escape has one already.
					char next = source[k + 1];

					if (next != '\n' && next != '\r' && next != '\u2028' && next != '\u2029')
					{
						text?.Append(c).Append(next);
						k++;
						continue;
					}

					other = "";
				}
				else if (c == '[')
					inClass = true;
				else if (c == ']')
					inClass = false;

				if (other != null && text == null)
					text = new StringBuilder(source, 0, k, source.Length + 16);

				if (other != null)
					text.Append(other);
				else
					text?.Append(c);
			}

			return text == null ? source : text.ToString();
		}

		// White space and line ends, as trim and \s have them.
		static bool IsSpace(char c)
		{
			return c == ' ' || c >= 9 && c <= 13 || c >= 0xA0 && (c == 0xA0 || c == 0x1680 || c >= 0x2000 && c <= 0x200A || c == 0x2028 || c == 0x2029 || c == 0x202F || c == 0x205F || c == 0x3000 || c == 0xFEFF);
		}

		// RegExp.escape
		bool Escape(string s, int to)
		{
			if (!RoomForText(6L * s.Length))
				return false;

			var text = new StringBuilder(s.Length + 8);

			for (int k = 0; k < s.Length; k++)
			{
				char c = s[k];

				if (k == 0 && (c >= '0' && c <= '9' || (c | 32) >= 'a' && (c | 32) <= 'z') || c < 128 && ",-=<>#&!%:;@~'`\"".IndexOf(c) >= 0 || c == ' ' || c == '\u00A0')
					text.Append("\\x").Append(((int)c).ToString("x2"));
				else if (c < 128 && "^$\\.*+?()[]{}|/".IndexOf(c) >= 0)
					text.Append('\\').Append(c);
				else if (c >= 9 && c <= 13)
					text.Append('\\').Append("tnvfr"[c - 9]);
				else if (IsSpace(c) || char.IsSurrogate(c) && !(char.IsHighSurrogate(c) && k + 1 < s.Length && char.IsLowSurrogate(s[k + 1])) && !(char.IsLowSurrogate(c) && k > 0 && char.IsHighSurrogate(s[k - 1])))
					text.Append("\\u").Append(((int)c).ToString("x4"));
				else
					text.Append(c);
			}

			return Work(s.Length >> 1) && Return(to, text.ToString());
		}

		// ---- matching ----

		bool IRegExpHost.Continue(ref long steps)
		{
			steps += m_StepTurn;
			return Work(StepWork * StepTurn);
		}

		bool IRegExpHost.Allow(long bytes) { return Room(bytes); }

		// The first match from a place on; its groups are in m_Matcher until the next one.
		bool Match(RegExpProgram program, string s, int from, out bool found)
		{
			RegExpMatcher matcher = m_Matcher;
			matcher.Steps = m_StepTurn = Math.Max(1, StepTurn / (1 + (program.Code.Length >> 12)));
			RegExpResult result = matcher.Execute(program, s, from);
			found = result == RegExpResult.Match;

			if (found)
			{
				m_LastProgram = program;
				m_LastText = s;
				m_LastFrom = from;
				m_LastInput.SetObject(Tag.String, s);
			}

			if (result == RegExpResult.OutOfSteps)
				return false;

			if (result == RegExpResult.OutOfMemory)
				return !m_Stopped && Fail("RangeError", "a regular expression goes back too often");

			int work = 1 + StepWork * (StepTurn / m_StepTurn) * (int)(m_StepTurn - matcher.Steps);

			if (matcher.Bytes > 1 << 18)
				matcher.Shrink();

			return Work(work);
		}

		// RegExpBuiltinExec: a match from lastIndex on, which it moves.
		bool Exec(JsObject o, string s, out bool found)
		{
			int from = 0;
			found = false;
			ref Value place = ref o.Slot(0);
			double last = place.IsNumber ? place.Number : 0;

			// Also without g and y, and it can compile o anew.
			if (!place.IsNumber && !ToNumber(ref place, out last))
				return false;

			var p = (Pattern)o.Data;

			if (p.Moves)
				from = last > 0 ? last > s.Length ? s.Length + 1 : (int)last : 0;

			return Match(p.Program, s, from, out found) && (!p.Moves || SetLastIndex(o, found ? m_Matcher.End(0) : 0));
		}

		// A part of a text as a text, without a copy where there is one.
		string Piece(string s, int from, int end)
		{
			int length = end - from;

			if (length <= 1)
				return length <= 0 ? "" : Character(s[from]);

			if (length == s.Length)
				return s;

			if (length <= LongestPiece && (m_PieceLuck > 0 || (++m_PieceTurn & 63) == 0))
				return ShortPiece(s, from, length);

			Charge(24 + 2 * length);
			return s.Substring(from, length);
		}

		// The last short pieces, by their length and three of their characters. Who takes texts apart gets the same words again and again: then there is
		// nothing to allocate, and a piece that is the name of a property is the very text of the name, which is found at once.
		const int LongestPiece = 12;
		readonly string[] m_Pieces = new string[256];
		int m_PieceLuck, m_PieceTurn; // so often in a row there may be a new one: after that only one of 64 pieces looks, until one is known

		string ShortPiece(string s, int from, int length)
		{
			ReadOnlySpan<char> all = s;
			uint hash = (uint)(((all[from] * 31 + all[from + (length >> 1)]) * 31 + all[from + length - 1]) * 31 + length) * 2654435761;
			ref string known = ref m_Pieces[hash >> 24];

			if (known != null && known.Length == length)
			{
				ReadOnlySpan<char> old = known;
				int k = 0;

				while (k < old.Length && old[k] == all[from + k])
					k++;

				if (k == length)
				{
					m_PieceLuck = 64;
					return known;
				}
			}

			m_PieceLuck--;
			Charge(24 + 2 * length);
			string piece = s.Substring(from, length);
			Name name = NameOf(piece, false);
			return known = name != null ? name.Text : piece;
		}

		void SetGroup(ref Value v, string s, int group)
		{
			int end = m_Matcher.End(group);

			if (end < 0)
				v.SetEmpty(Tag.Undefined);
			else
				v.SetObject(Tag.String, Piece(s, m_Matcher.Start(group), end));
		}

		// What exec gives for the last match.
		JsArray MakeMatch(Pattern p, string s)
		{
			int count = p.Program.GroupCount;
			bool indices = p.Has(RegExpFlags.Indices);
			Charge(JsArray.Bytes + 72 + 16 * count);
			var items = new Value[count];

			for (int k = 0; k < count; k++)
				SetGroup(ref items[k], s, k);

			var result = new JsArray(m_MatchShape, items, count) { Slots = new Value[indices ? 4 : 3] };
			result.Slots[0].SetNumber(m_Matcher.Start(0));
			result.Slots[1].SetObject(Tag.String, s);
			result.Slots[2] = Groups(p, items);

			if (indices)
				AddIndices(p, result, count);

			return result;
		}

		void AddIndices(Pattern p, JsArray result, int count)
		{
			var pairs = new Value[count];

			for (int k = 0; k < count; k++)
			{
				if (m_Matcher.End(k) < 0)
				{
					pairs[k] = Value.Undefined;
					continue;
				}

				Charge(JsArray.Bytes + 56);
				pairs[k] = Value.Of(MakeArray(new[] { Value.Of((double)m_Matcher.Start(k)), Value.Of((double)m_Matcher.End(k)) }, 2));
			}

			Charge(JsArray.Bytes + 40 + 16 * count);
			var all = new JsArray(m_IndicesShape, pairs, count) { Slots = new Value[1] };
			all.Slots[0] = Groups(p, pairs);
			AddProperty(result, NameOf("indices", true), Flags.All, Value.Of(all));
		}

		// The object with a value for each name, or undefined. A name can be there twice, for one group that took part at most.
		Value Groups(Pattern p, Value[] items)
		{
			string[] names = p.Program.GroupNames;

			if (names.Length == 0)
				return Value.Undefined;

			if (p.Groups == null)
			{
				Shape shape = new Shape(null);

				foreach (string name in names)
					if (shape.Find(NameOf(name, true)) < 0)
						shape = shape.With(NameOf(name, true));

				p.Groups = shape;
			}

			// With more names than shapes have in common, a shape is of one object.
			Charge(PlainObject.Bytes + 16 * names.Length);
			var o = new PlainObject(p.Groups);
			o.Make(p.Groups.Count);

			for (int k = 0; k < p.Groups.Count; k++)
				o.Slot(k).SetEmpty(Tag.Undefined);

			for (int k = 0; k < names.Length; k++)
			{
				ref Value item = ref items[p.Program.GroupNumbers[k]];

				if (!item.IsUndefined)
					o.Slot(p.Groups.Find(NameOf(names[k], true))).Set(ref item);
			}

			if (p.Groups.IsOwn)
				p.Groups = null;

			return Value.Of(o);
		}

		// ---- the methods of symbols ----

		bool PatternMethod(int at, int count, int to, string name)
		{
			string s;

			if (!Stack[at].HasProperties)
				return FailType("RegExp.prototype." + name + " called on incompatible receiver " + TextOf(Stack[at]));

			if ((s = TextArgument(at, count, 0)) == null)
				return false;

			bool untouched = IsUntouched(ref Stack[at]);
			var o = Stack[at].Object as JsObject;

			switch (name)
			{
				case "@@match":
					return untouched ? MatchFast(o, s, to) : MatchSlow(at, s, to);
				case "@@search":
					return untouched ? SearchFast(o, s, to) : SearchSlow(at, s, to);
				case "@@replace":
					return Replace(at, count, s, to, untouched);
			}

			// Both search with a copy, which the class of the object makes.
			if (!untouched || !MakesPlainCopies())
				return name == "@@split" ? SplitSlow(at, s, count, to) : MatchAllSlow(at, s, to);

			return name == "@@split" ? SplitBy(o, s, at, count, to) : MatchAll(o, s, to);
		}

		// lastIndex after an empty match: a pair of surrogates is one step with u and v.
		static int Advance(string s, int at, bool unicode)
		{
			return unicode && at + 1 < s.Length && char.IsHighSurrogate(s[at]) && char.IsLowSurrogate(s[at + 1]) ? at + 2 : at + 1;
		}

		// Where a search with g or y begins.
		bool LastIndex(JsObject o, string s, out int from)
		{
			double last;
			from = 0;

			if (!ToNumber(ref o.Slot(0), out last))
				return false;

			from = last > 0 ? last > s.Length ? s.Length + 1 : (int)last : 0;
			return true;
		}

		bool MatchFast(JsObject o, string s, int to)
		{
			var p = (Pattern)o.Data;
			bool found;

			if (!p.Has(RegExpFlags.Global))
			{
				if (!Exec(o, s, out found))
					return false;

				return Return(to, found ? Value.Of(MakeMatch(p, s)) : Value.Null);
			}

			JsArray all = null;

			if (!SetLastIndex(o, 0))
				return false;

			for (int from = 0; ; )
			{
				if (!Match(p.Program, s, from, out found))
					return false;

				if (!found)
					return Return(to, all == null ? Value.Null : Value.Of(all));

				if (all == null && !Collect(out all))
					return false;

				int start = m_Matcher.Start(0), end = m_Matcher.End(0);

				if (!AddPart(all, Value.Of(Piece(s, start, end))))
					return false;

				from = start == end ? Advance(s, end, p.Program.Unicode) : end;
			}
		}

		// What matchAll gives: it searches with an object of its own, one match for each step.
		static readonly Native s_NextMatch = NextOf<MatchIterator>();

		sealed class MatchIterator : LibraryIterator
		{
			public override Native Next { get { return s_NextMatch; } }

			public JsObject Matcher; // null after the end
			public string Text;
			public bool Global, Unicode;

			public override int Step(Runtime r, int to)
			{
				if (Matcher == null)
					return 0;

				Value self = Value.Of(Matcher);
				bool found;

				if (r.IsUntouched(ref self))
				{
					var p = (Pattern)Matcher.Data;

					if (!r.Exec(Matcher, Text, out found))
						return -1;

					if (found)
					{
						int end = r.m_Matcher.End(0);

						if (Global && end == r.m_Matcher.Start(0))
							Matcher.Slot(0).SetNumber(Runtime.Advance(Text, end, Unicode));

						r.Stack[to].SetObject(Tag.Array, r.MakeMatch(p, Text));
					}
				}
				else
				{
					int before, c;
					string matched;

					if (!r.Hold(3, out c, out before))
						return -1;

					r.Stack[c].Set(ref self);

					if (!r.ExecOf(c, Text, c + 1))
						return -1;

					found = !r.Stack[c + 1].Is(Tag.Null);

					if (found && Global && (!r.GetItemText(c + 1, 0, c + 2, out matched) || !r.MoveOn(c, matched ?? "undefined", Text, Unicode, c + 2)))
						return -1;

					r.Stack[to].Set(ref r.Stack[c + 1]);
					r.m_NativeTop = before;
				}

				if (!found || !Global)
					Matcher = null;

				return found ? 1 : 0;
			}

			public override void Visit(MemoryMeter meter)
			{
				meter.Count(48);
				meter.Add(Matcher);
				meter.Add(Text);
			}
		}

		JsObject m_MatchIteratorProto;

		bool MatchAll(JsObject o, string s, int to)
		{
			double last;

			if (!ToNumber(ref o.Slot(0), out last))
				return false;

			JsObject own = MakeRegExp((Pattern)o.Data);
			own.Slot(0).SetNumber(last > 0 ? Math.Floor(last) : 0);

			return ReturnMatches(own, s, ((Pattern)o.Data).Has(RegExpFlags.Global), ((Pattern)o.Data).Program.Unicode, to);
		}

		bool ReturnMatches(JsObject matcher, string s, bool global, bool unicode, int to)
		{
			if (m_MatchIteratorProto == null)
				m_MatchIteratorProto = NewIteratorProto("RegExp String Iterator", s_NextMatch);

			return Return(to, MakeIterator(m_MatchIteratorProto, new MatchIterator { Matcher = matcher, Text = s, Global = global, Unicode = unicode }));
		}

		bool SearchFast(JsObject o, string s, int to)
		{
			bool found;
			return Match(((Pattern)o.Data).Program, s, 0, out found) && Return(to, found ? (double)m_Matcher.Start(0) : -1);
		}

		bool SplitBy(JsObject o, string s, int at, int count, int to)
		{
			RegExpProgram program = ((Pattern)o.Data).Program;
			bool sticky = (program.Flags & RegExpFlags.Sticky) != 0, found;
			uint limit;

			if (!LimitArgument(at, count, 1, out limit))
				return false;

			// What the limit is made of can have changed the expression.
			if (count > 1 && Stack[at + 2].HasProperties && !IsUntouched(ref Stack[at]))
			{
				Stack[at + 2].SetNumber(limit);
				return SplitSlow(at, s, count, to);
			}

			JsArray parts;

			if (!Collect(out parts))
				return false;

			if (limit == 0)
				return Return(to, parts);

			if (s.Length == 0)
			{
				if (!Match(program, s, 0, out found) || !found && !AddPart(parts, Value.Of(s)))
					return false;

				return Return(to, parts);
			}

			int last = 0, from = 0;

			while (from < s.Length)
			{
				if (!Match(program, s, from, out found))
					return false;

				if (!found)
				{
					// With y it was looked for at one place only.
					if (!sticky)
						break;

					from = Advance(s, from, program.Unicode);
					continue;
				}

				int start = m_Matcher.Start(0), end = m_Matcher.End(0);

				if (start >= s.Length)
					break;

				if (end == last)
				{
					from = Advance(s, Math.Max(from, start), program.Unicode);
					continue;
				}

				if (!AddPart(parts, Value.Of(Piece(s, last, start))))
					return false;

				if (parts.Length >= limit)
					return Return(to, parts);

				for (int k = 1; k < program.GroupCount; k++)
				{
					Value group = default(Value);
					SetGroup(ref group, s, k);

					if (!AddPart(parts, group))
						return false;

					if (parts.Length >= limit)
						return Return(to, parts);
				}

				last = from = end;
			}

			return AddPart(parts, Value.Of(Piece(s, last, s.Length))) && Return(to, parts);
		}

		// Symbol.replace: this and the function or the text for it at Stack[at].
		bool Replace(int at, int count, string s, int to, bool untouched)
		{
			JsFunction f = Argument(at, count, 1).IsFunction ? (JsFunction)Stack[at + 2].Object : null;
			string template = null;

			if (f == null && (template = TextArgument(at, count, 1)) == null)
				return false;

			// valueOf of the second argument can have changed it.
			if (!untouched || !IsUntouched(ref Stack[at]) || !((JsObject)Stack[at].Object).Slot(0).IsNumber)
				return ReplaceSlow(at, s, f, template, to);

			var o = (JsObject)Stack[at].Object;
			var p = (Pattern)o.Data;
			RegExpProgram program = p.Program;
			bool global = p.Has(RegExpFlags.Global), found;
			int from = 0, last = 0, groups = program.GroupCount, c = 0;

			if (global)
			{
				if (!SetLastIndex(o, 0))
					return false;
			}
			else if (p.Moves && !LastIndex(o, s, out from))
				return false;

			if (!Match(program, s, from, out found))
				return false;

			if (p.Moves && !global && !SetLastIndex(o, found ? m_Matcher.End(0) : 0))
				return false;

			if (!found)
				return Return(to, s);

			bool named = program.GroupNames.Length > 0;

			if (f != null && !Reserve(groups + 4, out c))
				return false;

			StringBuilder b = TakeBuilder();

			while (found)
			{
				int start = m_Matcher.Start(0), end = m_Matcher.End(0);

				if (!AppendPart(b, s, last, start))
					return false;

				last = end;

				if (f != null)
				{
					string text;
					Stack[c].SetEmpty(Tag.Undefined);

					for (int k = 0; k < groups; k++)
						SetGroup(ref Stack[c + 1 + k], s, k);

					if (named)
					{
						var items = new Value[groups];
						Array.Copy(Stack, c + 1, items, 0, groups);
						Stack[c + 3 + groups] = Groups(p, items);
					}

					Stack[c + 1 + groups].SetNumber(start);
					Stack[c + 2 + groups].SetObject(Tag.String, s);

					if (!Call(f, c, groups + (named ? 3 : 2), c) || (text = ToText(ref Stack[c])) == null || !AppendPart(b, text, 0, text.Length))
						return false;
				}
				else if (!AppendTemplate(b, template, s, start, end, null, program, Value.Undefined, 0))
					return false;

				if (!global)
					break;

				if (!Match(program, s, start == end ? Advance(s, end, program.Unicode) : end, out found))
					return false;
			}

			return AppendPart(b, s, last, s.Length) && ReturnBuilt(b, to);
		}

		// GetSubstitution. The groups are those of the last match of program, or without one an array of texts and an object with the names. free: a register.
		bool AppendTemplate(StringBuilder b, string template, string s, int start, int end, string[] groups, RegExpProgram program, Value names, int free, string matched = null)
		{
			int count = program != null ? program.GroupCount - 1 : groups.Length;

			for (int k = 0; ; )
			{
				int mark = template.IndexOf('$', k);

				if (mark < 0 || mark == template.Length - 1)
					return AppendPart(b, template, k, template.Length);

				if (!AppendPart(b, template, k, mark))
					return false;

				char c = template[mark + 1];
				k = mark + 2;
				bool ok = true;

				if (c == '$')
					ok = AppendPart(b, "$", 0, 1);
				else if (c == '&')
					ok = matched != null ? AppendPart(b, matched, 0, matched.Length) : AppendPart(b, s, start, end);
				else if (c == '`')
					ok = AppendPart(b, s, 0, start);
				else if (c == '\'')
					ok = AppendPart(b, s, Math.Min(end, s.Length), s.Length);
				else if (c >= '0' && c <= '9')
				{
					int group = c - '0';

					if (k < template.Length && template[k] >= '0' && template[k] <= '9')
					{
						if (10 * group + template[k] - '0' <= count)
							group = 10 * group + template[k++] - '0';
					}

					if (group < 1 || group > count)
						ok = AppendPart(b, template, mark, k);
					else if (program == null)
						ok = groups[group - 1] == null || AppendPart(b, groups[group - 1], 0, groups[group - 1].Length);
					else if (m_Matcher.End(group) >= 0)
						ok = AppendPart(b, s, m_Matcher.Start(group), m_Matcher.End(group));
				}
				else
				{
					int close = c == '<' && (program != null ? program.GroupNames.Length > 0 : !names.IsUndefined) ? template.IndexOf('>', k) : -1;

					if (close < 0)
					{
						k = mark + 1;
						ok = AppendPart(b, "$", 0, 1);
					}
					else
					{
						string name = template.Substring(k, close - k), text;
						k = close + 1;

						if (program == null)
						{
							if (!Get(ref names, NameOf(name, true), free))
								return false;

							if (!Stack[free].IsUndefined)
								ok = (text = ToText(ref Stack[free])) != null && AppendPart(b, text, 0, text.Length);
						}
						else
							for (int n = 0; n < program.GroupNames.Length && ok; n++)
								if (program.GroupNames[n] == name && m_Matcher.End(program.GroupNumbers[n]) >= 0)
									ok = AppendPart(b, s, m_Matcher.Start(program.GroupNumbers[n]), m_Matcher.End(program.GroupNumbers[n]));
					}
				}

				if (!ok || !Work(4))
					return false;
			}
		}

		// ---- the way of the standard ----

		// RegExpExec: Stack[rx].exec(s) into Stack[to]. Needs nothing of the registers after to.
		bool ExecOf(int rx, string s, int to)
		{
			int top = m_NativeTop, c;
			Value self = Stack[rx];

			if (!Reserve(3, out c) || !Get(ref self, NameExec, c + 2))
				return false;

			if (Stack[c + 2].IsFunction)
			{
				var f = (JsFunction)Stack[c + 2].Object;
				Stack[c].Set(ref self);
				Stack[c + 1].SetObject(Tag.String, s);

				if (!Call(f, c, 1, c))
					return false;

				if (!Stack[c].HasProperties && !Stack[c].Is(Tag.Null))
					return FailType("RegExp exec method returned something other than an Object or null");
			}
			else
			{
				var o = self.Object as JsObject;
				bool found;

				if (o == null || !(o.Data is Pattern))
					return FailType("RegExp.prototype.exec called on something else");

				if (!Exec(o, s, out found))
					return false;

				Stack[c] = found ? Value.Of(MakeMatch((Pattern)o.Data, s)) : Value.Null;
			}

			Stack[to].Set(ref Stack[c]);
			m_NativeTop = top;
			return true;
		}

		bool GetText(int of, Name name, int free, out string text)
		{
			Value v = Stack[of];
			text = null;
			return Get(ref v, name, free) && (text = ToText(ref Stack[free])) != null;
		}

		bool GetItemText(int of, int k, int free, out string text)
		{
			Value v = Stack[of], key = Value.Of((double)k);
			text = null;
			return ReadElement(ref v, ref key, free) && (Stack[free].IsUndefined || (text = ToText(ref Stack[free])) != null);
		}

		bool GetLength(int of, Name name, int free, out double length)
		{
			Value v = Stack[of];
			length = 0;

			if (!Get(ref v, name, free) || !ToNumber(ref Stack[free], out length))
				return false;

			length = length > 0 ? Math.Min(Math.Floor(length), 9007199254740991) : 0;
			return true;
		}

		bool PutLastIndex(int rx, double value)
		{
			Value self = Stack[rx], number = Value.Of(value);
			return Put(ref self, NameLastIndex, ref number);
		}

		// After a match with g: an empty one moves lastIndex on.
		bool MoveOn(int rx, string matched, string s, bool unicode, int free)
		{
			double last;

			if (matched.Length > 0)
				return true;

			return GetLength(rx, NameLastIndex, free, out last) && PutLastIndex(rx, last < s.Length ? Advance(s, (int)last, unicode) : last + 1);
		}

		// new C(object, flags) into Stack[to], C being the class that the object says; and its flags. more: a flag that the copy has in any case.
		bool MakeCopy(int at, string more, int to, out string flags)
		{
			Value species;
			int c;
			flags = null;

			if (!SpeciesOf(Stack[at], m_RegExp, out species) || !Reserve(4, out c) || !GetText(at, NameFlags, c + 3, out flags))
				return false;

			Stack[c + 1].Set(ref Stack[at]);
			Stack[c + 2] = Value.Of(flags.Contains(more) ? flags : flags + more);
			return Construct((JsFunction)species.Object, c, 2, to);
		}

		bool MatchAllSlow(int at, string s, int to)
		{
			int c;
			string flags;
			double last;

			if (!Reserve(3, out c))
				return false;

			Stack[c].Set(ref Stack[at]);

			if (!MakeCopy(c, "", c + 1, out flags) || !GetLength(c, NameLastIndex, c + 2, out last) || !PutLastIndex(c + 1, last))
				return false;

			return ReturnMatches(ObjectOf(ref Stack[c + 1]), s, flags.IndexOf('g') >= 0, flags.IndexOf('u') >= 0 || flags.IndexOf('v') >= 0, to);
		}

		bool SplitSlow(int at, string s, int count, int to)
		{
			int c;
			string flags;
			uint limit;

			// c: the object, c + 1: the copy, c + 2: a result, c + 3: free, c + 4: the parts.
			if (!Reserve(5, out c))
				return false;

			Stack[c].Set(ref Stack[at]);

			if (!MakeCopy(c, "y", c + 1, out flags) || !LimitArgument(at, count, 1, out limit))
				return false;

			bool unicode = flags.IndexOf('u') >= 0 || flags.IndexOf('v') >= 0;
			JsArray parts;

			if (!Collect(out parts))
				return false;

			Stack[c + 4] = Value.Of(parts);

			if (limit == 0)
				return Return(to, parts);

			if (s.Length == 0)
				return ExecOf(c + 1, s, c + 2) && (!Stack[c + 2].Is(Tag.Null) || AddPart(parts, Value.Of(s))) && Return(to, parts);

			int last = 0;

			for (int from = 0; from < s.Length; )
			{
				double end = 0;

				if (!PutLastIndex(c + 1, from) || !ExecOf(c + 1, s, c + 2))
					return false;

				bool found = !Stack[c + 2].Is(Tag.Null);

				if (found && !GetLength(c + 1, NameLastIndex, c + 3, out end))
					return false;

				if (!found || Math.Min(end, s.Length) == last)
				{
					from = Advance(s, from, unicode);
					continue;
				}

				if (!AddPart(parts, Value.Of(Piece(s, last, from))))
					return false;

				if (parts.Length >= limit)
					return Return(to, parts);

				last = (int)Math.Min(end, s.Length);
				double groups;

				if (!GetLength(c + 2, NameLength, c + 3, out groups))
					return false;

				for (int k = 1; k < groups; k++)
				{
					Value key = Value.Of((double)k), result = Stack[c + 2];

					if (!Work(10) || !ReadElement(ref result, ref key, c + 3) || !AddPart(parts, Stack[c + 3]))
						return false;

					if (parts.Length >= limit)
						return Return(to, parts);
				}

				from = last;
			}

			return AddPart(parts, Value.Of(Piece(s, last, s.Length))) && Return(to, parts);
		}

		// c: the object, c + 1: a result, c + 2: free, c + 3: what is collected.
		bool MatchSlow(int at, string s, int to)
		{
			int c;
			string flags, matched;

			if (!Reserve(4, out c))
				return false;

			Stack[c].Set(ref Stack[at]);

			if (!GetText(c, NameFlags, c + 2, out flags))
				return false;

			if (flags.IndexOf('g') < 0)
				return ExecOf(c, s, c + 1) && Return(to, Stack[c + 1]);

			bool unicode = flags.IndexOf('u') >= 0 || flags.IndexOf('v') >= 0;
			Charge(JsArray.Bytes + 64);
			JsArray all = MakeArray(new Value[4], 0);
			Stack[c + 3] = Value.Of(all);

			if (!PutLastIndex(c, 0))
				return false;

			while (true)
			{
				if (!ExecOf(c, s, c + 1))
					return false;

				if (Stack[c + 1].Is(Tag.Null))
					return Return(to, all.Length == 0 ? Value.Null : Value.Of(all));

				if (!GetItemText(c + 1, 0, c + 2, out matched) || !AddPart(all, Value.Of(matched ?? "undefined")) || !MoveOn(c, matched ?? "undefined", s, unicode, c + 2))
					return false;
			}
		}

		bool SearchSlow(int at, string s, int to)
		{
			int c;

			if (!Reserve(4, out c))
				return false;

			Stack[c].Set(ref Stack[at]);
			Value self = Stack[at];

			if (!Get(ref self, NameLastIndex, c + 3))
				return false;

			Value zero = Value.Of(0.0);

			if (!SameValue(ref Stack[c + 3], ref zero) && !PutLastIndex(c, 0) || !ExecOf(c, s, c + 1) || !Get(ref self, NameLastIndex, c + 2))
				return false;

			if (!SameValue(ref Stack[c + 2], ref Stack[c + 3]))
			{
				Value before = Stack[c + 3];

				if (!Put(ref self, NameLastIndex, ref before))
					return false;
			}

			if (Stack[c + 1].Is(Tag.Null))
				return Return(to, -1.0);

			Value result = Stack[c + 1];
			return Get(ref result, NameIndex, c + 2) && Return(to, Stack[c + 2]);
		}

		bool ReplaceSlow(int at, string s, JsFunction f, string template, int to)
		{
			long held = m_HeldBytes;
			bool ok = ReplaceByResults(at, s, f, template, to);
			m_HeldBytes = held;
			return ok;
		}

		bool ReplaceByResults(int at, string s, JsFunction f, string template, int to)
		{
			int c, last = 0;
			string flags, matched;

			if (!Reserve(5, out c))
				return false;

			Stack[c].Set(ref Stack[at]);

			if (!GetText(c, NameFlags, c + 2, out flags))
				return false;

			bool global = flags.IndexOf('g') >= 0, unicode = flags.IndexOf('u') >= 0 || flags.IndexOf('v') >= 0;
			Charge(JsArray.Bytes + 64);
			JsArray results = MakeArray(new Value[4], 0);
			Stack[c + 3] = Value.Of(results);

			if (global && !PutLastIndex(c, 0))
				return false;

			do
			{
				if (!ExecOf(c, s, c + 1))
					return false;

				if (Stack[c + 1].Is(Tag.Null))
					break;

				if (!AddPart(results, Stack[c + 1]))
					return false;

				if (global && (!GetItemText(c + 1, 0, c + 2, out matched) || !MoveOn(c, matched ?? "undefined", s, unicode, c + 2)))
					return false;
			}
			while (global);

			StringBuilder b = TakeBuilder();
			int top = m_NativeTop;
			long held = m_HeldBytes;

			for (int n = 0; n < results.Length; n++)
			{
				m_HeldBytes = held;
				double length, position;
				string text = null;
				Stack[c + 1].Set(ref results.Items[n]);

				if (!GetLength(c + 1, NameLength, c + 2, out length) || !GetItemText(c + 1, 0, c + 2, out matched) || !GetLength(c + 1, NameIndex, c + 2, out position))
					return false;

				matched = matched ?? "undefined";
				int groups = (int)Math.Min(Math.Max(length - 1, 0), 1 << 20), start = (int)Math.Min(position, s.Length), call = 0;

				if (!Room(8L * groups + 24) || !Work(groups) || f != null && !Reserve(groups + 5, out call))
					return false;

				var texts = new string[groups];

				for (int k = 0; k < groups; k++)
					if (!GetItemText(c + 1, k + 1, c + 2, out texts[k]) || texts[k] != null && !HoldText(texts[k]))
						return false;

				Value result = Stack[c + 1];

				if (!Get(ref result, NameGroups, c + 4))
					return false;

				if (f != null)
				{
					bool named = !Stack[c + 4].IsUndefined;
					Stack[call].SetEmpty(Tag.Undefined);
					Stack[call + 1].SetObject(Tag.String, matched);

					for (int k = 0; k < groups; k++)
						Stack[call + 2 + k] = texts[k] == null ? Value.Undefined : Value.Of(texts[k]);

					Stack[call + 2 + groups].SetNumber(start);
					Stack[call + 3 + groups].SetObject(Tag.String, s);

					if (named)
						Stack[call + 4 + groups].Set(ref Stack[c + 4]);

					if (!Call(f, call, groups + (named ? 4 : 3), call) || (text = ToText(ref Stack[call])) == null)
						return false;
				}
				else if (Stack[c + 4].Is(Tag.Null))
					return FailType("Cannot convert undefined or null to object");

				if (start >= last)
				{
					if (!AppendPart(b, s, last, start) || !(f != null ? AppendPart(b, text, 0, text.Length)
						: AppendTemplate(b, template, s, start, start + matched.Length, texts, null, Stack[c + 4], c + 2, matched)))
						return false;

					last = start + matched.Length;
				}

				m_NativeTop = top;
			}

			return (last >= s.Length || AppendPart(b, s, last, s.Length)) && ReturnBuilt(b, to);
		}
	}
}
