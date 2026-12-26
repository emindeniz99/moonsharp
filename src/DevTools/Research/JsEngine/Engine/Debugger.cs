#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || JSENGINE_DEBUGGER // not in a finished game: Engine.Debugger.cs
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using JsEngine.Parsing;
#pragma warning disable 0649 // DebugServer, in an assembly of its own, sets these fields

// The program with the debug server sets these fields; the Unity package has none, where a warning would be a line in the Console of every game.
#pragma warning disable 0649

namespace JsEngine
{
	enum StepKind { None, Into, Over, Out }

	// A line, and a column or 0, both from 1. Position, ActualLine and ActualColumn say where it went; Position is -1 as long as no file has a statement there.
	sealed class Breakpoint
	{
		public int Id, Line, Column;
		public string Condition; // null: always
		public int Position = -1, ActualLine, ActualColumn;
		internal string File; // of the script with Position
	}

	sealed class DebugFrame
	{
		public string Function, File, Source;
		public int Line, Column;
		internal int Index; // in m_Frames
	}

	delegate bool SetValue(Value v);

	sealed class DebugVariable
	{
		public string Name;
		public Value Value;
		public Accessor Accessor; // a property with a getter or a setter, which nobody calls
		public SetValue Set; // null: it cannot be set
	}

	sealed partial class Runtime
	{
		sealed class Info : DebugInfo
		{
			public FunctionCode Root; // holds the file, for who looks at this function
			public int[] Pcs, Positions; // of the statements, by their first instruction
			public bool[] IsDebugger;
			public Op[] Ops; // the instructions there
			public Breakpoint[] At; // null for none
			public Local[] Locals;
			public Variable[] Cells, Values; // what JsFunction.Cells and .Values are
			public int[] Catches;

			public int Islands; // where the first one is, two instructions each

			public int IndexOf(int pc) { return Array.BinarySearch(Pcs, pc); }
			// Where an instruction of an island belongs.
			public int Home(int pc) { return pc >= Islands ? Pcs[(pc - Islands) / 2] : pc; }

			public void Arm(FunctionCode code, bool isOn, bool all)
			{
				for (int k = 0; k < Pcs.Length; k++)
					code.Code[Pcs[k]].Op = isOn && (all || IsDebugger[k] || At != null && At[k] != null) ? Op.Trap : Ops[k];
			}
		}

		// A register, from one instruction to another.
		sealed class Local
		{
			public Variable Variable;
			public int Slot, From, To;
			public bool InCell;
		}

		sealed class Notes : DebugNotes
		{
			readonly List<int> m_Pcs = new List<int>(), m_Positions = new List<int>(), m_Catches = new List<int>();
			readonly Rows<bool> m_IsDebugger = new Rows<bool>();
			readonly List<Local> m_Locals = new List<Local>();

			public override int Variables { get { return m_Locals.Count; } }

			public override void Statement(int pc, int position, bool isDebugger)
			{
				int last = m_Pcs.Count - 1;

				// The one before had no instruction.
				if (last >= 0 && m_Pcs[last] == pc)
				{
					m_Pcs.RemoveAt(last);
					m_Positions.RemoveAt(last);
					m_IsDebugger.Count--;
				}

				m_Pcs.Add(pc);
				m_Positions.Add(position);
				m_IsDebugger.Add(isDebugger);
			}

			public override void Variable(Variable v, int slot, bool inCell, int pc)
			{
				if (v.Name.IndexOf(' ') < 0)
					m_Locals.Add(new Local { Variable = v, Slot = slot, InCell = inCell, From = pc, To = int.MaxValue });
			}

			public override void EndOfVariables(int from, int pc)
			{
				for (int k = from; k < m_Locals.Count; k++)
					m_Locals[k].To = Math.Min(m_Locals[k].To, pc);
			}

			public override void Catch(int target) { m_Catches.Add(target); }

			public override DebugInfo Finish(Rows<Instr> code, Rows<int> positions, Rows<Handler> handlers, Many<Variable> cells, Many<Variable> values)
			{
				int count = m_Pcs.Count;

				// A statement without an instruction at the end of the function.
				while (count > 0 && m_Pcs[count - 1] >= code.Count)
					count--;

				// A jump has 16 bits: a function that is so long has no stops.
				if (code.Count + 2 * count > ushort.MaxValue)
					count = 0;

				var info = new Info
				{
					Pcs = m_Pcs.GetRange(0, count).ToArray(), Positions = m_Positions.GetRange(0, count).ToArray(), IsDebugger = m_IsDebugger.ToArray(), Ops = new Op[count],
					Locals = m_Locals.ToArray(), Cells = cells.ToArray(), Values = values.ToArray(), Catches = m_Catches.ToArray(), Islands = code.Count
				};

				for (int k = 0; k < count; k++)
				{
					Instr i = code.Items[info.Pcs[k]];
					info.Ops[k] = i.Op;
					positions.Add(positions.Items[info.Pcs[k]]);
					positions.Add(positions.Items[info.Pcs[k]]);
					var back = new Instr { Op = Op.Jmp, C = (short)(info.Pcs[k] + 1) };
					// Op.Through looks at the instructions behind it, which are not here. They do the same without it.
					code.Add(i.Op == Op.Through ? back : i);
					code.Add(back);
				}

				// An error in an island goes where it would go at home. The innermost handler still comes first.
				Handler[] all = handlers.ToArray();
				handlers.Count = 0;

				foreach (Handler h in all)
				{
					handlers.Add(h);

					for (int k = 0; k < count; k++)
						if (info.Pcs[k] >= h.From && info.Pcs[k] < h.To)
							handlers.Add(new Handler { From = info.Islands + 2 * k, To = info.Islands + 2 * k + 1, Target = h.Target, Register = h.Register });
				}

				return info;
			}
		}

		// Stops the script at breakpoints, steps, `debugger;`, errors and when somebody asks for it, and looks at it then. Make it before the scripts are compiled.
		//
		// A stop is the call of Stopped, on the thread of the script, which goes on when that returns: everything from Frames on may be used only in there. The
		// methods before it can be called on any thread.
		public sealed class ScriptDebugger : DebugHook
		{
			const int EvaluateMs = 2000, MostShown = 1000, MostText = 1000;

			readonly Runtime m_Runtime;
			readonly object m_Lock = new object(); // for these two
			readonly List<WeakReference<FunctionCode>> m_Roots = new List<WeakReference<FunctionCode>>(); // of the files; as long as one of their functions can still run
			readonly Dictionary<string, Breakpoint[]> m_Breakpoints = new Dictionary<string, Breakpoint[]>();
			readonly ConditionalWeakTable<FunctionCode, Mapped> m_Mapped = new ConditionalWeakTable<FunctionCode, Mapped>(); // the roots whose map was asked for
			volatile bool m_IsOn, m_IsStale, m_IsPauseWanted;
			bool m_IsBusy; // it is stopped, or an expression of the debugger runs

			// The step that is on its way: from which depth, and in which call of a generator or an async function.
			StepKind m_Step;
			int m_Depth;
			FunctionCode m_From;
			Generator m_Generator, m_Awaiter; // m_Awaiter: the function that waits for the one that m_Generator is
			readonly HashSet<FunctionCode> m_Stepped = new HashSet<FunctionCode>();

			// Why it stops ("breakpoint", "step", "pause", "debugger statement" or "exception"), and the error for the last one. The result says how it goes on.
			public Func<string, Value, StepKind> Stopped;
			// A file was compiled, or some of its breakpoints found their places. On the thread of the script.
			public Action<string> FileLoaded;
			public volatile bool StopsAtAll, StopsAtUncaught;
			// Another thread works on a request: the script waits for it, up to 20 ms at each Look. With IL2CPP a thread that finds the lock of the collector taken sleeps up to 17 ms, and
			// each collection wakes it while the lock is still taken: a script that allocates without a pause kept the thread with the request from running for more than 20 seconds.
			public volatile bool GivesWay;

			public ScriptDebugger(Runtime runtime)
			{
				if (runtime.m_Debugger != null)
					throw new InvalidOperationException("the runtime has a debugger");

				m_Runtime = runtime;
				runtime.m_Debugger = this;

				if (runtime.m_Watcher is Profiler p)
					p.Next = this;
				else
					runtime.m_Watcher = this;
			}

			// Where the statements of a file stand in the files that a person wrote. The thread of the script reads the map, and only when the debugger is on; other threads use this.
			sealed class Mapped
			{
				public SourceMap Map; // null: it has none
				public int[] Positions, Files, Lines, Columns;
			}

			// ---- any thread ----

			// False: nothing stops, and there are no traps.
			public bool IsOn
			{
				get { return m_IsOn; }
				set { m_IsOn = value; m_IsPauseWanted = false; m_IsStale = true; }
			}

			public void Pause() { m_IsPauseWanted = true; }

			// All breakpoints of a file, by the path that the editor has for it. Their places are known afterwards if the file is loaded.
			public void SetBreakpoints(string path, Breakpoint[] breakpoints)
			{
				lock (m_Lock)
				{
					m_Breakpoints[path] = breakpoints;

					foreach (FunctionCode root in Roots())
						foreach (Breakpoint b in breakpoints)
							Find(root, path, b);
				}

				m_IsStale = true;
			}

			public void ClearBreakpoints()
			{
				lock (m_Lock)
					m_Breakpoints.Clear();

				m_IsStale = true;
			}

			// The text of a file as it was compiled last, or null.
			public string SourceOf(string file)
			{
				lock (m_Lock)
				{
					List<FunctionCode> roots = Roots();
					FunctionCode root = roots.FindLast(r => r.File == file);

					if (root != null)
						return root.Source;

					foreach (FunctionCode other in roots)
					{
						Mapped one = MappedOf(other);
						int k = one != null ? Array.IndexOf(one.Map.Files, file) : -1;
						string text = k >= 0 ? one.Map.TextOf(k) : null;

						if (text != null)
							return text;
					}

					return null;
				}
			}

			// A script can have a name such as "game/main.ts", and the editor has the whole path.
			public static bool IsSameFile(string path, string file)
			{
				path = path.Replace('\\', '/');
				file = file.Replace('\\', '/');

				while (file.StartsWith("./", StringComparison.Ordinal) || file.StartsWith("../", StringComparison.Ordinal))
					file = file.Substring(file.IndexOf('/') + 1);

				return file.Length > 0 && path.EndsWith(file, StringComparison.OrdinalIgnoreCase) && (path.Length == file.Length || file[0] == '/' || path[path.Length - file.Length - 1] == '/');
			}

			Mapped MappedOf(FunctionCode root)
			{
				Mapped mapped;
				return m_Mapped.TryGetValue(root, out mapped) && mapped.Map != null ? mapped : null;
			}

			void Find(FunctionCode root, string path, Breakpoint b)
			{
				Mapped mapped = MappedOf(root);
				int file = mapped != null ? Array.FindIndex(mapped.Map.Files, f => IsSameFile(path, f)) : -1;

				if (file < 0 && !IsSameFile(path, root.File))
					return;

				// Of two bundles with the same file, the last one with code there.
				if (b.File == null || b.File == root.File)
					b.Position = -1;

				if (file < 0)
				{
					b.File = root.File;
					Find(root, b);
					return;
				}

				int best = -1;

				for (int k = 0; k < mapped.Positions.Length; k++)
					if (mapped.Files[k] == file && (mapped.Lines[k] > b.Line || mapped.Lines[k] == b.Line && mapped.Columns[k] >= b.Column)
						&& (best < 0 || mapped.Lines[k] < mapped.Lines[best] || mapped.Lines[k] == mapped.Lines[best] && mapped.Columns[k] < mapped.Columns[best]))
						best = k;

				if (best < 0)
					return;

				b.File = root.File;
				b.Position = mapped.Positions[best];
				b.ActualLine = mapped.Lines[best];
				b.ActualColumn = mapped.Columns[best];
			}

			static void Find(FunctionCode root, Breakpoint b)
			{
				string s = root.Source;
				int start = 0;

				for (int line = 1; line < b.Line; line++)
				{
					start = s.IndexOf('\n', start) + 1;

					if (start == 0)
						return;
				}

				int least = int.MaxValue;
				First(root, start + Math.Max(b.Column - 1, 0), ref least);

				if (least == int.MaxValue)
					return;

				b.Position = least;
				Places.LineOf(s, least, out b.ActualLine, out b.ActualColumn);
			}

			static void First(FunctionCode code, int from, ref int least)
			{
				var info = code.Debug as Info;

				foreach (int position in info != null ? info.Positions : new int[0])
					if (position >= from && position < least)
						least = position;

				foreach (FunctionCode inner in code.Functions)
					First(inner, from, ref least);
			}

			// ---- the thread of the script ----

			public override DebugNotes NewNotes() { return new Notes(); }

			// A file that was loaded again and again, as while somebody writes it: the old texts go when nothing of them is left.
			List<FunctionCode> Roots()
			{
				var all = new List<FunctionCode>();
				FunctionCode root;
				m_Roots.RemoveAll(w => !w.TryGetTarget(out root));

				foreach (WeakReference<FunctionCode> w in m_Roots)
					if (w.TryGetTarget(out root))
						all.Add(root);

				return all;
			}

			static void Belongs(FunctionCode code, FunctionCode root)
			{
				if (code.Debug is Info info)
					info.Root = root;

				foreach (FunctionCode inner in code.Functions)
					Belongs(inner, root);
			}

			public override void Loaded(FunctionCode root)
			{
				lock (m_Lock)
				{
					Belongs(root, root);
					m_Roots.Add(new WeakReference<FunctionCode>(root));

					foreach (KeyValuePair<string, Breakpoint[]> one in m_Breakpoints)
						foreach (Breakpoint b in one.Value)
							Find(root, one.Key, b);
				}

				Arm();

				if (FileLoaded != null)
					FileLoaded(root.File);
			}

			public override void Look(bool isCall)
			{
				if (m_IsBusy)
					return;

				for (int k = 0; k < 20 && GivesWay; k++)
					System.Threading.Thread.Sleep(1);

				if (isCall)
				{
					m_Runtime.m_Reaction = null;

					// The host has got its result: a step over the end of a function goes on as if nobody had stepped.
					if (m_Step != StepKind.None && m_Step != StepKind.Into && m_Generator == null)
					{
						m_Step = StepKind.None;
						m_IsStale = true;
					}
				}

				if (m_IsPauseWanted && m_Step != StepKind.Into)
				{
					m_Step = StepKind.Into;
					m_IsStale = true;
				}

				if (m_IsStale)
					Arm();
			}

			void AskForMaps()
			{
				var next = new List<FunctionCode>();

				lock (m_Lock)
					foreach (FunctionCode root in Roots())
						if (!m_Mapped.TryGetValue(root, out _))
						{
							m_Mapped.Add(root, new Mapped());
							next.Add(root);
						}

				foreach (FunctionCode root in next)
				{
					bool wasBusy = m_IsBusy;
					m_IsBusy = true; // the host's loader can call the engine
					SourceMap map = m_Runtime.MapOf(root);
					m_IsBusy = wasBusy;

					if (map == null)
						continue;

					Rows<int> all = new Rows<int>(), positions = new Rows<int>(), files = new Rows<int>(), lines = new Rows<int>(), columns = new Rows<int>();
					Statements(root, all);

					for (int k = 0; k < all.Count; k++)
					{
						int file, line, column;
						string name;

						if (!map.Find(all.Items[k], out file, out line, out column, out name))
							continue;

						positions.Add(all.Items[k]);
						files.Add(file);
						lines.Add(line);
						columns.Add(column);
					}

					lock (m_Lock)
					{
						Mapped mapped = m_Mapped.GetOrCreateValue(root);
						mapped.Positions = positions.ToArray();
						mapped.Files = files.ToArray();
						mapped.Lines = lines.ToArray();
						mapped.Columns = columns.ToArray();
						mapped.Map = map;

						foreach (KeyValuePair<string, Breakpoint[]> one in m_Breakpoints)
							foreach (Breakpoint b in one.Value)
								Find(root, one.Key, b);
					}

					foreach (string file in map.Files)
						if (FileLoaded != null)
							FileLoaded(file);
				}
			}

			static void Statements(FunctionCode code, Rows<int> positions)
			{
				var info = code.Debug as Info;

				foreach (int position in info != null ? info.Positions : new int[0])
					positions.Add(position);

				foreach (FunctionCode inner in code.Functions)
					Statements(inner, positions);
			}

			void Arm()
			{
				m_IsStale = false;

				if (m_IsOn && m_Runtime.MapOf != null)
					AskForMaps();

				lock (m_Lock)
					foreach (FunctionCode root in Roots())
					{
						List<Breakpoint> here = null;

						foreach (KeyValuePair<string, Breakpoint[]> one in m_Breakpoints)
							foreach (Breakpoint b in one.Value)
								if (b.Position >= 0 && b.File == root.File)
									(here ?? (here = new List<Breakpoint>())).Add(b);

						Arm(root, root, here);
					}
			}

			void Arm(FunctionCode root, FunctionCode code, List<Breakpoint> breakpoints)
			{
				if (code.Debug is Info info)
				{
					info.At = null;

					if (breakpoints != null)
						foreach (Breakpoint b in breakpoints)
							for (int k = 0; k < info.Pcs.Length; k++)
								if (info.Positions[k] == b.Position)
									(info.At ?? (info.At = new Breakpoint[info.Pcs.Length]))[k] = b;

					info.Arm(code, m_IsOn, m_Step == StepKind.Into || m_Step != StepKind.None && m_Stepped.Contains(code));
				}

				foreach (FunctionCode inner in code.Functions)
					Arm(root, inner, breakpoints);
			}

			public override int Reached(FunctionCode code, int pc)
			{
				var info = (Info)code.Debug;
				int k = info.IndexOf(pc - 1);

				if (!m_IsBusy && m_IsOn)
				{
					m_Runtime.m_Pc = pc;
					Reached(code, info, k);
				}

				return info.Islands + 2 * k;
			}

			void Reached(FunctionCode code, Info info, int k)
			{
				Breakpoint b = info.At != null ? info.At[k] : null;

				if (info.IsDebugger[k])
					Stop("debugger statement", Value.Undefined);
				else if (b != null && IsHit(b))
					Stop("breakpoint", Value.Undefined);
				else if (m_IsPauseWanted)
					Stop("pause", Value.Undefined);
				else if (m_Step != StepKind.None && IsStepDone(code) && IsWritten(code, info.Positions[k]))
					Stop("step", Value.Undefined);
			}

			// Not what a bundler added: a step goes on there.
			bool IsWritten(FunctionCode code, int position)
			{
				SourceMap map = m_Runtime.MapOf != null ? m_Runtime.MapOf(code) : null;
				int file, line, column;
				string name;
				return map == null || map.Find(position, out file, out line, out column, out name);
			}

			bool IsHit(Breakpoint b)
			{
				if (b.Condition == null)
					return true;

				Value v;
				string error;
				return !Evaluate(0, b.Condition, out v, out error) || v.Truthy; // one that fails stops, so that somebody looks at it
			}

			Generator GeneratorOf(ref Frame frame)
			{
				FunctionCode code = frame.Function.Code;
				return code.Generator >= 0 ? m_Runtime.Stack[frame.Base + code.Generator].Object as Generator : null;
			}

			bool IsStepDone(FunctionCode code)
			{
				if (m_Step == StepKind.Into)
					return true;

				Generator g = GeneratorOf(ref m_Runtime.m_Frames[m_Runtime.m_FrameCount - 1]);

				if (g != null && g == m_Awaiter)
					return true;

				int depth = m_Runtime.m_FrameCount;

				if (m_Generator != null)
				{
					if (g == m_Generator)
						return m_Step == StepKind.Over;

					// While it waits for a promise, its caller goes on: that is not the end of a step over `await`.
					if (m_Step == StepKind.Over && m_Generator.State == GeneratorState.Suspended && m_Generator.Awaits)
						return false;

					return m_Generator.State != GeneratorState.Running;
				}

				return depth < m_Depth || m_Step == StepKind.Over && depth == m_Depth && code == m_From;
			}

			void Stop(string reason, Value error)
			{
				if (Stopped == null)
					return;

				Runtime r = m_Runtime;
				long start = Stopwatch.GetTimestamp();
				bool wasInto = m_Step == StepKind.Into;
				m_IsBusy = true;
				m_IsPauseWanted = false;
				m_Step = StepKind.None;
				StepKind next = Stopped(reason, error);
				m_IsBusy = false;
				Prepare(next);

				if (m_IsStale || !wasInto || next != StepKind.Into)
					Arm(); // else there are traps everywhere already

				start = Stopwatch.GetTimestamp() - start;
				r.m_StoppedTime += start;

				if (r.m_Deadline != long.MaxValue)
					r.m_Deadline += start;
			}

			void Prepare(StepKind step)
			{
				Runtime r = m_Runtime;
				m_Step = step;
				m_Stepped.Clear();
				m_Generator = m_Awaiter = null;

				if (step == StepKind.None || step == StepKind.Into)
					return;

				ref Frame top = ref r.m_Frames[r.m_FrameCount - 1];
				m_Depth = r.m_FrameCount;
				m_From = top.Function.Code;
				m_Generator = GeneratorOf(ref top);

				for (int k = 0; k < r.m_FrameCount; k++)
					m_Stepped.Add(r.m_Frames[k].Function.Code);

				var promise = m_Generator != null && m_Generator.Promise != null ? (PromiseData)m_Generator.Promise.Data : null;

				if (promise == null || promise.Reactions == null)
					return;

				foreach (Reaction one in promise.Reactions)
					if (one.Awaiter != null)
					{
						m_Awaiter = one.Awaiter;
						m_Stepped.Add(m_Awaiter.Function.Code);
					}
			}

			// ---- errors ----

			public override void Thrown()
			{
				if (m_IsBusy || !m_IsOn || !StopsAtAll && !(StopsAtUncaught && !IsCaught()))
					return;

				m_Runtime.m_Pc = m_Runtime.m_Frames[m_Runtime.m_FrameCount - 1].Pc;
				Stop("exception", m_Runtime.Error);
			}

			// Whether a catch of a script will have the error, as far as anybody can know it now.
			bool IsCaught()
			{
				Runtime r = m_Runtime;

				if (r.m_Stopped)
					return false;

				for (int k = r.m_FrameCount - 1; k >= 0; k--)
				{
					ref Frame frame = ref r.m_Frames[k];
					FunctionCode code = frame.Function.Code;

					if (Catches(code, frame.Pc))
						return true;

					Generator g = GeneratorOf(ref frame);
					JsObject promise = PromiseOf(g);

					if (promise == null)
						continue;

					if (WillCatch(promise, 0))
						return true;

					// Before its first await the caller has not seen the promise yet. Afterwards there is no caller.
					if (frame.FromHost && g.Registers != null)
						return false;
				}

				return r.m_Reaction != null && r.m_Reaction.Target.Promise != null && WillCatch(r.m_Reaction.Target.Promise, 0);
			}

			static JsObject PromiseOf(Generator g)
			{
				return g == null ? null : g.Requests == null ? g.Promise : g.Requests.Count > 0 ? g.Requests.Items[g.Requests.First].Promise : null;
			}

			// A finally and the end of a for-of have handlers too, and the error goes on after them.
			static bool Catches(FunctionCode code, int pc)
			{
				var info = code.Debug as Info;

				foreach (Handler h in code.Handlers)
					if (pc > h.From && pc <= h.To && code.Code[h.Target].Op != Op.AsyncFail && (info == null || Array.IndexOf(info.Catches, h.Target) >= 0))
						return true;

				return false;
			}

			static bool WillCatch(JsObject promise, int depth)
			{
				var data = promise.Data as PromiseData;

				if (data == null || data.Reactions == null || depth > 100)
					return false;

				foreach (Reaction one in data.Reactions)
				{
					if (one.OnRejected != null || one.Awaiter != null && Catches(one.Awaiter.Function.Code, one.Awaiter.Pc))
						return true;

					JsObject next = one.Awaiter != null ? PromiseOf(one.Awaiter) : one.Target.Promise;

					if (next != null && WillCatch(next, depth + 1))
						return true;
				}

				return false;
			}

			// ---- while it is stopped ----

			// The functions of the scripts, the innermost first.
			public DebugFrame[] Frames(int first, int count)
			{
				var all = new List<DebugFrame>();

				for (int k = Depth - 1 - first; k >= 0 && all.Count < count; k--)
				{
					JsFunction f = m_Runtime.m_Frames[k].Function;
					var one = new DebugFrame { Index = k, Source = f.Code.Source };
					m_Runtime.PlaceOf(f.Code, PositionOf(k), out one.File, out one.Line, out one.Column);
					one.Function = f.Code.IsTop ? "(" + one.File + ")" : m_Runtime.WrittenName(f.Code, null, 0) ?? (string.IsNullOrEmpty(f.Name) ? "(anonymous)" : f.Name);
					all.Add(one);
				}

				return all.ToArray();
			}

			public int Depth { get { return m_Runtime.m_FrameCount; } }

			// The place of a statement can differ from that of its first instruction.
			int PositionOf(int index)
			{
				ref Frame frame = ref m_Runtime.m_Frames[index];
				FunctionCode code = frame.Function.Code;
				int pc = Math.Max(0, frame.Pc - 1), k = code.Debug is Info info && index == m_Runtime.m_FrameCount - 1 && code.Code[pc].Op == Op.Trap ? info.IndexOf(pc) : -1;
				return k >= 0 ? ((Info)code.Debug).Positions[k] : Places.Find(code.Places, pc);
			}

			int IndexOf(int frame) { return m_Runtime.m_FrameCount - 1 - frame; }

			// frame: 0 is the innermost.
			public List<DebugVariable> Locals(int frame)
			{
				Runtime r = m_Runtime;
				var all = new List<DebugVariable>();
				int index = IndexOf(frame);
				Frame f = r.m_Frames[index];
				var info = f.Function.Code.Debug as Info;
				Value self = ThisOf(frame);
				all.Add(new DebugVariable { Name = "this", Value = self });

				if (info == null)
					return all;

				int pc = info.Home(Math.Max(0, f.Pc - 1)), position = PositionOf(index);
				var seen = new HashSet<string>();

				// The innermost of a name comes last.
				for (int k = info.Locals.Length - 1; k >= 0; k--)
				{
					Local v = info.Locals[k];

					if (pc < v.From || pc >= v.To || !seen.Add(v.Variable.Name))
						continue;

					int slot = f.Base + v.Slot;
					bool isLet = v.Variable.Kind == VariableKind.Let || v.Variable.Kind == VariableKind.Const || v.Variable.Kind == VariableKind.Class;

					if (v.InCell)
						AddCell(all, v.Variable, r.Stack[slot].Object as Cell);
					else if (!isLet || position >= v.Variable.Declared) // before that the register has something else
						Add(all, v.Variable, r.Stack[slot], x => { r.Stack[slot] = x; return true; });
				}

				all.Reverse(1, all.Count - 1);
				return all;
			}

			// Of the functions around it, as far as this one uses them.
			public List<DebugVariable> Captured(int frame)
			{
				var all = new List<DebugVariable>();
				JsFunction f = m_Runtime.m_Frames[IndexOf(frame)].Function;

				if (!(f.Code.Debug is Info info))
					return all;

				for (int k = 0; f.Cells != null && k < info.Cells.Length && k < f.Cells.Length; k++)
					AddCell(all, info.Cells[k], f.Cells[k]);

				for (int k = 0; f.Values != null && k < info.Values.Length && k < f.Values.Length; k++)
				{
					int at = k;
					Add(all, info.Values[k], f.Values[k], x => { f.Values[at] = x; return true; });
				}

				all.RemoveAll(v => v.Name == "this" || v.Name.IndexOf(' ') >= 0 || v.Name == "import.meta");
				return all;
			}

			// let, const and class at the top of the scripts.
			public List<DebugVariable> Scripts()
			{
				var all = new List<DebugVariable>();

				foreach (ScriptVariable v in m_Runtime.m_ScriptVariables.Values)
					AddCell(all, v.Variable, v.Cell);

				return all;
			}

			public Value Global { get { return Value.Of(m_Runtime.Global); } }

			static void AddCell(List<DebugVariable> all, Variable v, Cell cell)
			{
				if (cell != null)
					Add(all, v, cell.Value, x => { cell.Value = x; return true; });
			}

			static void Add(List<DebugVariable> all, Variable v, Value value, SetValue set)
			{
				if (value.Type < Tag.Cell && !value.IsHole)
					all.Add(new DebugVariable { Name = v.Name, Value = value, Set = v.Kind == VariableKind.Const || v.Kind == VariableKind.FunctionName || v.Kind == VariableKind.Import ? null : set });
			}

			Value ThisOf(int frame)
			{
				ref Frame f = ref m_Runtime.m_Frames[IndexOf(frame)];
				Value v = m_Runtime.Stack[f.Base];

				if (f.Function.Code.Kind == FunctionKind.Arrow)
				{
					var info = f.Function.Code.Debug as Info;
					int cell = info != null ? Array.IndexOf(info.Cells, Compiler.ThisVariable) : -1, at = info != null ? Array.IndexOf(info.Values, Compiler.ThisVariable) : -1;
					v = cell >= 0 ? f.Function.Cells[cell].Value : at >= 0 ? f.Function.Values[at] : Value.Undefined;
				}

				return v.IsHole ? Value.Undefined : v;
			}

			// Runs a text in a frame: it sees and sets the variables there. Nothing stops in it, and it ends after two seconds.
			public bool Evaluate(int frame, string text, out Value v, out string error)
			{
				Runtime r = m_Runtime;
				List<DebugVariable> variables = Captured(frame);
				variables.AddRange(Locals(frame));
				Value self = variables.Find(x => x.Name == "this").Value;
				var known = new Dictionary<string, ScriptVariable>();

				foreach (DebugVariable one in variables)
					known[one.Name] = new ScriptVariable { Variable = new Variable { Name = one.Name, Kind = one.Set != null ? VariableKind.Let : VariableKind.Const }, Cell = new Cell { Value = one.Value } };

				JsFunction f;
				v = Value.Undefined;
				string file = r.m_Frames[IndexOf(frame)].Function.Code.File;
				bool typeScript = file.EndsWith("ts", StringComparison.Ordinal) || file.EndsWith("tsx", StringComparison.Ordinal);

				// {a: 1} is an object here and not a block.
				if (!Compile("(" + text + "\n)", typeScript, known, out f, out error) && !Compile(text, typeScript, known, out f, out error))
					return false;

				bool ok = Run(() => r.CallWith(f, self, 0, default(Value), r.Top()), out v, out error);

				foreach (DebugVariable one in variables)
				{
					Value now = known[one.Name].Cell.Value, before = one.Value;

					if (one.Set != null && !SameValue(ref now, ref before))
						one.Set(now);
				}

				return ok;
			}

			bool Compile(string text, bool typeScript, Dictionary<string, ScriptVariable> known, out JsFunction f, out string error)
			{
				f = null;
				error = null;
				m_Runtime.m_IsForDebugger = true;

				try
				{
					f = Compiler.CompileScript(m_Runtime, text, typeScript, true, "<debugger>", known);
					return true;
				}
				catch (JsError e) { error = e.Text ?? e.Message; }
				catch (NotSupportedException e) { error = e.Message; }
				finally { m_Runtime.m_IsForDebugger = false; }

				return false;
			}

			// Something that can run a script, in the middle of another one that must not notice it. Its result is at Top.
			bool Run(Func<bool> what, out Value v, out string error)
			{
				Runtime r = m_Runtime;
				Value oldError = r.Error, oldResult = r.m_Result;
				JsFunction newTarget = r.NewTarget, thrownIn = r.m_ThrownIn;
				int pc = r.m_Pc, thrownPc = r.m_ThrownPc, framePc = r.m_Frames[r.m_FrameCount - 1].Pc;
				bool isNew = r.m_IsNew, stopped = r.m_Stopped, wasBusy = m_IsBusy;
				long deadline = r.m_Deadline, start = Stopwatch.GetTimestamp();
				m_IsBusy = true;
				r.m_Stopped = r.m_IsNew = false;
				r.m_Deadline = start + EvaluateMs * Stopwatch.Frequency / 1000;
				int at = r.Top();
				bool ok = (at + 1 < r.Stack.Length || r.Grow(at + 2)) && what();
				v = ok ? r.Stack[at] : r.Error;
				error = ok ? null : v.HasProperties && ((JsObject)v.Object).Data is Trace ? r.HeaderOf((JsObject)v.Object) : Show(v);
				r.Error = oldError;
				r.m_Result = oldResult;
				r.NewTarget = newTarget;
				r.m_ThrownIn = thrownIn;
				r.m_ThrownPc = thrownPc;
				r.m_Pc = pc;
				r.m_Frames[r.m_FrameCount - 1].Pc = framePc;
				r.m_IsNew = isNew;
				r.m_Stopped = stopped;
				r.m_Deadline = deadline != long.MaxValue ? deadline + Stopwatch.GetTimestamp() - start : deadline;
				m_IsBusy = wasBusy;
				return ok;
			}

			// ---- values ----

			// On one line, and not longer than MostText.
			public string Show(Value v)
			{
				if (v.IsText)
				{
					string s = Rope.TextOf(v.Object);
					v = Value.Of(s.Length > MostText ? s.Substring(0, MostText) + "... (" + s.Length + " characters)" : s);
				}

				string text = new Inspector(m_Runtime, 0).Show(v);

				if (v.HasProperties)
				{
					var line = new StringBuilder();

					foreach (string part in text.Split('\n'))
						line.Append(line.Length > 0 ? " " : "").Append(part.Trim());

					text = line.ToString();
				}

				return text.Length > MostText + 50 ? text.Substring(0, MostText) + "..." : text;
			}

			public string TypeOf(Value v) { return Runtime.TypeOf(ref v); }

			// What an editor shows when somebody opens a value: its own properties, without calling a getter, what is in a map or a set, and its prototype.
			public List<DebugVariable> Children(Value v)
			{
				Runtime r = m_Runtime;
				var all = new List<DebugVariable>();
				JsObject o = v.HasProperties ? r.ObjectOf(ref v) : null;

				if (o == null)
					return all;

				if (o.Data is ProxyTarget proxy)
				{
					all.Add(new DebugVariable { Name = "[[Target]]", Value = ValueOf(proxy.Target) });
					all.Add(new DebugVariable { Name = "[[Handler]]", Value = ValueOf(proxy.Handler) });
					return all;
				}

				var places = new List<int>();
				Descriptor d;
				r.PlacesOf(o, places);

				foreach (int at in places)
				{
					if (all.Count >= MostShown)
						break;

					if (r.GetOwn(o, at, null, out d))
						all.Add(Property(v, r.NumberText(at), Value.Of((double)at), ref d));
				}

				if (o.Kind == ObjectKind.Array)
					all.Add(new DebugVariable { Name = "length", Value = Value.Of(((JsArray)o).Size) });

				for (int k = 0; k < o.Shape.Count && all.Count < MostShown; k++)
				{
					Name name = o.Shape.KeyOf(k);

					if (!r.GetOwn(o, -1, name, out d))
						continue;

					if (name.Text != null)
						all.Add(Property(v, name.Text, Value.Of(name.Text), ref d));
					else
						all.Add(new DebugVariable { Name = name.ToString(), Value = d.Value, Accessor = AccessorOf(ref d) });
				}

				if (o.Data is Table table)
					for (int k = 0; k < table.End && all.Count < MostShown; k++)
						if (!table.Keys[k].IsHole)
							all.Add(new DebugVariable { Name = table.IsMap ? "[" + Show(table.Keys[k]) + "]" : "[" + k + "]", Value = table.IsMap ? table.Values[k] : table.Keys[k] });

				if (places.Count + o.Shape.Count > MostShown || all.Count >= MostShown)
					all.Add(new DebugVariable { Name = "...", Value = Value.Of("only the first " + MostShown + " are shown") });

				all.Add(new DebugVariable { Name = "[[Prototype]]", Value = ValueOf(o.Shape.Proto) });
				return all;
			}

			static Accessor AccessorOf(ref Descriptor d) { return d.IsAccessor ? new Accessor { Getter = d.Getter, Setter = d.Setter } : null; }

			DebugVariable Property(Value owner, string name, Value key, ref Descriptor d)
			{
				Runtime r = m_Runtime;
				bool canSet = d.IsAccessor ? d.Setter != null : (d.Flags & Flags.Writable) != 0;
				return new DebugVariable
				{
					Name = name, Value = d.Value, Accessor = AccessorOf(ref d), Set = !canSet ? null : (SetValue)(x =>
					{
						Value ignored;
						string error;
						return Run(() => r.WriteElement(ref owner, ref key, ref x), out ignored, out error);
					})
				};
			}
		}
	}
}
#endif
