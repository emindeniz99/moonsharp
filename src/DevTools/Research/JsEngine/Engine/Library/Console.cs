#if !JSENGINE_NO_CONSOLE_TEXT || UNITY_EDITOR || DEVELOPMENT_BUILD || JSENGINE_DEBUGGER // a tick of a Unity game: LeftOut.cs. The debugger shows variables with it
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace JsEngine
{
	public enum ConsoleLevel { Debug, Log, Info, Warn, Error }

	sealed partial class Runtime
	{
		// Where console.log and the others go: one text for each call, which can have several lines. Nothing is printed, and no text made, without it.
		public Action<ConsoleLevel, string> Console;
		// How many characters one call prints before the rest becomes "...", how many of an object, and how deep the objects in it are shown.
		public int ConsoleLength = 100000, ConsoleObjectLength = 10000, ConsoleDepth = 2;

		// Null until a script counts or times: the first Dictionary of two types costs IL2CPP more than the whole console.
		Dictionary<string, System.Diagnostics.Stopwatch> m_Timers;
		Dictionary<string, int> m_Counters;
		string m_Indentation = "";

		const int MostLabels = 1000;

		void VisitConsole(MemoryMeter meter)
		{
			if (m_Timers != null)
				foreach (string label in m_Timers.Keys)
					meter.Add(label);

			if (m_Counters != null)
				foreach (string label in m_Counters.Keys)
					meter.Add(label);
		}

		void SetupConsole()
		{
			var o = new PlainObject(ObjectShape);
			Define(Global, NameOf("console", true), Flags.Writable | Flags.Configurable, Value.Of(o));

			Method(o, "log", 0, (r, at, n, to) => r.Print(ConsoleLevel.Log, at, 0, n, "", to));
			Method(o, "info", 0, (r, at, n, to) => r.Print(ConsoleLevel.Info, at, 0, n, "", to));
			Method(o, "warn", 0, (r, at, n, to) => r.Print(ConsoleLevel.Warn, at, 0, n, "", to));
			Method(o, "error", 0, (r, at, n, to) => r.Print(ConsoleLevel.Error, at, 0, n, "", to));
			Method(o, "debug", 0, (r, at, n, to) => r.Print(ConsoleLevel.Debug, at, 0, n, "", to));

			Method(o, "trace", 0, (r, at, n, to) =>
			{
				if (r.Console == null)
					return r.Return(to, Value.Undefined);

				string text;
				TraceFrame[] frames = r.Frames(r.TraceLimit() + 1);

				if (frames.Length > 0)
					frames = new ArraySegment<TraceFrame>(frames, 1, frames.Length - 1).ToArray();

				return r.Format(at, 0, n, out text) && r.Print(ConsoleLevel.Error, r.TraceText(text.Length > 0 ? "Trace: " + text : "Trace", frames), to);
			});
			Method(o, "assert", 0, (r, at, n, to) =>
			{
				if (n > 0 && r.Stack[at + 1].Truthy)
					return r.Return(to, Value.Undefined);

				bool isText = n > 1 && r.Stack[at + 2].IsText;
				return r.Print(ConsoleLevel.Error, at, 1, n, n < 2 ? "Assertion failed" : isText ? "Assertion failed: " : "Assertion failed ", to);
			});
			Method(o, "count", 0, (r, at, n, to) =>
			{
				string label;
				int count;

				if (!r.LabelArgument(at, n, out label))
					return false;

				r.m_Counters = r.m_Counters ?? new Dictionary<string, int>();
				r.m_Counters.TryGetValue(label, out count);

				if (r.m_Counters.Count >= MostLabels)
					r.m_Counters.Clear();

				r.m_Counters[label] = ++count;

				if (r.Console == null)
					return r.Return(to, Value.Undefined);

				return r.Print(ConsoleLevel.Log, label + ": " + count, to);
			});
			Method(o, "countReset", 0, (r, at, n, to) =>
			{
				string label;
				return r.LabelArgument(at, n, out label) && (r.m_Counters != null && r.m_Counters.Remove(label) ? r.Return(to, Value.Undefined) : r.Print(ConsoleLevel.Warn, "Warning: Count for '" + label + "' does not exist", to));
			});
			Method(o, "time", 0, (r, at, n, to) =>
			{
				string label;

				if (!r.LabelArgument(at, n, out label))
					return false;

				r.m_Timers = r.m_Timers ?? new Dictionary<string, System.Diagnostics.Stopwatch>();

				if (r.m_Timers.ContainsKey(label))
					return r.Print(ConsoleLevel.Warn, "Warning: Label '" + label + "' already exists for console.time()", to);

				if (r.m_Timers.Count >= MostLabels)
					r.m_Timers.Clear();

				r.m_Timers[label] = System.Diagnostics.Stopwatch.StartNew();
				return r.Return(to, Value.Undefined);
			});
			Method(o, "timeEnd", 0, (r, at, n, to) => r.PrintTime(at, n, to, "timeEnd"));
			Method(o, "timeLog", 0, (r, at, n, to) => r.PrintTime(at, n, to, "timeLog"));

			foreach (string name in new[] { "group", "groupCollapsed" })
				Method(o, name, 0, (r, at, n, to) =>
				{
					if (n > 0 && !r.Print(ConsoleLevel.Log, at, 0, n, "", to))
						return false;

					if (r.m_Indentation.Length < 100)
						r.m_Indentation += "  ";

					return r.Return(to, Value.Undefined);
				});

			Method(o, "groupEnd", 0, (r, at, n, to) =>
			{
				r.m_Indentation = r.m_Indentation.Substring(Math.Min(2, r.m_Indentation.Length));
				return r.Return(to, Value.Undefined);
			});
			Method(o, "dir", 0, (r, at, n, to) =>
			{
				double depth = r.ConsoleDepth;

				if (n > 1 && r.Stack[at + 2].IsObject)
				{
					var options = (JsObject)r.Stack[at + 2].Object;
					int slot = options.Shape.Find(r.NameOf("depth", true));

					if (slot >= 0)
						depth = options.Slot(slot).IsNumber ? options.Slot(slot).Number : options.Slot(slot).Is(Tag.Null) ? 1000 : depth;
				}

				return r.Console == null ? r.Return(to, Value.Undefined) : r.Print(ConsoleLevel.Log, new Inspector(r, (int)Math.Max(-1, Math.Min(depth, 1000))).Show(r.Argument(at, n, 0)), to);
			});
			Method(o, "table", 1, (r, at, n, to) =>
			{
				if (r.Console == null)
					return r.Return(to, Value.Undefined);

				string table = n > 0 && r.Stack[at + 1].HasProperties ? new Inspector(r, 0).Table(r.ObjectOf(ref r.Stack[at + 1]), n > 1 && r.Stack[at + 2].IsArray ? (JsArray)r.Stack[at + 2].Object : null) : null;
				return table != null ? r.Print(ConsoleLevel.Log, table, to) : r.Print(ConsoleLevel.Log, at, 0, Math.Min(n, 1), "", to);
			});
		}

		bool LabelArgument(int at, int count, out string label)
		{
			label = "default";
			return count == 0 || Stack[at + 1].IsUndefined || (label = ToText(ref Stack[at + 1])) != null;
		}

		bool PrintTime(int at, int count, int to, string method)
		{
			string label, text = "";
			System.Diagnostics.Stopwatch since;

			if (!LabelArgument(at, count, out label))
				return false;

			if (Console == null)
			{
				if (method == "timeEnd")
					m_Timers?.Remove(label);

				return Return(to, Value.Undefined);
			}

			if (m_Timers == null || !m_Timers.TryGetValue(label, out since))
				return Print(ConsoleLevel.Warn, "Warning: No such label '" + label + "' for console." + method + "()", to);

			double ms = since.Elapsed.TotalMilliseconds;

			if (method == "timeEnd")
				m_Timers?.Remove(label);
			else if (count > 1 && !Format(at, 1, count, out text))
				return false;

			string time = ms >= 1000 ? (ms / 1000).ToString("F3", CultureInfo.InvariantCulture) + "s" : ms.ToString("F3", CultureInfo.InvariantCulture) + "ms";
			return Print(ConsoleLevel.Log, label + ": " + time + (text.Length > 0 ? " " + text : ""), to);
		}

		bool Print(ConsoleLevel level, int at, int first, int count, string before, int to)
		{
			string text = "";
			return Console == null ? Return(to, Value.Undefined) : Format(at, first, count, out text) && Print(level, before + text, to);
		}

		bool Print(ConsoleLevel level, string text, int to)
		{
			if (Console == null)
				return Return(to, Value.Undefined);

			if (text.Length > ConsoleLength)
				text = text.Substring(0, ConsoleLength) + "...";

			if (m_Indentation.Length > 0)
				text = m_Indentation + text.Replace("\n", "\n" + m_Indentation);

			if (m_Stopped || !Work(100 + text.Length))
				return false;

			Console(level, text);
			return Return(to, Value.Undefined);
		}

		// The arguments from `first` on as one text: the % of the first one, and then the others behind spaces.
		bool Format(int at, int first, int count, out string text)
		{
			var b = new StringBuilder();
			int next = at + 1 + first, end = at + 1 + count;
			text = "";

			if (end - next > 1 && Stack[next].IsText)
			{
				string s = Rope.TextOf(Stack[next++].Object);
				int from = 0;

				for (int k = 0; k + 1 < s.Length && b.Length <= ConsoleLength; k++)
				{
					if (s[k] != '%')
						continue;

					char c = s[k + 1];

					if (c != '%' && (next == end || "sdifjoOc".IndexOf(c) < 0))
						continue;

					Append(b, s, from, k);
					from = k + 2;
					k++;

					if (c == '%')
						b.Append('%');
					else if (!Directive(b, c, ref Stack[next++]))
						return false;
				}

				Append(b, s, from, s.Length);

				if (next < end)
					b.Append(' ');
			}

			for (; next < end && b.Length <= ConsoleLength; next++)
			{
				string one = Stack[next].IsText ? Rope.TextOf(Stack[next].Object) : new Inspector(this, ConsoleDepth).Show(Stack[next]);
				Append(b, one, 0, one.Length);

				if (next + 1 < end)
					b.Append(' ');
			}

			text = b.ToString();
			return Work(text.Length);
		}

		// Not much more than Print will show.
		void Append(StringBuilder b, string s, int from, int end)
		{
			b.Append(s, from, Math.Max(0, Math.Min(end - from, ConsoleLength + 1 - b.Length)));
		}

		bool Directive(StringBuilder b, char c, ref Value v)
		{
			string text;
			double d;

			switch (c)
			{
				case 'c':
					return true;
				case 's':
					// An object only with a toString of the script.
					if (v.IsText || v.IsFunction || v.Is(Tag.Symbol) || v.HasProperties && HasOwnText((JsObject)v.Object))
					{
						Value self = v;

						if (v.Is(Tag.Symbol))
							text = v.Object.ToString();
						else if ((text = ToText(ref self)) == null)
							return false;

						Append(b, text, 0, text.Length);
					}
					else
						b.Append(new Inspector(this, 0).Show(v));

					return true;
				case 'd':
				case 'i':
				case 'f':
					if (v.Is(Tag.BigInt) && c != 'f')
					{
						b.Append(new Inspector(this, 0).Show(v));
						return true;
					}

					if (v.Is(Tag.BigInt))
						d = BigInts.ToNumber((BigInt)v.Object);
					else if (v.Is(Tag.Symbol) || v.HasProperties && c != 'd')
						d = double.NaN;
					else if (c != 'd' && v.IsText)
						d = NumberAtStart(Rope.TextOf(v.Object), c == 'f');
					else if (c != 'd' && !v.IsNumber)
						d = double.NaN;
					else
					{
						Value self = v;

						if (!ToNumber(ref self, out d))
							return false;
					}

					if (c == 'i')
						d = double.IsInfinity(d) ? double.NaN : Math.Truncate(d) + 0.0; // no -0

					b.Append(Inspector.Number(d));
					return true;
				default:
					b.Append(new Inspector(this, c == 'o' ? 4 : ConsoleDepth).Show(v));
					return true;
			}
		}

		bool HasOwnText(JsObject o)
		{
			for (; o != null; o = Above(o))
			{
				int slot = (o.Kind == ObjectKind.Function ? PropertiesOf((JsFunction)o) : o).Shape.Find(NameToString);

				if (slot >= 0)
					return o.Slot(slot).IsFunction && ((JsFunction)o.Slot(slot).Object).Code != null;
			}

			return false;
		}

		static double NumberAtStart(string s, bool fraction)
		{
			s = s.Trim();
			int k = s.Length > 0 && (s[0] == '-' || s[0] == '+') ? 1 : 0;

			while (k < s.Length && s[k] >= '0' && s[k] <= '9') k++;

			if (fraction && k < s.Length && s[k] == '.')
				for (k++; k < s.Length && s[k] >= '0' && s[k] <= '9'; k++) { }

			double d;
			return double.TryParse(s.Substring(0, k), NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : double.NaN;
		}

		// A value as Node's console shows it. It reads only what is there: it calls no getter and nothing else of the script.
		sealed class Inspector
		{
			const int Width = 80, MostItems = 100, MostCharacters = 10000, Deepest = 50;
			readonly Runtime R;
			readonly int m_Depth;
			readonly List<JsObject> m_Open = new List<JsObject>(), m_Circular = new List<JsObject>();
			int m_Indentation, m_Current, m_Length; // m_Length: characters so far

			public Inspector(Runtime runtime, int depth)
			{
				R = runtime;
				m_Depth = Math.Min(depth, Deepest);
			}

			bool IsFull { get { return m_Length > R.ConsoleObjectLength; } }

			public string Show(Value v) { return Show(ref v, 0); }

			public static string Number(double d) { return d == 0 && 1 / d < 0 ? "-0" : Numerals.ToText(d); }

			string Show(ref Value v, int depth)
			{
				string text;

				switch (v.Type)
				{
					case Tag.Number: text = Number(v.Number); break;
					case Tag.String: case Tag.Rope: text = Text(Rope.TextOf(v.Object)); break;
					case Tag.Object: case Tag.Array: case Tag.Function: return Object((JsObject)v.Object, depth);
					case Tag.Symbol: text = Cut(v.Object.ToString()); break;
					case Tag.BigInt: text = Cut(R.TextOf(v) + "n"); break;
					default: text = R.TextOf(v); break;
				}

				m_Length += text.Length;
				return text;
			}

			// Everything around a text copies it again.
			static string Cut(string s) { return s.Length <= MostCharacters ? s : s.Substring(0, MostCharacters) + More(s); }

			static string More(string s) { return "... " + (s.Length - MostCharacters) + " more character" + (s.Length - MostCharacters > 1 ? "s" : ""); }

			string Text(string s)
			{
				string more = "";

				if (s.Length > MostCharacters)
				{
					more = More(s);
					s = s.Substring(0, MostCharacters);
				}

				if (s.Length <= 16 || s.Length <= Width - m_Indentation - 4 || s.IndexOf('\n') < 0)
					return Quoted(s) + more;

				var lines = new List<string>();

				for (int from = 0; from < s.Length; )
				{
					int end = s.IndexOf('\n', from) + 1;
					lines.Add(Quoted(s.Substring(from, (end > 0 ? end : s.Length) - from)));
					from = end > 0 ? end : s.Length;
				}

				return string.Join(" +\n" + new string(' ', m_Indentation + 2), lines) + more;
			}

			static string Quoted(string s)
			{
				char quote = s.IndexOf('\'') < 0 ? '\'' : s.IndexOf('"') < 0 ? '"' : s.IndexOf('`') < 0 && s.IndexOf("${", StringComparison.Ordinal) < 0 ? '`' : '\'';
				var b = new StringBuilder().Append(quote);

				for (int k = 0; k < s.Length; k++)
				{
					char c = s[k];

					switch (c)
					{
						case '\n': b.Append("\\n"); break;
						case '\t': b.Append("\\t"); break;
						case '\r': b.Append("\\r"); break;
						case '\b': b.Append("\\b"); break;
						case '\f': b.Append("\\f"); break;
						case '\\': b.Append("\\\\"); break;
						default:
							if (c == quote)
								b.Append('\\').Append(c);
							else if (c < 32 || c >= 127 && c < 160)
								b.Append("\\x").Append(((int)c).ToString("X2"));
							else if (char.IsHighSurrogate(c) && k + 1 < s.Length && char.IsLowSurrogate(s[k + 1]))
								b.Append(c).Append(s[++k]);
							else if (char.IsSurrogate(c))
								b.Append("\\u").Append(((int)c).ToString("X4"));
							else
								b.Append(c);
							break;
					}
				}

				return b.Append(quote).ToString();
			}

			string Object(JsObject o, int depth)
			{
				// A proxy looks like what it stands for, and is not asked.
				for (ProxyTarget p = ProxyOf(o); p != null; p = ProxyOf(o))
				{
					o = p.Target;

					if (o == null)
						return "<Revoked Proxy>";
				}

				if (o is JsFunction)
					R.PropertiesOf((JsFunction)o);

				if (m_Open.Contains(o))
				{
					if (!m_Circular.Contains(o))
						m_Circular.Add(o);

					return "[Circular *" + (m_Circular.IndexOf(o) + 1) + "]";
				}

				JsArray elements = ElementsOf(o);
				var view = o.Data as ElementView;
				var date = o.Data as DateData;
				bool isArguments = o.Kind == ObjectKind.Arguments, isList = o.Kind == ObjectKind.Array || isArguments || view != null;

				if (view != null)
					elements = Start(view);
				var table = o.Data as Table;
				double total = view != null ? view.Length : isList ? elements.Size : 0;
				string name = ClassName(o), front = "", tag = Tagged(o, name);
				string prefix = (name ?? "[" + (isList ? "Array" : "Object") + (isList ? "(" + total + ")" : "") + ": null prototype]") + (name != null && isList ? "(" + total + ")" : table != null ? "(" + table.Count + ")" : "") + tag + " ";
				var keys = Keys(o);
				var promise = o.Data as PromiseData;
				Value self = Value.Of(o), inside = Unbox(self);
				bool isBox = !inside.HasProperties;

				if (isBox)
					elements = null; // the characters of new String

				int items = elements != null ? elements.Length : 0;

				if (isList)
					front = isArguments ? "[Arguments] " : name == "Array" && tag.Length == 0 ? "" : prefix;
				else if (o is JsFunction)
					front = Function((JsFunction)o, name);
				else if (o.Kind == ObjectKind.RegExp && o.Data is Pattern)
					front = "/" + SourceText(((Pattern)o.Data).Program.Source) + "/" + ((Pattern)o.Data).Flags;
				else if (o.Kind == ObjectKind.Error)
					front = Error(o, keys);
				else if (isBox)
				{
					string kind = inside.IsNumber ? "Number" : inside.IsText ? "String" : inside.IsBoolean ? "Boolean" : inside.Is(Tag.BigInt) ? "BigInt" : "Symbol";
					front = "[" + kind + (name != null && name != kind ? " (" + name + ")" : "") + ": " + Show(ref inside, 0) + "]";
				}
				else if (date != null)
					front = (name != "Date" ? prefix : "") + (double.IsNaN(date.Time) ? "Invalid Date" : R.IsoText(date.Time));
				else
					front = name == "Object" && tag.Length == 0 ? "" : prefix;

				bool hasBase = isBox || date != null || o is JsFunction || o.Kind == ObjectKind.RegExp || o.Kind == ObjectKind.Error;

				if (keys.Count == 0 && items == 0 && promise == null && (table == null || table.Count == 0) && !(o.Data is Weak) && !(o.Data is ByteBuffer) && !(o.Data is DataView))
				{
					string text = hasBase ? front : front + (isList ? "[]" : "{}");
					m_Length += text.Length;
					return text;
				}

				if (depth > m_Depth)
				{
					m_Length += 8;
					return "[" + (name ?? (isList ? "Array" : "Object: null prototype")) + tag + "]";
				}

				m_Open.Add(o);
				m_Current = depth;
				var output = new List<string>();
				bool more = isList ? Items(elements, total, output, depth) : elements != null && Elements(elements, output, depth);

				if (table != null)
					Entries(table, output, depth);
				else if (o.Data is Weak)
					output.Add("<items unknown>");
				else if (o.Data is ByteBuffer)
					Bytes((ByteBuffer)o.Data, output);
				else if (o.Data is DataView)
				{
					var data = (DataView)o.Data;
					output.Add("[byteLength]: " + (data.IsOut ? 0 : data.Length));
					output.Add("[byteOffset]: " + data.Offset);
				}

				if (promise != null)
				{
					if (promise.State == PromiseState.Pending)
						output.Add("<pending>");
					else
					{
						m_Indentation += 2;
						output.Add((promise.State == PromiseState.Rejected ? "<rejected> " : "") + Show(ref promise.Value, depth + 1));
						m_Indentation -= 2;
					}
				}

				int left = keys.Count > R.ConsoleObjectLength / 3 ? o.Shape.Count : keys.Count;

				foreach (int slot in keys)
				{
					if (IsFull)
					{
						output.Add("... " + left + " more");
						break;
					}

					left--;
					Name key = o.Shape.KeyOf(slot);
					m_Length += key.Text != null ? key.Text.Length + 4 : 10;
					string value = Property(o, slot, depth);
					output.Add((key.Text == null ? "[" + key + "]" : o.Kind == ObjectKind.Error && key.Text == "cause" && (o.Shape.FlagsOf(slot) & Flags.Enumerable) == 0 ? "[cause]" : KeyOf(key.Text)) + ": " + value);
				}

				m_Open.RemoveAt(m_Open.Count - 1);

				if (m_Circular.Contains(o))
				{
					string mark = "<ref *" + (m_Circular.IndexOf(o) + 1) + "> ";
					front = mark + front;
				}

				int entries = output.Count;

				if (isList && entries > 6)
					output = Grouped(output, elements, more);

				string open = isList ? "[" : "{", close = isList ? "]" : "}";
				string before = front.Length > 0 && hasBase ? front + " " : front;

				if (m_Current - depth < 3 && entries == output.Count)
				{
					int length = output.Count + output.Count + m_Indentation + open.Length + front.Length + 10;
					bool oneLine = !front.Contains("\n");

					foreach (string s in output)
					{
						length += s.Length;
						oneLine &= s.IndexOf('\n') < 0;
					}

					if (oneLine && length <= Width)
						return before + open + " " + string.Join(", ", output) + " " + close;
				}

				string line = "\n" + new string(' ', m_Indentation);
				return before + open + line + "  " + string.Join("," + line + "  ", output) + line + close;
			}

			static string Accessors(Accessor pair) { return pair.Getter == null ? "[Setter]" : pair.Setter == null ? "[Getter]" : "[Getter/Setter]"; }

			string Property(JsObject o, int slot, int depth)
			{
				if ((o.Shape.FlagsOf(slot) & Flags.Accessor) != 0)
					return Accessors((Accessor)o.Slot(slot).Object);

				m_Indentation += 2;
				string text = Show(ref o.Slot(slot), depth + 1);
				m_Indentation -= 2;
				return text;
			}

			// The elements of an array, holes together. True when not all of them are there.
			bool Items(JsArray a, double total, List<string> output, int depth)
			{
				double k = 0;
				var far = a.Data as FarItems;
				m_Indentation += 2;

				while (k < total && output.Count < MostItems && !IsFull)
				{
					double from = k;

					while (k < a.Near && a.Items[(int)k].IsHole && (a.Odd == null || a.Odd.AccessorAt((int)k) == null)) k++;

					if (far != null && k >= a.Near)
						k = FarFrom(a, far, k, total);

					if (k > from)
						output.Add("<" + (k - from) + " empty item" + (k - from > 1 ? "s" : "") + ">");
					else
					{
						Accessor pair = a.Odd != null ? a.Odd.AccessorAt((int)k) : null;
						Value item = R.ItemOf(a, (int)k);
						output.Add(pair == null ? Show(ref item, depth + 1) : pair.Cell != null ? Show(ref pair.Cell.Value, depth + 1) : Accessors(pair));
						k++;
					}
				}

				m_Indentation -= 2;

				if (k == total)
					return false;

				output.Add("... " + (total - k) + " more item" + (total - k > 1 ? "s" : ""));
				return true;
			}

			// As much of a typed array as is shown, as an array.
			static JsArray Start(ElementView view)
			{
				var items = new Value[Math.Min(view.Length, MostItems)];

				for (int k = 0; k < items.Length; k++)
					items[k] = view.Item(k);

				return new JsArray(null, items, items.Length);
			}

			static void Bytes(ByteBuffer buffer, List<string> output)
			{
				var text = new StringBuilder("[Uint8Contents]: <");
				int count = buffer.Bytes.Length, most = Math.Min(count, MostItems);

				for (int k = 0; k < most; k++)
					text.Append(k > 0 ? " " : "").Append(buffer.Bytes[k].ToString("x2"));

				if (count > most)
					text.Append(" ... ").Append(count - most).Append(" more byte").Append(count - most > 1 ? "s" : "");

				output.Add(text.Append('>').ToString());
				output.Add("[byteLength]: " + count);
			}

			void Entries(Table table, List<string> output, int depth)
			{
				m_Indentation += 2;

				for (int k = 0; k < table.End && !IsFull; k++)
				{
					if (table.Keys[k].IsHole)
						continue;

					if (output.Count == MostItems)
					{
						int left = table.Count - MostItems;
						output.Add("... " + left + " more item" + (left > 1 ? "s" : ""));
						break;
					}

					string key = Show(ref table.Keys[k], depth + 1);
					output.Add(table.IsMap ? key + " => " + Show(ref table.Values[k], depth + 1) : key);
				}

				m_Indentation -= 2;
			}

			// The numbers that an object has as names.
			bool Elements(JsArray a, List<string> output, int depth)
			{
				m_Indentation += 2;

				for (int k = 0; k < a.Near && !IsFull; k++)
					if (!a.Items[k].IsHole)
						output.Add("'" + k + "': " + Show(ref a.Items[k], depth + 1));

				var far = a.Data as FarItems;

				if (far != null)
				{
					foreach (int k in far.Places())
					{
						Value item = R.ItemOf(a, k);

						if (IsFull)
							break;

						output.Add("'" + k + "': " + Show(ref item, depth + 1));
					}
				}

				m_Indentation -= 2;
				return false;
			}

			// The next far element from a place on, or the end.
			static double FarFrom(JsArray a, FarItems far, double k, double total)
			{
				double next = total;

				foreach (int at in far.Places())
					next = Nearer(at, k, next, false);

				foreach (int at in a.Odd.Accessors)
					next = Nearer(at, k, next, false);

				return next;
			}

			// Many short items in columns.
			List<string> Grouped(List<string> output, JsArray values, bool more)
			{
				int total = 0, longest = 0, count = output.Count - (more ? 1 : 0);

				for (int k = 0; k < count; k++)
				{
					total += output[k].Length + 2;
					longest = Math.Max(longest, output[k].Length);
				}

				int width = longest + 2;

				if (width * 3 + m_Indentation >= Width || !((double)total / width > 5 || longest <= 6))
					return output;

				double narrow = Math.Max(width - 3 - Math.Sqrt(width - (double)total / output.Count), 1);
				int columns = (int)Math.Min(Math.Min(Math.Floor(Math.Sqrt(2.5 * narrow * count) / narrow + 0.5), (Width - m_Indentation) / width), 12);

				if (columns <= 1)
					return output;

				var widths = new int[columns];

				for (int k = 0; k < count; k++)
					widths[k % columns] = Math.Max(widths[k % columns], output[k].Length + 2);

				bool numbers = true;

				for (int k = 0; k < output.Count; k++)
					numbers &= k < values.Near && values.Items[k].IsNumber;

				var lines = new List<string>();

				for (int k = 0; k < count; k += columns)
				{
					int end = Math.Min(k + columns, count), j = k;
					var line = new StringBuilder();

					for (; j < end - 1; j++)
						line.Append(numbers ? (output[j] + ", ").PadLeft(widths[j - k]) : (output[j] + ", ").PadRight(widths[j - k]));

					line.Append(numbers ? output[j].PadLeft(widths[j - k] - 2) : output[j]);
					lines.Add(line.ToString());
				}

				if (more)
					lines.Add(output[count]);

				return lines;
			}

			// The slots that are shown: the enumerable ones, symbols last.
			List<int> Keys(JsObject o)
			{
				var keys = new List<int>();

				for (int symbols = 0; symbols < 2; symbols++)
					for (int k = 0; k < o.Shape.Count && keys.Count <= R.ConsoleObjectLength / 3; k++) // each takes more than three characters
						if ((o.Shape.FlagsOf(k) & Flags.Enumerable) != 0 && !o.Shape.KeyOf(k).IsPrivate && o.Shape.KeyOf(k).Text == null == (symbols == 1))
							keys.Add(k);

				return keys;
			}

			static string KeyOf(string name)
			{
				name = Cut(name);
				bool plain = name.Length > 0 && !(name[0] >= '0' && name[0] <= '9');

				foreach (char c in name)
					plain &= c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '_';

				return plain ? name : Quoted(name);
			}

			// The first constructor on the way up; null without any, or when the way is too long.
			string ClassName(JsObject o)
			{
				int left = 10000;

				for (JsObject p = o; p != null && left > 0; p = p.Shape.Proto, left--)
				{
					if (p is JsFunction)
						R.PropertiesOf((JsFunction)p);

					int slot = p.Shape.Find(R.NameConstructor);

					if (slot < 0 || (p.Shape.FlagsOf(slot) & Flags.Accessor) != 0 || !p.Slot(slot).IsFunction)
						continue;

					var f = (JsFunction)p.Slot(slot).Object;
					JsObject made = R.PropertiesOf(f);
					int proto = made.Shape.Find(R.NamePrototype);

					if (string.IsNullOrEmpty(f.Name) || proto < 0)
						continue;

					for (JsObject q = o.Shape.Proto; q != null && left > 0; q = q.Shape.Proto, left--)
						if (made.Slot(proto).Object == q)
							return Cut(f.Name);
				}

				return null;
			}

			string Tagged(JsObject o, string name)
			{
				var view = o.Data as TypedView;
				string tag = view != null ? view.Type + "Array" : R.PlainText(o, R.SymbolToStringTag, "");
				return tag.Length > 0 && tag != name ? " [" + Cut(tag) + "]" : "";
			}

			string Function(JsFunction f, string name)
			{
				string called = string.IsNullOrEmpty(f.Name) ? "(anonymous)" : Cut(f.Name);

				if (f.IsClass)
				{
					string parent = f.Shape.Proto is JsFunction ? ((JsFunction)f.Shape.Proto).Name : "";
					return "[class " + called + (parent.Length > 0 ? " extends " + Cut(parent) : "") + "]";
				}

				string kind = f.Code == null ? "Function" : (f.Code.IsAsync ? "Async" : "") + (f.Code.IsGenerator ? "Generator" : "") + "Function";
				return "[" + kind + (string.IsNullOrEmpty(f.Name) ? " " : ": ") + called + "]";
			}

			// The stack. A name or message that it has is not shown again; a cause is, although it is not enumerable.
			string Error(JsObject o, List<int> keys)
			{
				string header = R.HeaderOf(o), text;
				int slot = o.Shape.Find(R.NameStack);
				var trace = o.Data as Trace;

				if (slot >= 0)
					text = o.Slot(slot).IsText ? Rope.TextOf(o.Slot(slot).Object) : header;
				else if (trace != null)
					text = R.TraceText(trace.Header ?? (trace.Header = header), trace.Frames);
				else
					text = header;

				for (int k = keys.Count - 1; k >= 0; k--)
				{
					Name key = o.Shape.KeyOf(keys[k]);

					if ((key == R.NameName || key == R.NameMessage || key == R.NameStack) && o.Slot(keys[k]).IsText && text.Contains(Rope.TextOf(o.Slot(keys[k]).Object)))
						keys.RemoveAt(k);
				}

				int cause = o.Shape.Find(R.NameOf("cause", true));

				if (cause >= 0 && !keys.Contains(cause))
					keys.Add(cause);

				bool hasStack = text.IndexOf("\n    at ", StringComparison.Ordinal) >= 0;
				text = Cut(text);

				if (!hasStack)
					text = "[" + text + "]";

				return m_Indentation > 0 ? text.Replace("\n", "\n" + new string(' ', m_Indentation)) : text;
			}

			// ---- console.table ----

			string Cell(ref Value v)
			{
				m_Current = m_Indentation = 0;
				return Show(ref v, v.IsObject && ((JsObject)v.Object).Shape.Count > 2 ? 1 : 0);
			}

			// Rows of objects, or of values. columns: the names of those that are wanted, or null for all. Null when it is too much for a table.
			public string Table(JsObject o, JsArray columns)
			{
				var names = new List<string> { "(index)" };
				var rows = new List<Dictionary<string, string>>();
				bool hasValues = false;
				JsArray elements = ElementsOf(o);
				int count = elements != null ? elements.Near : 0;
				List<int> keys = Keys(o);

				if (count + keys.Count > 1000)
					return null;

				if (columns != null)
					for (int k = 0; k < columns.Near && k < MostItems; k++)
						if (!columns.Items[k].IsHole)
							names.Add(R.TextOf(columns.Items[k]));

				for (int k = 0; k < count + keys.Count && !IsFull; k++)
				{
					if (k < count && elements.Items[k].IsHole || k >= count && (o.Shape.FlagsOf(keys[k - count]) & Flags.Accessor) != 0)
						continue;

					Value v = k < count ? elements.Items[k] : o.Slot(keys[k - count]);
					var row = new Dictionary<string, string> { { "(index)", k < count ? k.ToString() : o.Shape.KeyOf(keys[k - count]).ToString() } };
					rows.Add(row);

					if (!v.HasItems)
					{
						row[""] = Cell(ref v);
						hasValues = true;
						continue;
					}

					var inner = (JsObject)v.Object;
					JsArray items = ElementsOf(inner);

					for (int j = 0; items != null && j < items.Near && j < MostItems; j++)
						if (!items.Items[j].IsHole)
							Add(names, row, j.ToString(), Cell(ref items.Items[j]), columns != null);

					foreach (int slot in Keys(inner))
						if (names.Count <= MostItems && !IsFull)
							Add(names, row, inner.Shape.KeyOf(slot).ToString(), (inner.Shape.FlagsOf(slot) & Flags.Accessor) != 0 ? "[Getter]" : Cell(ref inner.Slot(slot)), columns != null);
				}

				var b = new StringBuilder();

				if (hasValues)
					names.Add("");

				var widths = new int[names.Count];
				long width = 0;

				for (int c = 0; c < widths.Length; c++)
				{
					widths[c] = names[c].Length == 0 ? 6 : names[c].Length;

					foreach (var row in rows)
						widths[c] = Math.Max(widths[c], row.ContainsKey(names[c]) ? row[names[c]].Length : 0);

					width += widths[c] + 3;
				}

				if (width * (rows.Count + 4) > R.ConsoleLength)
					return null;

				Border(b, widths, "┌┬┐\n");
				Row(b, widths, c => names[c].Length == 0 ? "Values" : names[c]);
				Border(b, widths, "├┼┤\n");

				foreach (var row in rows)
					Row(b, widths, c => row.ContainsKey(names[c]) ? row[names[c]] : "");

				Border(b, widths, "└┴┘");
				return b.ToString();
			}

			void Add(List<string> names, Dictionary<string, string> row, string name, string value, bool isFixed)
			{
				m_Length += name.Length;

				if (!names.Contains(name))
				{
					if (isFixed)
						return;

					names.Add(name);
				}

				row[name] = value;
			}

			static void Border(StringBuilder b, int[] widths, string corners)
			{
				for (int c = 0; c < widths.Length; c++)
					b.Append(corners[c == 0 ? 0 : 1]).Append('─', widths[c] + 2);

				b.Append(corners, 2, corners.Length - 2);
			}

			static void Row(StringBuilder b, int[] widths, Func<int, string> cell)
			{
				for (int c = 0; c < widths.Length; c++)
					b.Append("│ ").Append(cell(c).PadRight(widths[c] + 1));

				b.Append("│\n");
			}
		}
	}
}
#else // left out
using System;
using System.Text;

namespace JsEngine
{
	public enum ConsoleLevel { Debug, Log, Info, Warn, Error }

	// The console without the text of objects: each argument as String() gives it, and no counters, timers and tables.
	sealed partial class Runtime
	{
		public Action<ConsoleLevel, string> Console;
		public int ConsoleLength = 100000;

		void VisitConsole(MemoryMeter meter) { }

		void SetupConsole()
		{
			var o = new PlainObject(ObjectShape);
			Define(Global, NameOf("console", true), Flags.Writable | Flags.Configurable, Value.Of(o));
			Method(o, "log", 0, (r, at, n, to) => r.Print(ConsoleLevel.Log, at, 0, n, "", to));
			Method(o, "dir", 0, (r, at, n, to) => r.Print(ConsoleLevel.Log, at, 0, Math.Min(n, 1), "", to));
			Method(o, "info", 0, (r, at, n, to) => r.Print(ConsoleLevel.Info, at, 0, n, "", to));
			Method(o, "warn", 0, (r, at, n, to) => r.Print(ConsoleLevel.Warn, at, 0, n, "", to));
			Method(o, "error", 0, (r, at, n, to) => r.Print(ConsoleLevel.Error, at, 0, n, "", to));
			Method(o, "debug", 0, (r, at, n, to) => r.Print(ConsoleLevel.Debug, at, 0, n, "", to));
			Method(o, "trace", 0, (r, at, n, to) => r.Print(ConsoleLevel.Error, at, 0, n, "Trace: ", to));
			Method(o, "assert", 0, (r, at, n, to) => n > 0 && r.Stack[at + 1].Truthy ? r.Return(to, Value.Undefined) : r.Print(ConsoleLevel.Error, at, 1, n, "Assertion failed ", to));
		}

		bool Print(ConsoleLevel level, int at, int first, int count, string before, int to)
		{
			if (Console == null)
				return Return(to, Value.Undefined);

			var text = new StringBuilder(before);

			for (int k = first; k < count; k++)
			{
				Value v = Stack[at + 1 + k];
				string one = v.Is(Tag.Symbol) || v.IsObject && ((JsObject)v.Object).Kind == ObjectKind.Error ? Show(v) : ToText(ref v);

				if (one == null)
					return false;

				text.Append(k > first ? " " : "").Append(one, 0, Math.Min(one.Length, Math.Max(0, ConsoleLength - text.Length)));
			}

			if (m_Stopped || !Work(100 + text.Length))
				return false;

			Console(level, text.ToString());
			return Return(to, Value.Undefined);
		}

		// Calls nothing of the script.
		sealed class Inspector
		{
			readonly Runtime R;
			public Inspector(Runtime runtime, int depth) { R = runtime; }

			public string Show(Value v)
			{
				if (v.Is(Tag.Symbol))
					return "Symbol(" + ((Name)v.Object).Description + ")";

				if (!v.HasProperties)
					return R.ToText(ref v);

				if (v.IsFunction)
					return "[Function: " + ((JsFunction)v.Object).Name + "]";

				JsObject o = R.ObjectOf(ref v);
				var trace = o.Data as Trace;

				if (o.Kind != ObjectKind.Error)
					return "[object " + R.TypeName(o) + "]";

				return trace != null ? R.TraceText(trace.Header ?? (trace.Header = R.HeaderOf(o)), trace.Frames) : R.HeaderOf(o);
			}
		}
	}
}
#endif
