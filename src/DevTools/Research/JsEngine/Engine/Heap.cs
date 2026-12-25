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
			readonly List<long> m_Bytes = new List<long>();
			readonly Dictionary<object, string> m_ByHost = new Dictionary<object, string>(ByReference.Comparer); // what of C# can hold it
			readonly long m_Own; // bytes of the engine beside the nodes
			List<object> m_Inner; // not null: only what one object holds is wanted
			int m_From;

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
					m_Bytes[m_From] = m_Meter.Weigh(m_Nodes[m_From]);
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

			List<object> Leaving(List<object> all)
			{
				var order = new List<object>();
				var seen = new HashSet<object>(ByReference.Comparer);
				var wanted = new HashSet<object>(all, ByReference.Comparer);
				var open = new Stack<KeyValuePair<object, bool>>(); // true: everything that it holds is done
				m_Inner = new List<object>();

				foreach (object first in all)
				{
					open.Push(new KeyValuePair<object, bool>(first, false));

					while (open.Count > 0)
					{
						KeyValuePair<object, bool> one = open.Pop();

						if (one.Value)
							order.Add(one.Key);
						else if (seen.Add(one.Key))
						{
							if (wanted.Contains(one.Key))
								open.Push(new KeyValuePair<object, bool>(one.Key, true));

							m_Inner.Clear();
							m_Meter.Weigh(one.Key);

							foreach (object x in m_Inner)
								if (!m_Ids.ContainsKey(x))
									open.Push(new KeyValuePair<object, bool>(x, false));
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
					owners[id].Bytes += m_Bytes[id];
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

					AddStep(text, m_Nodes[steps[k + 1]], m_Nodes[steps[k]], k + 1 < last ? m_Nodes[steps[k + 2]] : null, isPattern);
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

				for (int k = r.m_FirstTimer; r.m_Waiting != null && k < r.m_Waiting.Count; k++)
				{
					if (r.m_Waiting[k].Function == o)
						return "a timer -> " + Described((JsFunction)o);

					if (Array.Exists(r.m_Waiting[k].Arguments, v => v.Object == o))
						return "an argument of a timer";
				}

				for (int k = 0; r.m_Registries != null && k < r.m_Registries.Count; k++)
					if (r.m_Registries[k].Cleanup == o || r.m_Registries[k].All.Exists(x => x.Holds.Object == o))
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

			static string Described(JsFunction f)
			{
				string name = string.IsNullOrEmpty(f.Name) ? "(anonymous)" : f.Name;
				return (f.IsClass ? "class " : "function ") + name + (f.Code != null ? " (" + PlaceIn(f.Code, f.Code.Start) + ")" : "");
			}

			// from holds o; before holds from.
			void AddStep(StringBuilder text, object from, object o, object before, bool isPattern)
			{
				switch (from)
				{
					case JsFunction f:
						{
							int k = f.Cells != null ? Array.IndexOf(f.Cells, o as Cell) : -1;

							if (o is Cell && k >= 0)
								text.Append(" -> ").Append(NameOf(f.Code.Captured, k));
							else if (f.Values != null && (k = IndexOf(f.Values, f.Values.Length, o)) >= 0)
								text.Append(" -> ").Append(NameOf(f.Code.Taken, k));
							else if (!AddProperty(text, f, o, isPattern))
								text.Append(o == f.Home ? ".super" : f.Native != null && f.Native.Target == o ? " -> what it is bound to" : "");
						}
						break;
					case JsObject p:
						AddProperty(text, p, o, isPattern);
						break;
					case Accessor pair:
						text.Append(o == pair.Getter ? " (getter)" : o == pair.Setter ? " (setter)" : "");
						break;
					case Table t:
						{
							int k = t.Values != null ? IndexOf(t.Values, t.End, o) : -1;

							if (k >= 0)
								text.Append(".get(").Append(isPattern ? "*" : KeyText(ref t.Keys[k])).Append(')');
							else
								text.Append(t.Values != null ? ".keys()" : ".values()");
						}
						break;
					case Generator g:
						if (o != g.Function)
							text.Append(" -> a variable of the waiting ").Append(Described(g.Function));

						break;
					case PromiseData promise:
						text.Append(o == promise.Value.Object ? " -> its result" : " -> what waits for it");
						break;
					case BoundFunction bound:
						text.Append(o == bound.This.Object ? " (this)" : o == bound.Target ? "" : " (an argument)");
						break;
					case Shape shape:
						if (o == shape.Proto)
							text.Append(".__proto__");

						break;
					case FunctionCode code:
						if (!(o is FunctionCode))
							text.Append(" -> a constant");

						break;
				}

				if (o is JsFunction called)
					text.Append(" -> ").Append(Described(called));
			}

			bool AddProperty(StringBuilder text, JsObject p, object o, bool isPattern)
			{
				var a = p as JsArray;
				var items = p.Data as JsArray;
				int k;

				if (a != null && (k = IndexOf(a.Items, a.Near, o)) >= 0)
				{
					text.Append('[').Append(isPattern ? "*" : k.ToString()).Append(']');
					return true;
				}

				for (k = 0; p.Shape != null && k < p.Shape.Count; k++)
					if (p.Slot(k).Object == o)
					{
						AddName(text, p.Shape.KeyOf(k));
						return true;
					}

				return false;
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

			static int IndexOf(Value[] all, int count, object o)
			{
				for (int k = 0; k < count && k < all.Length; k++)
					if (all[k].Object == o)
						return k;

				return -1;
			}

			// Known only of what was compiled while a HeapPlaces was there.
			static string NameOf(Parsing.Variable[] variables, int k) { return variables != null && k < variables.Length ? variables[k].Name : "a variable"; }
		}

		public static string PlaceIn(FunctionCode code, int position)
		{
			int line, column;
			Places.LineOf(code.Source, position, out line, out column);
			return code.File + ":" + line;
		}
	}

	// A place in a script that makes objects.
	sealed class HeapPlace
	{
		public FunctionCode Code;
		public int Position;
		string m_Text;

		public override string ToString()
		{
			return m_Text ?? (m_Text = Code.IsTop || Code.Name.Length == 0 ? Runtime.PlaceIn(Code, Position) : Code.Name + " (" + Runtime.PlaceIn(Code, Position) + ")");
		}
	}

	// Notes where each object was made. An instruction that makes one goes to the end of the function, as a statement with a breakpoint does (Debugger.cs): there stand the instruction, an
	// Op.Made and a jump back. So no other instruction has another number than without, and the loop knows nothing of it.
	sealed class HeapPlaces : HeapRecorder
	{
		readonly List<HeapPlace> m_Sites = new List<HeapPlace>();
		readonly ConditionalWeakTable<object, HeapPlace> m_Places = new ConditionalWeakTable<object, HeapPlace>();
		int m_Named; // so many of them have their Code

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
			var islands = new List<KeyValuePair<int, int>>(); // the instruction, and where it stands now

			for (int k = 0; k < count; k++)
			{
				Instr i = code.Items[k];
				int target = Target(ref i, k + 1 < count ? code.Items[k + 1].Op : Op.Move), site = m_Sites.Count;

				// A jump has 16 bits, and the number of a place 30.
				if (target < 0 || code.Count + 3 > ushort.MaxValue || site >= 1 << 30)
					continue;

				m_Sites.Add(new HeapPlace { Position = positions.Items[k] });
				islands.Add(new KeyValuePair<int, int>(k, code.Count));
				code.Items[k] = new Instr { Op = Op.Jmp, C = (short)code.Count };

				for (int n = 0; n < 3; n++)
					positions.Add(positions.Items[k]);

				code.Add(i);
				code.Add(new Instr { Op = Op.Made, A = (short)target, B = (short)(site & 0x7fff), C = (short)(site >> 15) });
				code.Add(new Instr { Op = Op.Jmp, C = (short)(k + 1) });
			}

			if (all.Length == 0 || islands.Count == 0)
				return;

			// An error goes where it would go at home. The innermost handler still comes first.
			handlers.Count = 0;

			foreach (Handler h in all)
			{
				handlers.Add(h);

				foreach (KeyValuePair<int, int> one in islands)
					if (one.Key >= h.From && one.Key < h.To)
						handlers.Add(new Handler { From = one.Value, To = one.Value + 3, Target = h.Target, Register = h.Register });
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
