#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || JSENGINE_HEAP // not in a finished game without its tick: ../Heap.md
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using JsEngine.Generated;

namespace JsEngine
{
	sealed partial class Runtime
	{
		// What lives in an engine, and what keeps it alive: ../Heap.md. It lives for one question of C#, and until then nothing of it is there.
		//
		// Every object is a node, also those that no script sees, such as the variable of a closure or the entries of a Map. The way to a node is that on which the walk found it
		// first, and the walk goes in rings, so it is a shortest one. What names its steps is found again when somebody reads the way: an edge has only its two ends.
		public sealed class Heap : HeapWalk
		{
			// Nobody reads a longer one, and to look for the names of more objects takes too long.
			const int MostSteps = 200, MostWays = 1000;

			readonly Runtime m_Runtime;
			readonly JsRegistry m_Registry;
			readonly HeapPlaces m_Places;
			readonly MemoryMeter m_Meter;
			readonly Dictionary<object, int> m_Ids = new Dictionary<object, int>(ByReference.Comparer);
			readonly List<object> m_Nodes = new List<object>();
			readonly List<int> m_Parents = new List<int>(); // -1: the engine itself holds it, -2: only C# does
			readonly Queue<int> m_Open = new Queue<int>(), m_Later = new Queue<int>();
			readonly Rows<long> m_Bytes = new Rows<long>();
			readonly Dictionary<object, string> m_ByHost = new Dictionary<object, string>(ByReference.Comparer); // what of C# can hold it
			readonly long m_Own; // bytes of the engine beside the nodes
			List<object> m_Inner; // not null: only what one object holds is wanted
			int m_From;
			object m_Indexed; // whose things m_Index has
			readonly Dictionary<object, int> m_Index = new Dictionary<object, int>(ByReference.Comparer);

			public Heap(Runtime runtime, JsRegistry registry)
			{
				// What a WeakRef gave stays until C# calls again, which it does now.
				if (runtime.m_Kept != null && !runtime.IsRunning)
					runtime.m_Kept.Clear();

				// What only waits for the collector is nobody's.
				GC.Collect();
				m_Runtime = runtime;
				m_Registry = registry;
				m_Places = runtime.HeapRecorder as HeapPlaces;
				m_Meter = new MemoryMeter(this);
				m_From = -1;
				Found(runtime.Global);

				foreach (ScriptVariable v in runtime.m_ScriptVariables.Values)
					Found(v.Cell);

				if (runtime.m_Modules != null)
					foreach (Module m in runtime.m_Modules.Values)
						foreach (Cell cell in m.Own.Values)
							Found(cell);

				m_Own = m_Meter.Weigh(runtime);
				Walk();
				AddThoseOfHost();
			}

			// ---- the walk ----

			public override void Found(object o)
			{
				if (!(o is JsObject || o is string || o is Cell || o is Shape || o is Name || o is IHeld || o is Rope || o is Accessor || o is FarItems || o is FunctionCode))
					return; // of C#, or weak

				if (m_Inner != null)
				{
					m_Inner.Add(o);
					return;
				}

				if (m_Ids.ContainsKey(o))
					return;

				m_Ids.Add(o, m_Nodes.Count);
				// What is reached through a prototype or the text of a function comes last: nobody means that when he asks who holds an object.
				(o is Shape || o is Name || o is FunctionCode ? m_Later : m_Open).Enqueue(m_Nodes.Count);
				m_Nodes.Add(o);
				m_Parents.Add(m_From);
				m_Bytes.Add(0);
			}

			void Walk()
			{
				while (m_Open.Count > 0 || m_Later.Count > 0)
				{
					m_From = (m_Open.Count > 0 ? m_Open : m_Later).Dequeue();
					long bytes = m_Meter.Weigh(m_Nodes[m_From]); // first: Found makes the table larger
					m_Bytes.Items[m_From] = bytes;
				}
			}

			// What is alive although no script reaches it: C# holds it, or something that does.
			void AddThoseOfHost()
			{
				var left = new List<object>();

				if (m_Registry != null)
					m_Registry.AddHeld(m_ByHost);

				if (m_Runtime.m_Kept != null)
					foreach (object o in m_Runtime.m_Kept)
						m_ByHost[o] = "a WeakRef, until the call from C# ends";

				foreach (object o in m_ByHost.Keys)
					if (!m_Ids.ContainsKey(o))
						left.Add(o);

				if (m_Places != null)
					foreach (KeyValuePair<object, HeapPlace> one in m_Places.All)
						if (!m_Ids.ContainsKey(one.Key) && !m_ByHost.ContainsKey(one.Key))
							left.Add(one.Key);

				// Of those that hold each other the first, or one of a ring: what a walk into the depth leaves last holds all that it left before, or is not held by it.
				List<object> order = Leaving(left);

				for (int k = order.Count - 1; k >= 0; k--)
				{
					m_From = -2;
					Found(order[k]);
					Walk();
				}
			}

			// Everything that One holds is done.
			sealed class Left { public object One; }

			List<object> Leaving(List<object> all)
			{
				var order = new List<object>();
				var seen = new HashSet<object>(ByReference.Comparer);
				var wanted = new HashSet<object>(all, ByReference.Comparer);
				var open = new Stack<object>();
				m_Inner = new List<object>();

				foreach (object first in all)
				{
					open.Push(first);

					while (open.Count > 0)
					{
						object one = open.Pop();

						if (one is Left left)
							order.Add(left.One);
						else if (seen.Add(one))
						{
							if (wanted.Contains(one))
								open.Push(new Left { One = one });

							m_Inner.Clear();
							m_Meter.Weigh(one);

							foreach (object x in m_Inner)
								if (!m_Ids.ContainsKey(x))
									open.Push(x);
						}
					}
				}

				m_Inner = null;
				return order;
			}

			// ---- the count ----

			public JsHeapLine[] Lines()
			{
				var lines = new Dictionary<string, JsHeapLine>();
				var owners = new JsHeapLine[m_Nodes.Count];
				Add(lines, "(engine)", "", 0, m_Own);

				for (int id = 0; id < m_Nodes.Count; id++)
				{
					string kind = KindOf(m_Nodes[id]);

					// A part of what holds it, which stands before it in the list: the entries of a Map.
					owners[id] = kind == null && m_Parents[id] >= 0 ? owners[m_Parents[id]] : Add(lines, kind ?? "(engine)", PlaceOf(m_Nodes[id]), kind == null ? 0 : 1, 0);
					owners[id].Bytes += m_Bytes.Items[id];
				}

				var all = new JsHeapLine[lines.Count];
				lines.Values.CopyTo(all, 0);
				return all;
			}

			static JsHeapLine Add(Dictionary<string, JsHeapLine> lines, string kind, string place, int count, long bytes)
			{
				JsHeapLine line;
				string key = kind + "\n" + place;

				if (!lines.TryGetValue(key, out line))
					lines.Add(key, line = new JsHeapLine(kind, place));

				line.Count += count;
				line.Bytes += bytes;
				return line;
			}

			// Null: a part of another object. In brackets: no object of a script.
			string KindOf(object o)
			{
				switch (o)
				{
					case string _:
					case Rope _:
						return "(string)";
					case Cell _:
						return "(variable of a closure)";
					case Shape _:
						return "(shape)";
					case Name _:
						return "(name)";
					case FunctionCode _:
						return "(code)";
					case BigInt _:
						return "(bigint)";
					case JsFunction f:
						return f.IsClass ? "class " + f.Name : f.Code == null ? "(function of C#)" : f.Code.IsTop ? "(script)" : "function " + (string.IsNullOrEmpty(f.Name) ? "(anonymous)" : f.Name);
					case JsArray a:
						return m_Runtime.TypeName(a);
					case PlainObject p:
						if (IsExported(p))
							return m_Runtime.TypeName(p) + " (C#)";

						int slot = p.Shape.Find(m_Runtime.NameConstructor);

						if (slot >= 0 && p.Slot(slot).IsFunction)
						{
							var f = (JsFunction)p.Slot(slot).Object;
							slot = f.Shape != null ? f.Shape.Find(m_Runtime.NamePrototype) : -1;

							if (slot >= 0 && f.Slot(slot).Object == p)
								return f.Name + ".prototype";
						}

						return m_Runtime.TypeName(p);
				}

				return null;
			}

			bool IsExported(PlainObject p) { return p.Data != null && m_Registry != null && m_Registry.IsFor(p); }

			// Where it was made, or "".
			string PlaceOf(object o) { return m_Places != null ? m_Places.Of(o) : ""; }

			// ---- the file for Chrome ----

			static readonly string[] s_NodeTypes = { "hidden", "string", "object", "code", "closure", "synthetic", "bigint", "object shape" }, s_EdgeTypes = { "context", "element", "property", "internal" };

			// A .heapsnapshot: all nodes, all edges in the order of the nodes that they start from, and the texts of both. A node is five numbers and an edge three, and an edge names the place of
			// its node among the numbers. The meta says what they are, so Chrome's tool reads files with other fields too. Its first node holds all that nothing else has to hold.
			public void Write(System.IO.TextWriter to)
			{
				var texts = new Dictionary<string, int>();
				var edges = new StringBuilder();
				var step = new StringBuilder();
				int edgeCount = 0;
				Func<string, int> number = s =>
				{
					int k;

					if (!texts.TryGetValue(s, out k))
						texts.Add(s, k = texts.Count);

					return k;
				};
				Action<int, int, int> edge = (type, name, id) => edges.Append(edgeCount++ == 0 ? "" : ",").Append(type).Append(',').Append(name).Append(',').Append(5 * (id + 2)).Append('\n');

				// The first two are the engine and C#.
				int roots = 1, held = 0;
				edges.Append("3,").Append(number("C#")).Append(",5\n");
				edgeCount = 1;

				for (int by = -1; by >= -2; by--)
					for (int id = 0; id < m_Nodes.Count; id++)
						if (m_Parents[id] == by)
						{
							edge(2, number(by == -1 ? RootName(m_Nodes[id]) : HostName(m_Nodes[id])), id);
							roots += by == -1 ? 1 : 0;
							held += by == -2 ? 1 : 0;
						}

				var nodes = new StringBuilder();
				nodes.Append("5,").Append(number("")).Append(",1,").Append(m_Own).Append(',').Append(roots).Append("\n,5,").Append(number("C#")).Append(",3,0,").Append(held).Append('\n');

				for (int id = 0; id < m_Nodes.Count; id++)
				{
					object from = m_Nodes[id];
					var seen = new HashSet<object>(ByReference.Comparer);
					int first = edgeCount;
					m_Inner = new List<object>();
					m_Meter.Weigh(from);

					foreach (object o in m_Inner)
					{
						if (!seen.Add(o))
							continue;

						if (from is JsArray a)
						{
							int k = IndexOf(a, a.Near, n => a.Items[n].Object, o);

							if (k >= 0)
							{
								edge(1, k, m_Ids[o]);
								continue;
							}
						}

						AddStep(step.Clear(), from, o, false);
						string name = step.ToString();
						edge(name.Length == 0 ? 3 : name[0] == '.' ? 2 : 0, number(name.Length == 0 ? "(part)" : name.TrimStart('.', ' ', '-', '>')), m_Ids[o]);
					}

					string kind = KindOf(from);
					int nodeType = from is string || from is Rope ? 1 : from is JsFunction ? 4 : from is JsObject ? 2 : from is FunctionCode ? 3 : from is BigInt ? 6 : from is Shape ? 7 : 0;
					string text = from is string s ? Shortened(s) : from is JsFunction f ? f.Name ?? "" : kind ?? "(part)";
					nodes.Append(',').Append(nodeType).Append(',').Append(number(text)).Append(',').Append(2 * id + 5).Append(',').Append(m_Bytes.Items[id]).Append(',').Append(edgeCount - first).Append('\n');
				}

				m_Inner = null;
				to.Write("{\"snapshot\":{\"meta\":{\"node_fields\":[\"type\",\"name\",\"id\",\"self_size\",\"edge_count\"],\"node_types\":[[\"" + string.Join("\",\"", s_NodeTypes)
					+ "\"],\"string\",\"number\",\"number\",\"number\"],\"edge_fields\":[\"type\",\"name_or_index\",\"to_node\"],\"edge_types\":[[\"" + string.Join("\",\"", s_EdgeTypes)
					+ "\"],\"string_or_number\",\"node\"],\"trace_function_info_fields\":[],\"trace_node_fields\":[],\"sample_fields\":[],\"location_fields\":[]},\"node_count\":" + (m_Nodes.Count + 2)
					+ ",\"edge_count\":" + edgeCount + ",\"trace_function_count\":0},\n\"nodes\":[");
				to.Write(nodes);
				to.Write("],\n\"edges\":[");
				to.Write(edges);
				to.Write("],\n\"trace_function_infos\":[],\"trace_tree\":[],\"samples\":[],\"locations\":[],\n\"strings\":[");
				bool isFirst = true;

				foreach (string s in texts.Keys) // in the order in which they came: nothing was removed
				{
					to.Write(isFirst ? "\"" : ",\n\"");
					isFirst = false;

					foreach (char c in s)
						if (c < ' ' || c == '"' || c == '\\' || c > '~')
							to.Write("\\u" + ((int)c).ToString("x4"));
						else
							to.Write(c);

					to.Write('"');
				}

				to.Write("]}\n");
			}

			// ---- the ways ----

			// null: nothing holds it, not even C#.
			public string WayTo(object o)
			{
				int id;
				return m_Ids.TryGetValue(o, out id) ? WayTo(id, false) + Described(o) : null;
			}

			string Described(object o)
			{
				string place = PlaceOf(o);
				return " = " + KindOf(o) + (place.Length > 0 ? ", made at " + place : "");
			}

			// The ways to all objects of a kind, those that differ only in an index or a key as one, the most frequent first.
			public string WaysTo(string kind, int most)
			{
				var counts = new Dictionary<string, int>();
				var examples = new Dictionary<string, string>();
				int all = 0;

				for (int id = 0; id < m_Nodes.Count; id++)
				{
					string its = KindOf(m_Nodes[id]);

					if (its != kind && (its == null || its + " made at " + PlaceOf(m_Nodes[id]) != kind) || ++all > MostWays)
						continue;

					string way = WayTo(id, true);
					int count;

					if (!counts.TryGetValue(way, out count))
						examples[way] = WayTo(id, false) + Described(m_Nodes[id]);

					counts[way] = count + 1;
				}

				var ways = new List<string>(counts.Keys);
				ways.Sort((a, b) => counts[a] != counts[b] ? counts[b] - counts[a] : string.CompareOrdinal(a, b));
				var text = new StringBuilder().Append(all).Append(" x ").Append(kind);

				if (all > MostWays)
					text.Append(", here are the ways to the first ").Append(MostWays);

				for (int k = 0; k < ways.Count && k < most; k++)
				{
					text.Append('\n').Append(counts[ways[k]].ToString().PadLeft(7)).Append("  ").Append(ways[k]);

					if (counts[ways[k]] == 1 || examples[ways[k]].StartsWith(ways[k] + " = ", StringComparison.Ordinal))
						continue;

					text.Append("\n         such as ").Append(examples[ways[k]]);
				}

				if (ways.Count > most)
					text.Append("\n         and ").Append(ways.Count - most).Append(" other ways");

				return text.ToString();
			}

			// isPattern: with * for each index and key.
			string WayTo(int id, bool isPattern)
			{
				var steps = new List<int>();

				for (; id >= 0; id = m_Parents[id])
					steps.Add(id);

				int last = steps.Count - 1;
				var text = new StringBuilder(id == -1 ? RootName(m_Nodes[steps[last]]) : HostName(m_Nodes[steps[last]]));

				for (int k = last - 1; k >= 0; k--)
				{
					if (last - k == MostSteps / 2 && k > MostSteps / 2)
					{
						text.Append(" -> .. ").Append(k - MostSteps / 2).Append(" steps ..");
						k = MostSteps / 2;
					}

					object o = m_Nodes[steps[k]];
					AddStep(text, m_Nodes[steps[k + 1]], o, isPattern);

					if (o is JsFunction f)
						text.Append(" -> ").Append(Described(f));
				}

				return text.ToString();
			}

			string HostName(object o)
			{
				string by;
				return (m_ByHost.TryGetValue(o, out by) ? by : "C#") + (o is JsFunction f ? " -> " + Described(f) : "");
			}

			string RootName(object o)
			{
				Runtime r = m_Runtime;

				if (o == r.Global)
					return "globalThis";

				foreach (KeyValuePair<string, ScriptVariable> v in r.m_ScriptVariables)
					if (v.Value.Cell == o)
						return v.Key;

				if (r.m_Modules != null)
					foreach (KeyValuePair<string, Module> m in r.m_Modules)
						foreach (KeyValuePair<string, Cell> own in m.Value.Own)
							if (own.Value == o)
								return m.Key + ": " + own.Key;

				if (r.m_Modules != null)
					foreach (KeyValuePair<string, Module> m in r.m_Modules)
						if (IsOfBody(m.Value, o))
							return m.Key + (NameInBody(m.Value, o) is string name ? ": " + name : "");

				for (int k = r.m_FirstTimer; r.m_Waiting != null && k < r.m_Waiting.Count; k++)
				{
					if (r.m_Waiting[k].Function == o)
						return "a timer -> " + Described((JsFunction)o);

					if (Array.Exists(r.m_Waiting[k].Arguments, v => v.Object == o))
						return "an argument of a timer";
				}

				m_Inner = new List<object>();
				r.VisitWeak(m_Meter);
				bool isWaiting = m_Inner.Contains(o);
				m_Inner = null;

				if (isWaiting)
					return "a FinalizationRegistry";

				for (int k = r.m_Jobs.First; k < r.m_Jobs.Count; k++)
				{
					Job job = r.m_Jobs.Items[k];

					if (job.Value.Object == o || job.This.Object == o || job.Function == o || job.Promise == o || job.Reaction != null)
						return "what waits for Engine.Tick";
				}

				for (int k = 0; k < r.m_Used && k < r.Stack.Length; k++)
					if (r.Stack[k].Object == o)
						return "a function that runs";

				return "the engine";
			}

			bool IsOfBody(Module m, object o)
			{
				m_Inner = new List<object>();
				VisitBody(m, m_Meter);
				bool isThere = m_Inner.Contains(o);
				m_Inner = null;
				return isThere;
			}

			string Described(JsFunction f)
			{
				string name = f.Code != null ? m_Runtime.NameOf(f.Code, f.Name) : f.Name;
				return (f.IsClass ? "class " : "function ") + (string.IsNullOrEmpty(name) ? "(anonymous)" : name) + (f.Code != null ? " (" + m_Runtime.PlaceIn(f.Code, f.Code.Start) + ")" : "");
			}

			// from holds o.
			void AddStep(StringBuilder text, object from, object o, bool isPattern)
			{
				int k;

				switch (from)
				{
					case JsFunction f:
						if (o is Cell && f.Cells != null && (k = Array.IndexOf(f.Cells, (Cell)o)) >= 0)
							text.Append(" -> ").Append(NameOf(f.Code.Captured, k));
						else if (f.Values != null && (k = Array.FindIndex(f.Values, v => v.Object == o)) >= 0)
							text.Append(" -> ").Append(NameOf(f.Code.Taken, k));
						else if (!AddProperty(text, f, o))
							text.Append(o == f.Home ? ".super" : f.Native != null && f.Native.Target == o ? " -> what it is bound to" : "");

						break;
					case JsArray a when (k = IndexOf(a, a.Near, n => a.Items[n].Object, o)) >= 0:
						text.Append('[').Append(isPattern ? "*" : k.ToString()).Append(']');
						break;
					case JsObject p:
						AddProperty(text, p, o);
						break;
					case Accessor pair:
						text.Append(o == pair.Getter ? " (getter)" : o == pair.Setter ? " (setter)" : "");
						break;
					case Table t:
						if (t.Values != null && (k = IndexOf(t, t.End, n => t.Values[n].Object, o)) >= 0)
							text.Append(".get(").Append(isPattern ? "*" : KeyText(ref t.Keys[k])).Append(')');
						else
							text.Append(t.Values != null ? ".keys()" : ".values()");

						break;
					case Generator g when o != g.Function:
						text.Append(" -> a variable of the waiting ").Append(Described(g.Function));
						break;
					case PromiseData promise:
						text.Append(o == promise.Value.Object ? " -> its result" : " -> what waits for it");
						break;
					case BoundFunction bound when o != bound.Target:
						text.Append(o == bound.This.Object ? " (this)" : " (an argument)");
						break;
					case Shape shape when o == shape.Proto:
						text.Append(".__proto__");
						break;
					case FunctionCode _ when !(o is FunctionCode):
						text.Append(" -> a constant");
						break;
				}
			}

			bool AddProperty(StringBuilder text, JsObject p, object o)
			{
				int k = p.Shape != null ? IndexOf(p, p.Shape.Count, n => p.Slot(n).Object, o) : -1;

				if (k >= 0)
					AddName(text, p.Shape.KeyOf(k));

				return k >= 0;
			}

			// Which of the things of an owner o is, or -1. Of a large one it remembers all, since who asks for one asks for the others too.
			int IndexOf(object owner, int count, Func<int, object> at, object o)
			{
				int k = 0;

				if (count > 32)
				{
					if (m_Indexed != owner)
					{
						m_Indexed = owner;
						m_Index.Clear();

						for (; k < count; k++)
							if (at(k) != null && !m_Index.ContainsKey(at(k)))
								m_Index.Add(at(k), k);
					}

					return m_Index.TryGetValue(o, out k) ? k : -1;
				}

				while (k < count && at(k) != o)
					k++;

				return k < count ? k : -1;
			}

			static void AddName(StringBuilder text, Name name)
			{
				if (name.IsPrivate && name.Description != null && !name.Description.StartsWith("#", StringComparison.Ordinal))
				{
					text.Append(" -> its value in a ").Append(name.Description);
					return;
				}

				string s = name.ToString();
				bool isPlain = s.Length > 0 && !(s[0] >= '0' && s[0] <= '9');

				foreach (char c in s)
					isPlain &= IsNamePart(c);

				if (isPlain)
					text.Append('.').Append(s);
				else
					text.Append('[').Append(name.Text != null ? "\"" + Shortened(s) + "\"" : s).Append(']');
			}

			string KeyText(ref Value key)
			{
				return key.HasProperties ? KindOf(key.Object) : key.IsText ? "\"" + Shortened(Rope.TextOf(key.Object)) + "\"" : m_Runtime.TextOf(key);
			}

			// Known only of what was compiled while a HeapPlaces was there.
			static string NameOf(Parsing.Variable[] variables, int k) { return variables != null && k < variables.Length ? variables[k].Name : "a variable"; }
		}

		// As errors name them: the file before the bundler, if there is a map.
		public string PlaceIn(FunctionCode code, int position)
		{
			string file;
			int line, column;
			PlaceOf(code, position, out file, out line, out column);
			return line > 0 ? file + ":" + line : file; // a file of compiled code can be without lines
		}

		public string NameOf(FunctionCode code, string name) { return WrittenName(code, null, 0) ?? name; }
	}

	// A place in a script that makes objects.
	sealed class HeapPlace
	{
		public Runtime Runtime;
		public FunctionCode Code;
		public int Position;
		string m_Text;

		public override string ToString()
		{
			if (m_Text != null)
				return m_Text;

			string name = Code.IsTop ? "" : Runtime.NameOf(Code, Code.Name), place = Runtime.PlaceIn(Code, Position);
			return m_Text = name.Length == 0 ? place : name + " (" + place + ")";
		}
	}

	// Notes where each object was made. An instruction that makes one goes to the end of the function, as a statement with a breakpoint does (Debugger.cs): there stand the instruction, an
	// Op.Made and a jump back. So no other instruction has another number than without, and the loop knows nothing of it.
	sealed class HeapPlaces : HeapRecorder
	{
		readonly List<HeapPlace> m_Sites = new List<HeapPlace>();
		readonly ConditionalWeakTable<object, HeapPlace> m_Places = new ConditionalWeakTable<object, HeapPlace>();
		int m_Named; // so many of them have their Code
		readonly Runtime m_Runtime;

		public HeapPlaces(Runtime runtime) { m_Runtime = runtime; }

		public IEnumerable<KeyValuePair<object, HeapPlace>> All { get { return m_Places; } }

		public string Of(object o)
		{
			HeapPlace place;
			return m_Places.TryGetValue(o, out place) ? place.ToString() : "";
		}

		public override void Made(ref Value v, int site)
		{
			HeapPlace known;

			// What a call gives can be older.
			if (v.HasProperties && !m_Places.TryGetValue(v.Object, out known))
				m_Places.Add(v.Object, m_Sites[site]);
		}

		// The register that gets the new object, or -1.
		static int Target(ref Instr i, Op next)
		{
			switch (i.Op)
			{
				case Op.NewObject:
				case Op.NewArray:
				case Op.Closure:
				case Op.MemberClosure:
				case Op.Class:
				case Op.RegExp:
				case Op.Data:
				case Op.RestProperties:
					return i.A;
				case Op.IteratorRest:
					return i.B;
				case Op.New:
					return i.C == -1 ? -1 : i.B; // super(): the object belongs to the `new` outside
				case Op.Call:
				case Op.CallRegister:
				case Op.CallCell:
				case Op.CallUp:
				case Op.CallValue:
					return next == Op.Unpack ? -1 : i.B; // Unpack: no object is made if the callee gives a literal
				default:
					return -1;
			}
		}

		public override void Compiled(Rows<Instr> code, Rows<int> positions, Rows<Handler> handlers)
		{
			int count = code.Count;
			Handler[] all = handlers.ToArray();
			var moved = new List<int>(); // the numbers of the instructions, whose islands stand one after the other behind the end

			for (int k = 0; k < count; k++)
			{
				Instr i = code.Items[k];
				int target = Target(ref i, k + 1 < count ? code.Items[k + 1].Op : Op.Move), site = m_Sites.Count;

				// A jump has 16 bits, and the number of a place 30.
				if (target < 0 || code.Count + 3 > ushort.MaxValue || site >= 1 << 30)
					continue;

				m_Sites.Add(new HeapPlace { Runtime = m_Runtime, Position = positions.Items[k] });
				moved.Add(k);
				code.Items[k] = new Instr { Op = Op.Jmp, C = (short)code.Count };

				for (int n = 0; n < 3; n++)
					positions.Add(positions.Items[k]);

				code.Add(i);
				code.Add(new Instr { Op = Op.Made, A = (short)target, B = (short)(site & 0x7fff), C = (short)(site >> 15) });
				code.Add(new Instr { Op = Op.Jmp, C = (short)(k + 1) });
			}

			if (all.Length == 0 || moved.Count == 0)
				return;

			// An error goes where it would go at home. The innermost handler still comes first.
			handlers.Count = 0;

			foreach (Handler h in all)
			{
				handlers.Add(h);

				for (int k = 0; k < moved.Count; k++)
					if (moved[k] >= h.From && moved[k] < h.To)
						handlers.Add(new Handler { From = count + 3 * k, To = count + 3 * k + 3, Target = h.Target, Register = h.Register });
			}
		}

		public override void Compiled(FunctionCode code)
		{
			for (; m_Named < m_Sites.Count; m_Named++)
				m_Sites[m_Named].Code = code;
		}
	}
}
#endif
