using System;
using System.Collections.Generic;
using System.Text;

namespace JsEngine
{
	// A function that was running when an error was made, and where in it.
	struct TraceFrame
	{
		public JsFunction Function;
		public object This; // for the name of its class
		public int Pc; // of the instruction, -1 for a function of C#
		public bool Constructs;
		public bool Waits; // at an await for what ran; without a Function it is a Promise.all or the like, This its Combined and Pc its place there
	}

	// Where an error was made: the Data of an error object. It becomes a text when somebody reads the stack.
	sealed class Trace : ObjectPart, IHeld
	{
		public override ObjectKind Kind { get { return ObjectKind.Error; } }
		public string Header; // the first line, with the name and the message of the time when somebody read it first
		public TraceFrame[] Frames;
		public JsError Refused; // the text of a module or of new Function that could not be read: the place is in there, not in what ran
		public bool IsOpen; // the first frame does not know its instruction yet: Unwind does

		public void Visit(MemoryMeter meter)
		{
			meter.Count(48 + 32 * Frames.Length);
			meter.Add(Header);

			foreach (TraceFrame f in Frames)
			{
				meter.Add(f.Function);
				meter.Add(f.This);
			}
		}
	}

#if JSENGINE_SOURCEMAPS || JSENGINE_DEBUGGER || UNITY_EDITOR || DEVELOPMENT_BUILD || !UNITY_5_3_OR_NEWER // else nothing sets Runtime.MapOf
	// Where the code of a file stands in the files that a person wrote, when a bundler or a minifier made it: a module reads such maps (Modules/SourceMaps), and only when somebody asks
	// for the text of an error, for a profile or with a debugger.
	abstract class SourceMap
	{
		public string[] Files;

		// position is one in the source that runs; line and column are from 1. name: what is there had this name, or null. False: a bundler added this code.
		public abstract bool Find(int position, out int file, out int line, out int column, out string name);

		// The text of a file, if the map has it, else null. On any thread.
		public abstract string TextOf(int file);
	}
#endif

	// Where the instructions of a function stand in its source: a byte for each place that is another one than that of the instruction before. 2 bits say how
	// many instructions further, 1 to 3, and 6 bits how much further in the text, -32 to 31. When that is not enough, 0 and both numbers in 7 bits a byte.
	static class Places
	{
		public static byte[] Pack(Rows<int> positions)
		{
			var bytes = new Rows<byte>();
			int last = 0, from = -1;

			for (int k = 0; k < positions.Count; k++)
			{
				int step = positions.Items[k] - last;

				if (step == 0)
					continue;

				if (k - from <= 3 && step >= -32 && step < 32)
					bytes.Add((byte)(k - from | step + 32 << 2));
				else
				{
					bytes.Add(0);
					Put(bytes, k - from);
					Put(bytes, step < 0 ? ~step << 1 | 1 : step << 1);
				}

				last = positions.Items[k];
				from = k;
			}

			return bytes.ToArray();
		}

		static void Put(Rows<byte> bytes, int n)
		{
			for (; n > 127; n >>= 7)
				bytes.Add((byte)(n & 127 | 128));

			bytes.Add((byte)n);
		}

		public static int Find(byte[] places, int pc)
		{
			int position = 0, k = -1;

			for (int at = 0; at < places.Length; )
			{
				int step = Step(places, ref at, ref k);

				if (k > pc)
					break;

				position += step;
			}

			return position;
		}

		// Whether all of them are in a text of this length: for those of a file.
		public static bool AreIn(byte[] places, int length)
		{
			int position = 0, k = -1;

			for (int at = 0; at < places.Length; )
			{
				position += Step(places, ref at, ref k);

				if (position < 0 || position > length)
					return false;
			}

			return true;
		}

		// How much further in the text the next place is, and the instruction it is for.
		static int Step(byte[] places, ref int at, ref int k)
		{
			int b = places[at++];
			k += b != 0 ? b & 3 : Take(places, ref at);

			if (b != 0)
				return (b >> 2) - 32;

			b = Take(places, ref at);
			return (b & 1) != 0 ? ~(b >> 1) : b >> 1;
		}

		static int Take(byte[] places, ref int at)
		{
			int n = 0;

			for (int shift = 0; ; shift += 7)
			{
				int b = places[at++];
				n |= (b & 127) << shift;

				if (b < 128)
					return n;
			}
		}

		// 0 when a file with compiled code does not say it.
		public static void LineOf(FunctionCode code, int position, out int line, out int column)
		{
			if (code.From != null)
				code.From.LineOf(position, out line, out column);
			else
				LineOf(code.Source, position, out line, out column);
		}

		// Where each line but the first begins.
		public static int[] Lines(string source)
		{
			var starts = new Rows<int>();

			for (int k = 0; k < source.Length; k++)
				if (EndsLine(source, k))
					starts.Add(k + 1);

			return starts.ToArray();
		}

		static bool EndsLine(string source, int k)
		{
			char c = source[k];
			return c == '\n' || c == '\u2028' || c == '\u2029' || c == '\r' && !(k + 1 < source.Length && source[k + 1] == '\n');
		}

		public static string Text(string file, int line, int column) { return line > 0 ? file + ":" + line + ":" + column : file; }

		// Both from 1.
		public static void LineOf(string source, int position, out int line, out int column)
		{
			line = 1;
			int start = 0;
			Count(source, 0, position, ref line, ref start);
			column = position - start + 1;
		}

		public static void Count(string source, int from, int to, ref int line, ref int start)
		{
			for (int k = from; k < to && k < source.Length; k++)
				if (EndsLine(source, k))
				{
					line++;
					start = k + 1;
				}
		}
	}

	// For the lines of stacks in a long text, such as a bundle of megabytes: the line at each 1,024th character, and where it begins.
	sealed class LineMarks
	{
		const int Step = 1 << 10;
		public const int Shortest = 8 * Step;
		public readonly string Source;
		readonly int[] m_Lines, m_Starts;

		public LineMarks(string source)
		{
			Source = source;
			m_Lines = new int[source.Length / Step + 1];
			m_Starts = new int[m_Lines.Length];
			int line = m_Lines[0] = 1, start = 0;

			for (int k = 1; k < m_Lines.Length; k++)
			{
				Places.Count(source, (k - 1) * Step, k * Step, ref line, ref start);
				m_Lines[k] = line;
				m_Starts[k] = start;
			}
		}

		public void LineOf(int position, out int line, out int column)
		{
			int k = Math.Min(Math.Max(position, 0) / Step, m_Lines.Length - 1), start = m_Starts[k];
			line = m_Lines[k];
			Places.Count(Source, k * Step, position, ref line, ref start);
			column = position - start + 1;
		}
	}

	sealed partial class Runtime
	{
#if JSENGINE_SOURCEMAPS || JSENGINE_DEBUGGER || UNITY_EDITOR || DEVELOPMENT_BUILD || !UNITY_5_3_OR_NEWER
		public Func<FunctionCode, SourceMap> MapOf; // null without the module; gives null for a file that has no map

		// The place of code as a person knows it.
		void PlaceOf(FunctionCode code, int position, out string file, out int line, out int column)
		{
			SourceMap map = MapOf != null ? MapOf(code) : null;
			int k;
			string name;

			if (map != null && map.Find(position, out k, out line, out column, out name))
			{
				file = map.Files[k];
				return;
			}

			file = code.File;
			LineOf(code, position, out line, out column);
		}

		// The name that a function had before it was made shorter, or null. The bundler says it where the parameters begin or, for one without a name of its own, where it is called.
		string WrittenName(FunctionCode code, FunctionCode caller, int pc)
		{
			SourceMap map = MapOf != null ? MapOf(code) : null;

			if (map == null || code.Start >= code.End || code.End > code.Source.Length) // a file with compiled code can be damaged
				return null;

			string s = code.Source, name;
			int k, line, column, at = code.Start, after = at + 5;
			bool isClass = string.CompareOrdinal(s, at, "class", 0, 5) == 0 && after + 1 < code.End && s[after] != '(' && !IsNamePart(s[after]);

			if (isClass && s[after] == ' ' && IsNamePart(s[after + 1]))
				at = after + 1;
			else if (isClass || code.Kind == Parsing.FunctionKind.Arrow)
			{
				// name = class { .. } and name = () => ..
				int end = SkipBack(s, at);
				at = -1;

				if (end > 0 && s[end - 1] == '=')
					for (at = SkipBack(s, end - 1); at > 0 && IsNamePart(s[at - 1]); at--) { }
			}
			else
				at = Math.Max(at, s.IndexOf('(', at, code.End - at));

			name = null;

			if (at >= 0 && map.Find(at, out k, out line, out column, out name) && name != null || isClass)
				return name;

			return caller != null && ReferenceEquals(caller.Source, code.Source) && map.Find(Places.Find(caller.Places, Math.Max(pc, 0)), out k, out line, out column, out name) ? name : null;
		}

#else
		void PlaceOf(FunctionCode code, int position, out string file, out int line, out int column)
		{
			file = code.File;
			LineOf(code, position, out line, out column);
		}

		static string WrittenName(FunctionCode code, FunctionCode caller, int pc) { return null; }
#endif

		const int MostTraced = 100;
		readonly TraceFrame[] m_Traced = new TraceFrame[MostTraced + 1]; // for Frames, empty outside
		Name NameStack, NameTraceLimit;
		JsFunction m_ErrorConstructor;
		readonly Many<JsFunction> m_ErrorConstructors = new Many<JsFunction>();
		JsFunction m_ThrownIn; // where the error that is on its way was thrown
		int m_ThrownPc;

		int TraceLimit()
		{
			int slot = m_ErrorConstructor != null ? m_ErrorConstructor.Shape.Find(NameTraceLimit) : -1;

			if (slot < 0 || !m_ErrorConstructor.Slot(slot).IsNumber)
				return 0;

			double limit = m_ErrorConstructor.Slot(slot).Number;
			return limit > 0 ? (int)Math.Min(limit, MostTraced) : 0;
		}

		// The functions that are running, the innermost first. until: only those that called this one.
		TraceFrame[] Frames(int limit, JsFunction until = null)
		{
			if (limit == 0 || m_FrameCount == 0)
				return new TraceFrame[0];

			// How many there are is known at the end.
			TraceFrame[] all = m_Traced;
			int count = 0;
			bool found = until == null, fromLibrary = m_NativeTop > 0;

			for (int k = m_FrameCount - 1; k >= 0 && count < limit; k--)
			{
				ref Frame frame = ref m_Frames[k];
				FunctionCode code = frame.Function.Code;
				int pc = k == m_FrameCount - 1 ? m_Pc : frame.Pc;

				// A function of C# has no frame, but the call that made it run is the last instruction of this one, and its function still in the register.
				if (fromLibrary && pc > 0 && pc <= code.Code.Length)
				{
					Instr call = code.Code[pc - 1];
					int a = frame.Base + call.A;

					if ((call.Op >= Op.Call && call.Op <= Op.New) && Stack[a].IsFunction && ((JsFunction)Stack[a].Object).Native != null)
					{
						var f = (JsFunction)Stack[a].Object;

						object self = call.Op == Op.New ? null : Stack[a + 1].Object;

						// call and apply are nowhere, only what they call.
						if (self is JsFunction called && (f.Name == "call" || f.Name == "apply"))
						{
							f = called.Native != null && called != f ? called : null;
							self = null;
						}

						if (f != null && f.Name != null && f.Name.StartsWith("bound ", StringComparison.Ordinal))
							f = null;

						// `new Error` itself is not a part of the way to the error.
						if (!found)
							found = f == until;
						else if (f != null && (m_ErrorConstructors.IndexOf(f) < 0 || count > 0))
							all[count++] = new TraceFrame { Function = f, This = self, Pc = -1, Constructs = call.Op == Op.New };
					}
				}

				fromLibrary = frame.FromHost;

				if (!found)
					found = frame.Function == until;
				else if (count < limit)
					all[count++] = new TraceFrame { Function = frame.Function, This = Stack[frame.Base].Object, Pc = Math.Max(0, pc - 1), Constructs = frame.Constructs };
			}

			if (m_Reaction != null && found && count < limit)
				AddWaiting(all, ref count, limit);

			var frames = new TraceFrame[count];
			Array.Copy(all, frames, count);
			Array.Clear(all, 0, count);

			Charge(24 + 32 * count);
			return frames;
		}

		// The functions that wait for the one that runs now, by the promises between them. It has to be now: when somebody reads the stack, they wait no longer.
		// A promise for which more than one thing waits ends the way.
		void AddWaiting(TraceFrame[] frames, ref int count, int limit)
		{
			JsObject promise = PromiseBehind(m_Reaction);

			while (promise != null && count < limit)
			{
				Waiting first = ((PromiseData)promise.Data).First;

				if (first == null || first.Next != null)
					return;

				var next = first as Reaction;
				var g = first as Generator;
				var combined = (next?.OnFulfilled?.Data ?? next?.OnRejected?.Data) as Combined ?? next?.OnRejected?.Data as Combined;

				if (g != null || combined != null && combined.Kind != Combination.Race)
					frames[count++] = g != null ? new TraceFrame { Function = g.Function, This = g.Registers?[0].Object, Pc = Math.Max(0, g.Pc - 1), Waits = true }
						: new TraceFrame { This = combined, Pc = (next.OnFulfilled?.Data == combined ? next.OnFulfilled : next.OnRejected).InstanceSlots, Waits = true };

				promise = combined != null ? combined.Target.Promise : PromiseBehind(first);
			}
		}

		// The promise that is settled when what waits has run.
		static JsObject PromiseBehind(Waiting one)
		{
			if (one is Generator g)
				return g.Requests == null ? g.Promise : g.Requests.Count > g.Requests.First ? g.Requests.Items[g.Requests.First].Promise : null;

			// then(resolve, reject) with the functions of a promise: that one goes the same way.
			var r = (Reaction)one;
			var other = r.OnRejected != null ? r.OnRejected.Data as PlainObject : null;
			return other != null && other.Data is PromiseData ? other : r.Target.Promise;
		}

		// The text of a property that is plain data, without calling anything.
		string PlainText(JsObject o, Name name, string missing)
		{
			for (; o != null; o = Above(o))
			{
				int slot = o.Shape.Find(name);

				if (slot >= 0)
					return o.Slot(slot).IsText ? Rope.TextOf(o.Slot(slot).Object) : missing;
			}

			return missing;
		}

		string HeaderOf(JsObject o)
		{
			string name = PlainText(o, NameName, "Error"), message = PlainText(o, NameMessage, "");
			return message.Length == 0 ? name : name.Length == 0 ? message : name + ": " + message;
		}

		string TraceText(string header, TraceFrame[] frames)
		{
			var text = new StringBuilder(header);
			Charge(2 * header.Length);
			CountOnly(header.Length >> 4);

			for (int k = 0; k < frames.Length; k++)
			{
				text.Append("\n    at ");
				AppendFrame(text, frames[k], k + 1 < frames.Length ? frames[k + 1] : default(TraceFrame));
			}

			return text.ToString();
		}

		void AppendFrame(StringBuilder text, TraceFrame f, TraceFrame caller)
		{
			if (f.Waits)
				text.Append("async ");

			if (f.Function == null)
			{
				Combination kind = ((Combined)f.This).Kind;
				text.Append(kind == Combination.All ? "Promise.all" : kind == Combination.Any ? "Promise.any" : "Promise.allSettled").Append(" (index ").Append(f.Pc).Append(')');
				return;
			}

			FunctionCode code = f.Function.Code;
			string name = code != null && code.IsTop ? "" : NameNow(f.Function) ?? "", written = code != null && !code.IsTop ? WrittenName(code, caller.Function?.Code, caller.Pc) : null;

			if (f.Constructs)
				name = "new " + (name.Length > 0 ? name : "<anonymous>");
			else if (f.This is JsObject o && o != Global && (code == null || code.Kind != Parsing.FunctionKind.Arrow && !code.IsTop))
			{
				string of = o is JsFunction c ? c.IsClass || c.Constructs ? ClassName(c) : "Function" : TypeName(o);

				if (of.Length > 0 && !name.StartsWith(of + ".", StringComparison.Ordinal))
					name = of + "." + (name.Length > 0 ? name : "<anonymous>");
			}
			else if (f.This is string && code == null)
				name = "String." + name;

			if (written != null)
				name = f.Constructs ? "new " + written : written;

			string place = code == null ? "<anonymous>" : PlaceOf(code, f.Pc);
			text.Append(name.Length > 0 ? name + " (" + place + ")" : place);
		}

		string ClassName(JsFunction f) { return (f.Code != null ? WrittenName(f.Code, null, 0) : null) ?? NameNow(f); }

		// A script can give a function another name; bundlers do it to keep the one that a person wrote.
		string NameNow(JsFunction f)
		{
			int slot = f.Code != null && f.Shape != null ? f.Shape.Find(NameName) : -1;
			return slot >= 0 && f.Slot(slot).IsText ? Rope.TextOf(f.Slot(slot).Object) : f.Name;
		}

		// The name of the function that made an object, by its prototype, or what it calls itself: JSON. The nearest of both, since a class can extend one with a tag.
		string TypeName(JsObject o)
		{
			for (JsObject p = o; p != null; p = Above(p))
			{
				int slot = p.Shape.Find(SymbolToStringTag);

				if (slot >= 0 && p.Slot(slot).IsText)
					return Rope.TextOf(p.Slot(slot).Object);

				if (p != o && o.Kind != ObjectKind.Function && (slot = p.Shape.Find(NameConstructor)) >= 0)
					return p.Slot(slot).IsFunction ? ClassName((JsFunction)p.Slot(slot).Object) ?? "Object" : "Object";
			}

			return "Object";
		}

		readonly LineMarks[] m_LineMarks = new LineMarks[4]; // the last long texts that were asked for
		int m_NextMarks;

		void LineOf(FunctionCode code, int position, out int line, out int column)
		{
			if (code.From != null)
			{
				Places.LineOf(code, position, out line, out column);
				return;
			}

			string source = code.Source;

			if (source.Length < LineMarks.Shortest)
			{
				Places.LineOf(source, position, out line, out column);
				return;
			}

			LineMarks marks = Array.Find(m_LineMarks, m => m != null && (object)m.Source == source);

			if (marks == null)
				m_LineMarks[m_NextMarks++ & 3] = marks = new LineMarks(source);

			marks.LineOf(position, out line, out column);
		}

		string PlaceOf(FunctionCode code, int pc)
		{
			string file;
			int line, column;
			PlaceOf(code, Places.Find(code.Places, Math.Max(pc, 0)), out file, out line, out column);
			return Places.Text(file, line, column);
		}

		// ---- the text in the source of what was called, taken apart or iterated, for "a.b(...).c is not a function": only when there is such an error ----

		const string Something = "(intermediate value)";

		static bool IsNamePart(char c) { return c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '_' || c == '$' || c == '#' || c >= 128; }

		static bool IsBlank(char c) { return c == ' ' || c == '\n' || c == '\t' || c == '\r'; }

		static int SkipBack(string s, int end)
		{
			while (end > 0 && IsBlank(s[end - 1])) end--;

			return end;
		}

		static bool IsWord(string s)
		{
			switch (s)
			{
				case "return": case "typeof": case "case": case "in": case "of": case "new": case "void": case "delete": case "throw": case "await": case "yield": case "else": case "do": case "if": case "while": case "for": case "super": case "instanceof":
					return true;
				default:
					return false;
			}
		}

		// The expression that ends at `end`, where names, calls, brackets, literals and parentheses around them count, and where it starts. start is -1 when it is
		// something else.
		static string TextBefore(string s, int end, int depth, out int start)
		{
			start = -1;
			end = SkipBack(s, end);

			if (end <= 0 || depth > 20)
				return Something;

			char last = s[end - 1];
			int k = end;

			if (IsNamePart(last))
			{
				while (k > 0 && IsNamePart(s[k - 1])) k--;

				string name = s.Substring(k, end - k);

				if (name == "super")
					return Something;

				start = k;
				int point = SkipBack(s, k);

				if (point == 0 || s[point - 1] != '.' || point > 1 && s[point - 2] == '.')
					return name;

				bool optional = point > 1 && s[point - 2] == '?';
				return TextBefore(s, optional ? point - 2 : point - 1, depth + 1, out start) + (optional ? "?." : ".") + name;
			}

			if (last == '"' || last == '\'' || last == '`')
			{
				for (k = end - 2; k >= 0 && (s[k] != last || k > 0 && s[k - 1] == '\\'); k--) { }

				if (k < 0 || last == '`' && s.IndexOf("${", k, end - k, StringComparison.Ordinal) >= 0 || end - k > 60)
					return Something;

				start = k;
				return "\"" + s.Substring(k + 1, end - k - 2) + "\"";
			}

			if (last != ')' && last != ']' && last != '}')
				return Something;

			char open = last == ')' ? '(' : last == ']' ? '[' : '{';
			int level = 0;

			for (k = end - 1; k >= 0; k--)
			{
				char c = s[k];

				if (c == '"' || c == '\'' || c == '`')
				{
					for (k--; k >= 0 && s[k] != c; k--) { }
				}
				else if (c == last)
					level++;
				else if (c == open && --level == 0)
					break;
			}

			if (k < 0)
				return Something;

			string inside = s.Substring(k + 1, end - k - 2).Trim();
			int from = SkipBack(s, k), word = from, at;

			while (word > 0 && IsNamePart(s[word - 1])) word--;

			bool optionalCall = from > 1 && s[from - 1] == '.' && s[from - 2] == '?';
			bool follows = last != '}' && from > 0 && (optionalCall || s[from - 1] == ')' || s[from - 1] == ']' || word < from && !IsWord(s.Substring(word, from - word)));

			if (!follows)
			{
				if (last != ')')
				{
					start = inside.Length == 0 ? k : -1;
					return inside.Length == 0 ? open + "" + last : Something;
				}

				// (o.b)(): what is in the parentheses, if it is all of it.
				string whole = TextBefore(s, end - 1, depth + 1, out at);

				if (at < 0 || SkipBack(s, at) != k + 1)
					return Something;

				start = k;
				return whole;
			}

			string callee = TextBefore(s, optionalCall ? from - 2 : from, depth + 1, out start);

			if (last == ')')
				return callee + "(...)";

			if (inside.Length > 2 && (inside[0] == '"' || inside[0] == '\'') && inside.IndexOf(inside[0], 1) == inside.Length - 1)
				return callee + "." + inside.Substring(1, inside.Length - 2);

			return callee + "[" + (inside.Length > 40 ? "..." : inside) + "]";
		}

		// Behind the bracket that closes the one at k, or -1.
		static int Behind(string s, int k)
		{
			int level = 0;

			for (; k < s.Length; k++)
			{
				char c = s[k];

				if (c == '"' || c == '\'' || c == '`')
				{
					for (k++; k < s.Length && s[k] != c; k++)
						if (s[k] == '\\')
							k++;
				}
				else if (c == '(' || c == '[' || c == '{')
					level++;
				else if ((c == ')' || c == ']' || c == '}') && --level == 0)
					return k + 1;
			}

			return -1;
		}

		// The expression that begins at a place, or null if it is none of names, calls and brackets.
		static string TextFrom(string s, int at)
		{
			int end = at, start;

			while (end >= 0 && end < s.Length)
			{
				char c = s[end];

				if (IsNamePart(c))
					end++;
				else if (c == '(' || c == '[' || c == '{' && end == at)
					end = Behind(s, end);
				else if ((c == '.' || c == '?' && end + 1 < s.Length && s[end + 1] == '.') && end + 2 < s.Length && s[end + 2] != '.')
					end += c == '.' ? 1 : 2;
				else
					break;
			}

			if (end <= at)
				return null;

			string text = TextBefore(s, end, 0, out start);

			// An operator behind it makes it a part of something else.
			while (end < s.Length && IsBlank(s[end])) end++;

			return start == at && (end == s.Length || ";,)]}".IndexOf(s[end]) >= 0 || s[end - 1] == '\n') ? text : null;
		}

		// Of the call or the name at an instruction.
		static string SourceAt(FunctionCode code, int pc)
		{
			string s = code.Source;

			if (s == null)
				return code.Code[pc].Op == Op.Call || code.Code[pc].Op == Op.New ? NameOf(code, pc, code.Code[pc].A) : Something;

			int at = Places.Find(code.Places, pc), end = at, start;

			if (string.CompareOrdinal(s, at, "new", 0, 3) == 0 && at + 3 < s.Length && !IsNamePart(s[at + 3]))
			{
				for (end = at += 3; end < s.Length && (IsNamePart(s[end]) || s[end] == '.' || IsBlank(s[end])); end++) { }

				string name = s.Substring(at, end - at).Trim();

				if (name.Length == 0 && s[end] == '(')
					return TextBefore(s, Behind(s, end), 0, out start);

				return name.Length > 0 && name.IndexOf(' ') < 0 ? name : Something;
			}

			while (end < s.Length && IsNamePart(s[end])) end++;

			// `?.(`
			if (end == at && string.CompareOrdinal(s, at, "[", 0, 1) == 0)
				end = Behind(s, at);

			return TextBefore(s, end, 0, out start);
		}

		// The same without the source, from the instructions that put it into the register: the names of variables are not in the code, those of globals and properties are.
		static string NameOf(FunctionCode code, int pc, int register, int depth = 0)
		{
			for (int k = pc - 1; k >= 0 && depth < 10; k--)
			{
				Instr i = code.Code[k];

				// Those that only look at it.
				if (i.A != register || i.Op == Op.MathStart || i.Op == Op.MathEnd || i.Op == Op.KnownCall || i.Op == Op.JmpNullish)
					continue;

				return i.Op == Op.GetGlobal ? code.Names[i.C].ToString() : i.Op == Op.Self || i.Op == Op.GetField ? NameOf(code, k, i.B, depth + 1) + "." + code.Names[i.C] : Something;
			}

			return Something;
		}

		// The instruction that runs and its function, when it was not a function of C# that failed.
		bool Running(out FunctionCode code, out int pc)
		{
			code = null;
			pc = 0;

			if (m_FrameCount == 0)
				return false;

			code = m_Frames[m_FrameCount - 1].Function.Code;
			pc = m_Pc - 1;
			return pc >= 0 && pc < code.Code.Length && (code.Code[pc].Op < Op.Call || code.Code[pc].Op > Op.New);
		}

		// const { name } = v, where v is undefined or null; name is null for a pattern without one.
		bool NotTakenApart(ref Value v, string name)
		{
			FunctionCode code;
			int pc;
			string what = null, value = v.Is(Tag.Null) ? "null" : "undefined";

			if (Running(out code, out pc) && code.Source != null)
			{
				string s = code.Source;
				int k = Places.Find(code.Places, pc);

				// From the name to the end of its pattern, and over the =.
				if (name != null)
					for (; k < s.Length && s[k] != '}'; k++)
						if (s[k] == '{' || s[k] == '[' || s[k] == '(')
						{
							int end = Behind(s, k);
							k = end < 0 ? s.Length : end - 1; // -1: a quote in a pattern has led it astray
						}

				for (k = name != null ? k + 1 : k; k < s.Length && IsBlank(s[k]); k++) { }

				if (name == null)
					what = TextFrom(s, k);
				else if (k + 1 < s.Length && s[k] == '=')
				{
					for (k++; k < s.Length && IsBlank(s[k]); k++) { }

					what = TextFrom(s, k);
				}
			}

			return FailType("Cannot destructure " + (name != null ? "property '" + name + "' of " : "") + "'" + (what ?? value) + "' as it is " + value + ".");
		}

		bool NotIterable(ref Value v)
		{
			FunctionCode code;
			int pc;
			string what = Running(out code, out pc) && code.Source != null ? TextFrom(code.Source, Places.Find(code.Places, pc)) : null;
			return FailType(what != null ? what + " is not iterable" : Described(ref v) + " is not iterable (cannot read property Symbol(Symbol.iterator))");
		}

		// A value in a message: `number 5`, `string "a"`, `object null`, or `#<Name>` for an object.
		string Described(ref Value v)
		{
			switch (v.Type)
			{
				case Tag.Undefined: return "undefined";
				case Tag.Null: return "object null";
				case Tag.Symbol: return TextOf(v);
				case Tag.String: case Tag.Rope: return "string \"" + Shortened(TextOf(v)) + "\"";
				case Tag.Object: case Tag.Array: return "object";
				case Tag.Function: return "function";
				default: return TypeOf(ref v) + " " + TextOf(v);
			}
		}

		internal static string Shortened(string s) { return s.Length > 100 ? s.Substring(0, 100) + "..." : s; }

		// An object by its class: #<Object>, or [object Date] if it has a toString of its own.
		string ClassOf(JsObject o)
		{
			if (o.Kind == ObjectKind.Error)
				return HeaderOf(o);

			int slot = -1;
			JsObject from = o;

			for (; from != null && (slot = from.Shape.Find(NameToString)) < 0; from = from.Shape.Proto) { }

			if (from == ObjectProto)
				return "#<" + TypeName(o) + ">";

			Value inner = Unbox(Value.Of(o));
			string kind = o.Kind == ObjectKind.RegExp ? "RegExp" : inner.IsText ? "String" : inner.IsNumber ? "Number" : inner.IsBoolean ? "Boolean" : inner.Type == Tag.Symbol ? "Symbol" : o.Data is DateData ? "Date" : "Object";
			return "[object " + PlainText(o, SymbolToStringTag, kind) + "]";
		}

		string NameOfObject(ref Value v)
		{
			return v.IsArray ? "[object Array]" : v.IsFunction ? "function '" + Shortened(TextOf(v)) + "'" : v.HasProperties ? ClassOf((JsObject)v.Object) : TypeOf(ref v) + " '" + Shortened(TextOf(v)) + "'";
		}

		string NameOfObject(JsObject o)
		{
			Value v = Value.Of(o);
			return NameOfObject(ref v);
		}

		string ReadOnly(object name, ref Value v)
		{
			return "Cannot assign to read only property '" + name + "' of " + (v.IsFunction || !v.HasProperties ? "" : "object '") + NameOfObject(ref v) + (v.IsFunction || !v.HasProperties ? "" : "'");
		}

		// The function of C# that runs, for the messages that many of them share.
		string NativeName(int at)
		{
			TraceFrame[] frames = Frames(1);
			JsFunction f = frames.Length > 0 && frames[0].Pc < 0 ? frames[0].Function : null;
			return f == null ? "this function" : (Stack[at].IsFunction ? ((JsFunction)Stack[at].Object).Name + "." : "") + f.Name;
		}

		void SetupTraces()
		{
			NameStack = NameOf("stack", true);
			NameTraceLimit = NameOf("stackTraceLimit", true);
			m_ErrorConstructor = (JsFunction)Global.Slot(Global.Shape.Find(NameOf("Error", true))).Object;
			PropertiesOf(m_ErrorConstructor);
			Define(m_ErrorConstructor, NameTraceLimit, Flags.All, Value.Of(10.0));

			foreach (string name in m_ErrorProtos.Keys)
			{
				var f = (JsFunction)Global.Slot(Global.Shape.Find(NameOf(name, true))).Object;
				m_ErrorConstructors.Add(f);

				if (f != m_ErrorConstructor)
				{
					PropertiesOf(f);
					SetPrototype(f, m_ErrorConstructor);
				}
			}

			// One pair for all errors, where V8 gives each error a property of its own.
			Getter(m_ErrorProtos["Error"], "stack", (r, at, n, to) =>
			{
				var trace = (r.Stack[at].Object as JsObject)?.Data as Trace;


				if (trace == null)
					return r.Return(to, Value.Undefined);

				if (trace.Header == null)
					trace.Header = r.HeaderOf((JsObject)r.Stack[at].Object);

				return r.Work(100 * trace.Frames.Length) && r.Return(to, r.TraceText(trace.Header, trace.Frames));
			}, (r, at, n, to) =>
			{
				if (r.Stack[at].HasProperties)
					r.Define(r.ObjectOf(ref r.Stack[at]), r.NameStack, Flags.Writable | Flags.Configurable, r.Argument(at, n, 0));

				return r.Return(to, Value.Undefined);
			});
			Method(m_ErrorConstructor, "isError", 1, (r, at, n, to) => { Value v = r.Argument(at, n, 0); return r.Return(to, v.IsObject && ((JsObject)v.Object).Kind == ObjectKind.Error); });
			Method(m_ErrorConstructor, "captureStackTrace", 2, (r, at, n, to) =>
			{
				JsObject o = n > 0 ? r.ObjectOf(ref r.Stack[at + 1]) : null;

				if (o == null)
					return r.FailType("Invalid object passed to captureStackTrace");

				// The first of the frames is captureStackTrace itself.
				Value until = r.Argument(at, n, 1);
				TraceFrame[] frames = r.Frames(r.TraceLimit() + 1, until.IsFunction ? (JsFunction)until.Object : null);

				if (!until.IsFunction && frames.Length > 0)
					frames = new ArraySegment<TraceFrame>(frames, 1, frames.Length - 1).ToArray();
				else if (frames.Length > r.TraceLimit())
					Array.Resize(ref frames, r.TraceLimit());

				r.Define(o, r.NameStack, Flags.Writable | Flags.Configurable, Value.Of(r.TraceText(r.HeaderOf(o), frames)));
				return r.Return(to, Value.Undefined);
			});
		}

		// A text that a script asked for and that is wrong. False.
		internal bool FailRefused(JsError e)
		{
			Fail("SyntaxError", (e.Text ?? e.Message).Substring("SyntaxError: ".Length)); // the place is in its stack
			var trace = (Error.Object as JsObject)?.Data as Trace;

			if (trace != null)
			{
				trace.Header = e.ScriptStack;
				trace.Refused = e;
			}

			return false;
		}

		// What C# gets for an error that no script caught, or that UnhandledRejection told the host about.
		public JsError ErrorFor(Value error)
		{
			string text, name = null, stack = null;
			var trace = (error.Object as JsObject)?.Data as Trace;

			if (trace != null && trace.Refused != null)
			{
				m_ThrownIn = null;
				m_Stopped &= m_NativeDepth > 0;
				return trace.Refused;
			}

			JsFunction f = m_ThrownIn;
			int pc = m_ThrownPc;
			bool isLimit = m_Stopped && trace != null, isStopped = m_Stopped && m_NativeDepth > 0; // a script waits below: it ends too
			m_Stopped = false;

			// The error of a limit has no time and no memory left for a method.
			text = isLimit ? HeaderOf((JsObject)error.Object) : ToText(ref error);

			if (text == null)
				text = "an error without a text";

			m_Stopped = isStopped;

			if (trace != null)
			{
				name = PlainText((JsObject)error.Object, NameName, "Error");
				stack = TraceText(text, trace.Frames);

				foreach (TraceFrame one in trace.Frames)
					if (one.Pc >= 0 && one.Function != null)
					{
						f = one.Function;
						pc = one.Pc;
						break;
					}
			}

			m_ThrownIn = null;

			if (f == null)
				return new JsError(text) { Text = text, Name = name, ScriptStack = stack ?? text };

			FunctionCode code = f.Code;
			string file;
			int line, column;
			PlaceOf(code, Places.Find(code.Places, pc), out file, out line, out column);
			string place = Places.Text(file, line, column);
			return new JsError(text + " (" + place + ")") { Text = text, Name = name, File = file, Line = line, Column = column, ScriptStack = stack ?? text + "\n    at " + place };
		}
	}
}
