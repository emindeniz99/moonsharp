using System;
using System.Text;
using JavaScriptRegExp;

namespace JsEngine
{
	// A compiled pattern: the constant of a literal, and the Data of a RegExp object.
	sealed class Pattern
	{
		public readonly RegExpProgram Program;
		public readonly string Flags; // in the order of the flags property
		public readonly bool Moves; // g or y: lastIndex counts
		public Shape Groups; // of the object with the named groups

		public Pattern(string source, string flags)
		{
			Program = new RegExpProgram(source, flags);
			RegExpFlags all = Program.Flags;
			Moves = (all & (RegExpFlags.Global | RegExpFlags.Sticky)) != 0;
			Flags = "";

			for (int k = 0; k < 8; k++)
				if (((int)all & 1 << k) != 0)
					Flags += "dgimsuvy"[k];
		}

		// What it takes in memory.
		public int Bytes { get { return 300 + 2 * Program.Source.Length + 4 * (Program.Code.Length + Program.Data.Length); } }

		public bool Has(RegExpFlags flag) { return (Program.Flags & flag) != 0; }
	}

	// Regular expressions: the engine is that of ../JavaScriptRegExp/Engine. Not there: Symbol.match and the others, so what a script puts in place of
	// exec changes nothing in the methods of a text.
	sealed partial class Runtime : IRegExpHost
	{
		// A step of the matcher is as much as so many instructions; it counts that many steps before it asks.
		const int StepWork = 4, StepTurn = 1024;

		readonly RegExpMatcher m_Matcher = new RegExpMatcher();
		Shape m_RegExpShape, m_MatchShape, m_IndicesShape;

		void AddRegExps()
		{
			RegExpUnicode.Use();
			m_Matcher.Host = this;
			m_RegExpShape = new Shape(RegExpProto).With(NameOf("lastIndex", true), Flags.Writable);
			m_IndicesShape = ArrayShape.With(NameOf("groups", true));
			m_MatchShape = ArrayShape.With(NameOf("index", true)).With(NameOf("input", true)).With(NameOf("groups", true));

			JsFunction constructor = DefineConstructor("RegExp", RegExpProto, NewRegExp);
			Define(PropertiesOf(constructor), "escape", (r, at, n, to) => n > 0 && r.Stack[at + 1].IsText ? r.Escape(Rope.TextOf(r.Stack[at + 1].Object), to) : r.FailType("Input is not a string"));

			Define(RegExpProto, "exec", (r, at, n, to) =>
			{
				JsObject o;
				string s;
				bool found;

				if (!r.ThisRegExp(at, "exec", out o) || !r.TextArgument(at, n, 0, out s) || !r.Exec(o, s, out found))
					return false;

				if (found)
					return r.Return(to, Value.Of(r.MakeMatch((Pattern)o.Data, s)));

				r.Stack[to].SetEmpty(Tag.Null);
				return true;
			});
			Define(RegExpProto, "test", (r, at, n, to) =>
			{
				JsObject o;
				string s;
				bool found;

				if (!r.ThisRegExp(at, "test", out o) || !r.TextArgument(at, n, 0, out s) || !r.Exec(o, s, out found))
					return false;

				r.Stack[to].SetBoolean(found);
				return true;
			});
			Define(RegExpProto, "toString", (r, at, n, to) =>
			{
				JsObject o;
				return r.ThisRegExp(at, "toString", out o) && r.Return(to, Value.Of("/" + SourceText(((Pattern)o.Data).Program.Source) + "/" + ((Pattern)o.Data).Flags));
			});
			Define(RegExpProto, "compile", (r, at, n, to) =>
			{
				JsObject o;
				Pattern p;

				if (!r.ThisRegExp(at, "compile", out o) || !r.PatternArguments(at, n, out p))
					return false;

				o.Data = p;
				o.Slot(0).SetNumber(0);
				return r.Return(to, r.Stack[at]);
			});

			DefineGetter(RegExpProto, "flags", (r, at, n, to) => r.Stack[at].Object is JsObject o && o.Data is Pattern p ? r.Return(to, Value.Of(p.Flags))
				: r.Stack[at].HasProperties ? r.Return(to, Value.Of("")) : r.FailType("RegExp.prototype.flags getter called on non-object"));
			DefineGetter(RegExpProto, "source", (r, at, n, to) => r.Stack[at].Object is JsObject o && o.Data is Pattern p ? r.Return(to, Value.Of(SourceText(p.Program.Source)))
				: r.Stack[at].Object == r.RegExpProto ? r.Return(to, Value.Of("(?:)")) : r.FailType("RegExp.prototype.source getter called on non-RegExp object"));
			string[] names = { "hasIndices", "global", "ignoreCase", "multiline", "dotAll", "unicode", "unicodeSets", "sticky" };

			for (int k = 0; k < names.Length; k++)
			{
				var flag = (RegExpFlags)(1 << k);
				string name = names[k];
				DefineGetter(RegExpProto, name, (r, at, n, to) => r.Stack[at].Object is JsObject o && o.Data is Pattern p ? r.Return(to, Value.Of(p.Has(flag)))
					: r.Stack[at].Object == r.RegExpProto ? r.Return(to, Value.Undefined) : r.FailType("RegExp.prototype." + name + " getter called on non-RegExp object"));
			}
		}

		void DefineGetter(JsObject o, string name, Native native)
		{
			Value on = ValueOf(o), getter = Value.Of(new JsFunction { Native = native, Name = "get " + name }), none = Value.Undefined;
			DefineAccessors(ref on, NameOf(name, true), ref getter, ref none, Flags.Configurable);
		}

		// The text of the k-th argument; "undefined" when there is none.
		bool TextArgument(int at, int count, int k, out string s)
		{
			s = "undefined";
			return k >= count || ToText(ref Stack[at + 1 + k], out s);
		}

		bool ThisRegExp(int at, string method, out JsObject o)
		{
			o = Stack[at].Object as JsObject;
			return o != null && o.Data is Pattern || FailType("Method RegExp.prototype." + method + " called on incompatible receiver " + (Stack[at].HasProperties ? "[object Object]" : TextOf(Stack[at])));
		}

		// ---- making one ----

		JsObject MakeRegExp(Pattern pattern)
		{
			Charge(PlainObject.Bytes);
			var o = new PlainObject(m_RegExpShape, ObjectKind.RegExp) { Data = pattern };
			o.Make(1);
			o.Slot(0).SetNumber(0);
			return o;
		}

		static bool NewRegExp(Runtime r, int at, int count, int to)
		{
			// RegExp(r) is r.
			if (r.NewTarget == null && count > 0 && r.Stack[at + 1].Object is JsObject same && same.Data is Pattern && (count < 2 || r.Stack[at + 2].IsUndefined))
				return r.Return(to, r.Stack[at + 1]);

			Pattern p;
			return r.PatternArguments(at, count, out p) && r.Return(to, Value.Of(r.MakeRegExp(p)));
		}

		bool PatternArguments(int at, int count, out Pattern p)
		{
			p = null;
			string source = "", flags = "";
			bool withFlags = count > 1 && !Stack[at + 2].IsUndefined;
			var from = count > 0 ? (Stack[at + 1].Object as JsObject)?.Data as Pattern : null;

			if (from != null)
			{
				source = from.Program.Source;
				flags = from.Flags;
			}
			else if (count > 0 && !Stack[at + 1].IsUndefined && !ToText(ref Stack[at + 1], out source))
				return false;

			if (withFlags && !ToText(ref Stack[at + 2], out flags))
				return false;

			return MakePattern(source, flags, out p);
		}

		// For a pattern that a script makes. The compiled program is up to some 40 bytes for a character.
		bool MakePattern(string source, string flags, out Pattern p)
		{
			p = null;

			if (!Room(400 + 40L * source.Length) || !Work(100 + 4 * source.Length))
				return false;

			try
			{
				p = new Pattern(source, flags);
				return true;
			}
			catch (RegExpSyntaxException e)
			{
				return Fail("SyntaxError", e.Message);
			}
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

			return Work(s.Length >> 1) && Return(to, Value.Of(text.ToString()));
		}

		// ---- matching ----

		bool IRegExpHost.Continue(ref long steps)
		{
			steps += StepTurn;
			return Work(StepWork * StepTurn);
		}

		bool IRegExpHost.Allow(long bytes) { return Room(bytes); }

		// The first match from a place on; its groups are in m_Matcher until the next one.
		bool Match(RegExpProgram program, string s, int from, out bool found)
		{
			RegExpMatcher matcher = m_Matcher;
			matcher.Steps = StepTurn;
			RegExpResult result = matcher.Execute(program, s, from);
			found = result == RegExpResult.Match;

			if (result == RegExpResult.OutOfSteps)
				return false;

			if (result == RegExpResult.OutOfMemory)
				return !m_Stopped && Fail("RangeError", "a regular expression goes back too often");

			return Work(1 + StepWork * (int)(StepTurn - matcher.Steps));
		}

		// RegExpBuiltinExec: a match from lastIndex on, which it moves.
		bool Exec(JsObject o, string s, out bool found)
		{
			var p = (Pattern)o.Data;
			int from = 0;
			found = false;

			if (p.Moves)
			{
				ref Value place = ref o.Slot(0);
				double last = place.IsNumber ? place.Number : 0;

				if (!place.IsNumber && !ToNumber(ref place, out last))
					return false;

				from = last > 0 ? last > s.Length ? s.Length + 1 : (int)last : 0;
			}

			if (!Match(p.Program, s, from, out found))
				return false;

			if (p.Moves)
				o.Slot(0).SetNumber(found ? m_Matcher.End(0) : 0);

			return true;
		}

		// A part of a text as a text, without a copy where there is one.
		string Piece(string s, int from, int end)
		{
			int length = end - from;

			if (length <= 1)
				return length <= 0 ? "" : Character(s[from]);

			if (length == s.Length)
				return s;

			Charge(24 + 2 * length);
			return s.Substring(from, length);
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
	}
}
