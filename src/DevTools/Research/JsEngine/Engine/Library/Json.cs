using System;
using System.Collections.Generic;

namespace JsEngine
{
	// JSON.parse and JSON.stringify. Neither calls itself for an object inside another, so a text may nest as deep as the memory limit lets it.
	sealed partial class Runtime
	{
		Name m_NameToJson;

		void SetupJson()
		{
			m_NameToJson = NameOf("toJSON", true);
			var json = new PlainObject(ObjectShape);
			Method(json, "parse", 2, (r, at, n, to) =>
			{
				string s = "undefined";
				int own;

				// Registers: what is read, then for the reviver the call.
				if (n > 0 && (s = r.ToText(ref r.Stack[at + 1])) == null || !r.Reserve(7, out own))
					return false;

				bool revives = n > 1 && r.Stack[at + 2].IsFunction;
				JsonRecord record = revives ? new JsonRecord() : null;

				if (!r.ReadJson(s, own, record) || revives && !new JsonReviver(r, (JsFunction)r.Stack[at + 2].Object, own, s, record).Run())
					return false;

				return r.Return(to, r.Stack[own]);
			});
			Method(json, "stringify", 3, (r, at, n, to) =>
			{
				var writer = new JsonWriter(r);
				long held = r.m_HeldBytes;
				bool ok = writer.Prepare(r.Argument(at, n, 1), r.Argument(at, n, 2));
				r.m_HeldBytes = held; // the writer shows them to the meter itself now
				return ok && writer.Run(r.Argument(at, n, 0), to);
			});
			Method(json, "rawJSON", 1, RawJson);
			Method(json, "isRawJSON", 1, (r, at, n, to) => r.Return(to, IsRawJson(r.Argument(at, n, 0))));
			Define(json, SymbolToStringTag, Flags.Configurable, Value.Of("JSON"));
			Define(Global, NameOf("JSON", true), Flags.Writable | Flags.Configurable, Value.Of(json));
		}

		// The Data of what JSON.rawJSON gives: stringify writes the text of such an object as it is.
		static readonly object s_RawJson = new object();

		static bool IsRawJson(Value v) { return v.IsObject && ReferenceEquals(((JsObject)v.Object).Data, s_RawJson); }

		static bool RawJson(Runtime r, int at, int n, int to)
		{
			Value v = r.Argument(at, n, 0);
			string s = r.ToText(ref v);
			int c;

			if (s == null || !r.Reserve(1, out c))
				return false;

			char first = s.Length > 0 ? s[0] : ' ', last = s.Length > 0 ? s[s.Length - 1] : ' ';

			if (!(first >= 'a' && first <= 'z' || first >= '0' && first <= '9' || first == '"' || first == '-') || !(last >= 'a' && last <= 'z' || last >= '0' && last <= '9' || last == '"'))
				return r.Fail("SyntaxError", "Invalid value for JSON.rawJSON");

			if (!r.ReadJson(s, c))
				return false;

			r.Charge(PlainObject.Bytes);
			var o = new PlainObject(r.NewRoot(null)) { Data = s_RawJson };
			r.AddProperty(o, r.NameOf("rawJSON", true), Flags.Enumerable, Value.Of(s));
			o.IsClosed = true;
			return r.Return(to, o);
		}

		// What JSON.parse read, for the context of a reviver: a value, where a simple one stands in the text, and what is in an object.
		internal sealed class JsonRecord
		{
			public Value Value;
			public int Start, End, Count; // Count: of the outermost, all of them
			public Many<JsonRecord> Items;
			public Dictionary<string, JsonRecord> Entries;
			public const int Bytes = 150;
		}

		// An object that only holds something where the meter of the memory sees it.
		Value Holder(IHeld held)
		{
			Charge(PlainObject.Bytes);
			return Value.Of(new PlainObject(ObjectShape) { Data = held });
		}

		// { "": v }
		Value RootOf(Value v)
		{
			Charge(PlainObject.Bytes);
			var root = new PlainObject(ObjectShape);
			AddProperty(root, NameOf("", true), Flags.All, v);
			return Value.Of(root);
		}

		// ---- reading ----

		bool JsonError(string s, int at)
		{
			return Fail("SyntaxError", at >= s.Length ? "Unexpected end of JSON input" : "Unexpected token '" + s[at] + "' in JSON at position " + at);
		}

		static int SkipSpace(ReadOnlySpan<char> s, int at)
		{
			while (at < s.Length && (s[at] == ' ' || s[at] == '\n' || s[at] == '\r' || s[at] == '\t'))
				at++;

			return at;
		}

		// The value of the text into Stack[root]. Each object is put into the one around it as soon as it opens, so the meter finds all of them from there.
		internal bool ReadJson(string json, int root, JsonRecord record = null)
		{
			ReadOnlySpan<char> s = json; // the indexer of a string is a call in IL2CPP code
			var open = new JsObject[8];
			int depth = 0, at = 0, place = -1, before = 0;
			Name name = null;
			bool isNew = false;
			var records = record != null ? new Many<JsonRecord>() : null; // of the objects that are open

			while (true)
			{
				at = SkipSpace(s, at);

				if (!Work(4 + (at - before >> 2)))
					return false;

				before = at;
				Value v;
				JsObject opened = null;
				char c = at < s.Length ? s[at] : '\0';

				if (c == '"')
				{
					string text = ReadJsonText(json, ref at);

					if (text == null)
						return false;

					v = Value.Of(text);
				}
				else if (c == '{')
				{
					Charge(PlainObject.Bytes);
					v = Value.Of(opened = new PlainObject(ObjectShape));
				}
				else if (c == '[')
				{
					Charge(JsArray.Bytes);
					v = Value.Of(opened = MakeArray(Array.Empty<Value>(), 0));
				}
				else if (c == '-' || c >= '0' && c <= '9')
				{
					double d;

					if (!ReadJsonNumber(json, ref at, out d))
						return false;

					v = Value.Of(d);
				}
				else
				{
					string word = c == 't' ? "true" : c == 'f' ? "false" : c == 'n' ? "null" : "";
					int k = 0;

					while (k < word.Length && at < s.Length && s[at] == word[k])
					{
						at++;
						k++;
					}

					if (k == 0 || k < word.Length)
						return JsonError(json, at);

					v = c == 'n' ? Value.Null : Value.Of(c == 't');
				}

				if (record != null)
				{
					// All of these are small next to the text, which has a character at least for each.
					if (!Room(JsonRecord.Bytes))
						return false;

					JsonRecord made = depth == 0 ? record : new JsonRecord(), parent = depth == 0 ? null : records[depth - 1];
					record.Count++;
					made.Value = v;
					made.Start = before;
					made.End = at;

					if (parent != null && open[depth - 1].Kind == ObjectKind.Array)
						(parent.Items ?? (parent.Items = new Many<JsonRecord>())).Add(made);
					else if (parent != null)
						(parent.Entries ?? (parent.Entries = new Dictionary<string, JsonRecord>()))[place >= 0 ? NumberText(place) : name.Text] = made;

					if (opened != null)
					{
						records.Cut(depth);
						records.Add(made);
					}
				}

				JsObject around = depth > 0 ? open[depth - 1] : null;

				if (around == null)
					Stack[root].Set(ref v);
				else if (around.Kind == ObjectKind.Array)
				{
					if (!SetItem((JsArray)around, ((JsArray)around).Length, ref v))
						return false;
				}
				else if (place >= 0)
				{
					if (!SetElement(around, place, ref v))
						return false;
				}
				else if (isNew)
					AddProperty(around, name, Flags.All, v);
				else
					Define(around, name, Flags.All, v);

				if (opened != null)
				{
					if (depth == open.Length)
					{
						if (!Room(16L * depth))
							return false;

						Array.Resize(ref open, 2 * depth);
					}

					open[depth++] = opened;
					at = SkipSpace(s, at + 1);

					if (at < s.Length && s[at] == (opened.Kind == ObjectKind.Array ? ']' : '}'))
					{
						at++;
						depth--;
					}
					else
					{
						if (opened.Kind != ObjectKind.Array && (name = ReadJsonKey(json, ref at, opened, out place, out isNew)) == null)
							return false;

						continue;
					}
				}

				// What closes here, up to a comma.
				while (true)
				{
					at = SkipSpace(s, at);

					if (depth == 0)
						return at == s.Length || JsonError(json, at);

					bool isArray = open[depth - 1].Kind == ObjectKind.Array;

					if (at < s.Length && s[at] == ',')
					{
						at++;

						if (!isArray && (name = ReadJsonKey(json, ref at, open[depth - 1], out place, out isNew)) == null)
							return false;

						break;
					}

					if (at >= s.Length || s[at] != (isArray ? ']' : '}'))
						return JsonError(json, at);

					at++;
					depth--;
				}
			}
		}

		// "name": , or null for an error; for a place among the elements any name. Most objects have the names of the one before them, so the name that followed there is tried first and no text is made: isNew says that it is that one.
		Name ReadJsonKey(string json, ref int at, JsObject o, out int place, out bool isNew)
		{
			ReadOnlySpan<char> s = json;
			at = SkipSpace(s, at);
			Name name = o.Shape.LastAdded;
			place = -1;
			isNew = false;

			if (at >= s.Length || s[at] != '"')
			{
				JsonError(json, at);
				return null;
			}

			if (name != null)
			{
				ReadOnlySpan<char> guess = name.Text;
				int k = 0;

				while (k < guess.Length && at + 1 + k < s.Length && s[at + 1 + k] == guess[k] && guess[k] != '"' && guess[k] != '\\' && guess[k] >= ' ')
					k++;

				isNew = k == guess.Length && at + 1 + k < s.Length && s[at + 1 + k] == '"';

				if (isNew)
					at += k + 2;
			}

			if (!isNew)
			{
				string text = ReadJsonText(json, ref at);

				if (text == null)
					return null;

				place = IndexOf(text);
				name = place < 0 ? NameOf(text, true) : NameLength;
			}

			at = SkipSpace(s, at);

			if (at >= s.Length || s[at] != ':')
			{
				JsonError(json, at);
				return null;
			}

			at++;
			return name;
		}

		string ReadJsonText(string json, ref int at)
		{
			ReadOnlySpan<char> s = json;
			int start = ++at;

			while (at < s.Length && s[at] != '"' && s[at] != '\\' && s[at] >= ' ')
				at++;

			int length = at - start;

			if (at < s.Length && s[at] == '"')
			{
				if (length > LongestPiece && !Room(24 + 2L * length))
					return null;

				at++;
				return length > LongestPiece ? json.Substring(start, length) : Piece(json, start, start + length);
			}

			// With escapes: how long can it get?
			int end = at;

			while (end < s.Length && s[end] != '"')
				end += s[end] == '\\' ? 2 : 1;

			if (!Room(48 + 4L * (end - start)))
				return null;

			var characters = new char[end - start + 1];
			json.CopyTo(start, characters, 0, length);

			for (; at < s.Length && s[at] != '"'; at++)
			{
				char c = s[at];

				if (c < ' ')
				{
					JsonError(json, at);
					return null;
				}

				if (c == '\\')
				{
					if (++at == s.Length)
					{
						JsonError(json, at);
						return null;
					}

					c = s[at];

					if (c == 'u')
					{
						int code = 0;

						for (int k = 0; k < 4; k++)
						{
							int digit = ++at < s.Length ? Numerals.DigitOf(s[at]) : 99;

							if (digit > 15)
							{
								JsonError(json, at);
								return null;
							}

							code = 16 * code + digit;
						}

						c = (char)code;
					}
					else
					{
						int k = "\"\\/bfnrt".IndexOf(c);

						if (k < 0)
						{
							JsonError(json, at);
							return null;
						}

						c = "\"\\/\b\f\n\r\t"[k];
					}
				}

				characters[length++] = c;
			}

			if (at >= s.Length)
			{
				JsonError(json, at);
				return null;
			}

			at++;
			return new string(characters, 0, length);
		}

		bool ReadJsonNumber(string json, ref int at, out double d)
		{
			ReadOnlySpan<char> s = json;
			int start = at, end;
			d = 0;

			if (s[at] == '-')
				at++;

			int first = at, whole = 0;

			for (; at < s.Length && (uint)(s[at] - '0') <= 9; at++)
				whole = at - first < 9 ? 10 * whole + (s[at] - '0') : 0;

			if (at == first || at > first + 1 && s[first] == '0')
				return JsonError(json, at == first ? at : first + 1);

			char c = at < s.Length ? s[at] : '\0';

			if (c != '.' && c != 'e' && c != 'E' && at - first <= 9)
			{
				d = start < first ? -(double)whole : whole;
				return true;
			}

			if (c == '.' && !SkipDigits(json, ref at))
				return false;

			if (at < s.Length && (s[at] == 'e' || s[at] == 'E'))
			{
				if (at + 1 < s.Length && (s[at + 1] == '+' || s[at + 1] == '-'))
					at++;

				if (!SkipDigits(json, ref at))
					return false;
			}

			CountOnly(at - start >> 2);
			d = Numerals.Read(json, start, at, out end);
			return true;
		}

		// One digit at least after the character at at.
		bool SkipDigits(string json, ref int at)
		{
			ReadOnlySpan<char> s = json;
			int first = ++at;

			while (at < s.Length && (uint)(s[at] - '0') <= 9)
				at++;

			return at > first || JsonError(json, at);
		}

		// An object that is walked through: Next of Count names or places.
		sealed class JsonLevel
		{
			public Value Object;
			public Value[] Keys; // null for an array, and for an object whose names are those of Shape
			public Shape Shape;
			public int Count, Next;
			public bool IsList; // an array, or a proxy of one
			public bool HasItems; // something is written already
			public Value Holder, Key; // for the reviver: where the object is
			public JsonRecord Record; // and what was read there
			public const int Bytes = 120;
		}

		// The objects that a walk is in.
		abstract class JsonWalk : IHeld
		{
			protected readonly Runtime R;
			protected JsonLevel[] Levels = new JsonLevel[8];
			protected int Depth;

			protected JsonWalk(Runtime r) { R = r; }

			public virtual void Visit(MemoryMeter meter)
			{
				meter.Count(8 * Levels.Length + JsonLevel.Bytes * Depth);

				for (int k = 0; k < Depth; k++)
				{
					meter.Add(Levels[k].Object.Object);
					meter.Add(Levels[k].Holder.Object);

					if (Levels[k].Keys != null)
						meter.Add(Levels[k].Keys, Levels[k].Keys.Length);
				}
			}

			protected bool Push(JsonLevel level)
			{
				if (Depth == Levels.Length)
				{
					if (!R.Room(16L * Depth))
						return false;

					Array.Resize(ref Levels, 2 * Depth);
				}

				Levels[Depth++] = level;
				return R.Room(JsonLevel.Bytes);
			}

			protected bool ReadKeys(JsonLevel level)
			{
				var keys = new Rows<Value>();

				if (!R.OwnKeys(R.ObjectOf(ref level.Object), keys, null))
					return false;

				level.Keys = keys.ToArray();
				level.Count = level.Keys.Length;
				return true;
			}
		}

		// What JSON.parse does with its second argument: it is asked for each value, those inside an object first. The value is in Stack[own].
		sealed class JsonReviver : JsonWalk
		{
			readonly JsFunction m_Function;
			readonly int m_Own, m_Value, m_Call;
			readonly string m_Text;
			readonly JsonRecord m_Record;

			public JsonReviver(Runtime r, JsFunction f, int own, string text, JsonRecord record) : base(r)
			{
				m_Text = text;
				m_Record = record;
				m_Function = f;
				m_Own = own;
				m_Value = own + 2;
				m_Call = own + 3;
			}

			public override void Visit(MemoryMeter meter)
			{
				base.Visit(meter);
				meter.Count((long)JsonRecord.Bytes * m_Record.Count);
				meter.Add(m_Text);
			}

			public bool Run()
			{
				R.Stack[m_Own + 1] = R.Holder(this);
				Value root = R.RootOf(R.Stack[m_Own]);
				R.Stack[m_Own] = root;

				if (!Enter(root, Value.Of(""), m_Record))
					return false;

				while (Depth > 0)
				{
					JsonLevel level = Levels[Depth - 1];

					if (level.Next < level.Count)
					{
						int k = level.Next++;

						JsonRecord inner = null, record = level.Record;

						if (record != null && level.Keys == null && record.Items != null && k < record.Items.Count)
							inner = record.Items[k];
						else if (record != null && level.Keys != null && record.Entries != null)
							record.Entries.TryGetValue(Rope.TextOf(level.Keys[k].Object), out inner);

						if (!Enter(level.Object, level.Keys != null ? level.Keys[k] : Value.Of((double)k), inner))
							return false;

						continue;
					}

					Levels[--Depth] = null;
					R.Stack[m_Value].Set(ref level.Object);

					if (!Ask(level.Holder, level.Key, null))
						return false;
				}

				return true;
			}

			bool Enter(Value holder, Value key, JsonRecord record)
			{
				if (!R.Work(8) || !R.ReadElement(ref holder, ref key, m_Value))
					return false;

				Value v = R.Stack[m_Value];

				// What a call before this one has changed has no text.
				if (record != null && !SameValue(ref record.Value, ref v))
					record = null;

				if (!v.HasProperties)
					return Ask(holder, key, record);

				var level = new JsonLevel { Object = v, Holder = holder, Key = key, Record = record };

				bool isList;

				if (!R.IsList(v, out isList))
					return false;

				if (!isList)
					return ReadKeys(level) && Push(level);

				double length;

				if (!R.GetLength(m_Value, R.NameLength, m_Call, out length))
					return false;

				level.Count = (int)Math.Min(length, int.MaxValue);
				return Push(level);
			}

			bool Ask(Value holder, Value key, JsonRecord record)
			{
				Value name = key.IsNumber ? Value.Of(R.NumberText(key.Number)) : key;
				R.Stack[m_Call].Set(ref holder);
				R.Stack[m_Call + 1].Set(ref name);
				R.Stack[m_Call + 2].Set(ref R.Stack[m_Value]);
				R.Charge(PlainObject.Bytes);
				var context = new PlainObject(R.ObjectShape);

				if (record != null)
				{
					if (!R.RoomForText(record.End - record.Start))
						return false;

					R.AddProperty(context, R.NameOf("source", true), Flags.All, Value.Of(m_Text.Substring(record.Start, record.End - record.Start)));
				}

				R.Stack[m_Call + 3] = Value.Of(context);

				if (!R.Call(m_Function, m_Call, 3, m_Call))
					return false;

				if (Depth == 0)
				{
					R.Stack[m_Own].Set(ref R.Stack[m_Call]);
					return true;
				}

				int place;
				Name found;

				if (!R.KeyOf(ref key, true, out place, out found))
					return false;

				if (R.Stack[m_Call].IsUndefined)
				{
					// What cannot be deleted stays, and that is no error.
					Descriptor old;
					return R.GetOwn(R.ObjectOf(ref holder), place, found, out old) && (old.Flags & Flags.Configurable) == 0 || R.DeleteElement(ref holder, ref key, m_Call);
				}

				bool done;
				var all = new Descriptor { Has = Parts.Writable | Parts.Enumerable | Parts.Configurable | Parts.Value, Flags = Flags.All, Value = R.Stack[m_Call] };
				return R.DefineOwn(R.ObjectOf(ref holder), place, found, ref all, false, out done);
			}
		}

		// ---- writing ----

		sealed class JsonWriter : JsonWalk
		{
			JsFunction m_Replacer;
			Value[] m_Names; // the only ones wanted, or null
			string m_Gap = "";
			char[] m_Text = new char[120];
			int m_Length, m_Value, m_Call;
			HashSet<object> m_Open; // the objects of Levels, once they are many

			public JsonWriter(Runtime r) : base(r) { }

			public override void Visit(MemoryMeter meter)
			{
				base.Visit(meter);
				meter.Count(2 * m_Text.Length + (m_Open != null ? 32 * m_Open.Count : 0));

				if (m_Names != null)
					meter.Add(m_Names, m_Names.Length);
			}

			public bool Prepare(Value replacer, Value space)
			{
				int own;

				if (!R.Reserve(6, out own))
					return false;

				R.Stack[own] = R.Holder(this);
				m_Value = own + 1;
				m_Call = own + 2;

				if (replacer.IsFunction)
					m_Replacer = (JsFunction)replacer.Object;
				else
				{
					bool isList;

					if (!R.IsList(replacer, out isList) || isList && !ReadNames(replacer))
						return false;
				}

				R.Stack[m_Value] = space;

				if (!Open(ref R.Stack[m_Value]))
					return false;

				space = R.Stack[m_Value];

				if (space.IsNumber)
					m_Gap = new string(' ', space.Number >= 1 ? (int)Math.Min(space.Number, 10) : 0);
				else if (space.IsText)
				{
					m_Gap = Rope.TextOf(space.Object);
					m_Gap = m_Gap.Substring(0, Math.Min(m_Gap.Length, 10));
				}

				return true;
			}

			bool ReadNames(Value list)
			{
				var names = new Rows<Value>();
				var seen = new HashSet<string>();
				double length;
				R.Stack[m_Value].Set(ref list);

				if (!R.GetLength(m_Value, R.NameLength, m_Call, out length))
					return false;

				for (double k = 0; k < length; k++)
				{
					Value key = Value.Of(k);

					if (!R.Room(48) || !R.Work(4) || !R.ReadElement(ref list, ref key, m_Call))
						return false;

					Value item = R.Stack[m_Call], inside = Unbox(item);
					string text = null;

					if ((inside.IsNumber || inside.IsText) && (text = R.ToText(ref item)) == null)
						return false;

					if (text != null && seen.Add(text))
					{
						names.Add(Value.Of(text));

						if (!R.HoldText(text))
							return false;
					}
				}

				m_Names = names.ToArray();
				return true;
			}

			public bool Run(Value v, int to)
			{
				R.Stack[m_Value].Set(ref v);

				if (!Resolve(m_Replacer != null ? R.RootOf(v) : Value.Undefined, Value.Of("")))
					return false;

				if (IsNothing(ref R.Stack[m_Value]))
					return R.Return(to, Value.Undefined);

				if (!WriteValue())
					return false;

				while (Depth > 0)
					if (!Step())
						return false;

				return R.RoomForText(m_Length) && R.Return(to, new string(m_Text, 0, m_Length));
			}

			// The next property or element of the innermost object, or its end.
			bool Step()
			{
				JsonLevel level = Levels[Depth - 1];
				bool isArray = level.IsList;

				if (!R.Work(8))
					return false;

				if (level.Next == level.Count)
				{
					Levels[--Depth] = null;

					if (m_Open != null)
						m_Open.Remove(level.Object.Object);

					return (!level.HasItems || NewLine()) && Write(isArray ? ']' : '}');
				}

				int k = level.Next++;
				Value key;
				bool ok = true;

				if (isArray)
				{
					var o = level.Object.Object as JsArray;
					key = Value.Of((double)k);

					if (o != null && k < o.Near && !o.Items[k].IsHole)
						R.Stack[m_Value].Set(ref o.Items[k]);
					else
						ok = R.ReadElement(ref level.Object, ref key, m_Value);
				}
				else if (level.Keys != null)
				{
					key = level.Keys[k];
					ok = R.ReadElement(ref level.Object, ref key, m_Value);
				}
				else
				{
					// A script that is called meanwhile can give the object another shape; this one stays as it is.
					JsObject o = R.ObjectOf(ref level.Object);
					Name name = level.Shape.KeyOf(k);
					Flags flags = level.Shape.FlagsOf(k);

					if (name.Text == null || (flags & Flags.Enumerable) == 0)
						return true;

					key = Value.Of(name.Text);

					if (o.Shape == level.Shape && (flags & Flags.Accessor) == 0)
						R.Stack[m_Value].Set(ref o.Slot(k));
					else
						ok = R.Get(ref level.Object, name, m_Value);
				}

				if (!ok || !Resolve(level.Object, key))
					return false;

				bool nothing = IsNothing(ref R.Stack[m_Value]);

				if (nothing && !isArray)
					return true;

				if (level.HasItems && !Write(','))
					return false;

				level.HasItems = true;

				if (!NewLine() || !isArray && (!Quote((string)key.Object) || !Write(':') || m_Gap.Length > 0 && !Write(' ')))
					return false;

				return nothing ? Write("null") : WriteValue();
			}

			static bool IsNothing(ref Value v) { return v.IsUndefined || v.IsFunction || v.Is(Tag.Symbol); }

			// What toJSON and the replacer make of the value.
			bool Resolve(Value holder, Value key)
			{
				if (R.Stack[m_Value].HasProperties || R.Stack[m_Value].Is(Tag.BigInt))
				{
					if (!R.Get(ref R.Stack[m_Value], R.m_NameToJson, m_Call))
						return false;

					if (R.Stack[m_Call].IsFunction && !Ask((JsFunction)R.Stack[m_Call].Object, R.Stack[m_Value], key, 1))
						return false;
				}

				return (m_Replacer == null || Ask(m_Replacer, holder, key, 2)) && Open(ref R.Stack[m_Value]);
			}

			// new Number(5) and the like count as the number that they give, new String as the text.
			bool Open(ref Value v)
			{
				Value inside = Unbox(v), self = v;
				double d = 0;
				string s = null;

				if (!v.IsObject || !inside.IsNumber && !inside.IsText && !inside.IsBoolean && !inside.Is(Tag.BigInt))
					return true;

				if (inside.IsNumber ? !R.ToNumber(ref self, out d) : inside.IsText && (s = R.ToText(ref self)) == null)
					return false;

				R.Stack[m_Value] = inside.IsNumber ? Value.Of(d) : inside.IsText ? Value.Of(s) : inside;
				return true;
			}

			bool Ask(JsFunction f, Value self, Value key, int count)
			{
				Value name = key.IsNumber ? Value.Of(R.NumberText(key.Number)) : key;
				R.Stack[m_Call].Set(ref self);
				R.Stack[m_Call + 1].Set(ref name);
				R.Stack[m_Call + 2].Set(ref R.Stack[m_Value]);
				return R.Call(f, m_Call, count, m_Value);
			}

			// The value, or the start of an object, whose level is the innermost one then.
			bool WriteValue()
			{
				Value v = R.Stack[m_Value];

				if (v.IsNumber)
				{
					if (!IsFinite(v.Number))
						return Write("null");

					if (!Grow(Numerals.Longest))
						return false;

					m_Length += Numerals.Write(v.Number, new Span<char>(m_Text, m_Length, Numerals.Longest));
					return true;
				}

				if (v.IsText)
					return Quote(Rope.TextOf(v.Object));

				if (v.Is(Tag.BigInt))
					return R.FailType("Do not know how to serialize a BigInt");

				if (!v.HasItems)
					return Write(v.IsBoolean ? v.IsTrue ? "true" : "false" : "null");

				if (IsRawJson(v))
				{
					var raw = (JsObject)v.Object;
					return Write(Rope.TextOf(raw.Slot(raw.Shape.Find(R.NameOf("rawJSON", true))).Object));
				}

				if (m_Open != null ? !m_Open.Add(v.Object) : IsOpen(v.Object))
					return R.FailType("Converting circular structure to JSON");

				var level = new JsonLevel { Object = v };
				var o = (JsObject)v.Object;

				if (!R.IsList(v, out level.IsList))
					return false;

				if (v.IsArray)
					level.Count = (int)Math.Min(((JsArray)o).Size, int.MaxValue);
				else if (level.IsList)
				{
					double length;

					if (!R.Get(ref v, R.NameLength, m_Value) || !R.ToNumber(ref R.Stack[m_Value], out length))
						return false;

					level.Count = (int)Math.Min(Math.Max(length, 0), int.MaxValue);
				}
				else if (m_Names != null)
				{
					level.Keys = m_Names;
					level.Count = m_Names.Length;
				}
				else if (o.Shape.IsOwn || R.m_Names.HasFar || o.Kind == ObjectKind.View || ElementsOf(o) != null)
				{
					if (!ReadKeys(level))
						return false;
				}
				else
				{
					level.Shape = o.Shape;
					level.Count = o.Shape.Count;
				}

				return Push(level) && Write(level.IsList ? '[' : '{');
			}

			bool IsOpen(object o)
			{
				for (int k = 0; k < Depth; k++)
					if (ReferenceEquals(Levels[k].Object.Object, o))
						return true;

				if (Depth == 32)
				{
					m_Open = new HashSet<object>(ByReference.Comparer) { o };

					for (int k = 0; k < Depth; k++)
						m_Open.Add(Levels[k].Object.Object);
				}

				return false;
			}

			bool NewLine()
			{
				if (m_Gap.Length == 0)
					return true;

				if (!Write('\n') || !R.Work(Depth))
					return false;

				for (int k = 0; k < Depth; k++)
					if (!Write(m_Gap))
						return false;

				return true;
			}

			bool Quote(string s)
			{
				if (!Grow(s.Length + 2L) || !R.Work(s.Length >> 2))
					return false;

				// Nearly all of it goes as it is.
				ReadOnlySpan<char> all = s;
				char[] text = m_Text;
				int end = m_Length, from = 0;
				text[end++] = '"';

				for (; from < all.Length && IsSimple(all[from]); from++)
					text[end++] = all[from];

				m_Length = end;

				for (int k = from; k < all.Length; k++)
				{
					char c = all[k];

					if (IsSimple(c))
						continue;

					if (char.IsHighSurrogate(c) && k + 1 < s.Length && char.IsLowSurrogate(s[k + 1]))
					{
						k++;
						continue;
					}

					int known = "\"\\\b\f\n\r\t".IndexOf(c);

					if (!Write(s, from, k - from) || !Write(known >= 0 ? "\\" + "\"\\bfnrt"[known] : "\\u" + ((int)c).ToString("x4")))
						return false;

					from = k + 1;
				}

				return (from == all.Length || Write(s, from, s.Length - from)) && Write('"');
			}

			static bool IsSimple(char c) { return c >= ' ' && c != '"' && c != '\\' && (c < 0xD800 || c > 0xDFFF); }

			bool Write(char c)
			{
				if (!Grow(1))
					return false;

				m_Text[m_Length++] = c;
				return true;
			}

			bool Write(string s) { return Write(s, 0, s.Length); }

			bool Write(string s, int from, int count)
			{
				if (!Grow(count))
					return false;

				s.CopyTo(from, m_Text, m_Length, count);
				m_Length += count;
				return true;
			}

			// Room for so many characters more.
			bool Grow(long count)
			{
				if (m_Length + count <= m_Text.Length)
					return true;

				if (m_Length + count > MaxText)
					return R.Fail("RangeError", "Invalid string length");

				long size = Math.Max(m_Length + count, 2L * m_Text.Length);

				if (!R.Room(2 * size))
					return false;

				Array.Resize(ref m_Text, (int)size);
				return true;
			}
		}
	}
}
