#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || JSENGINE_DEBUGGER // not in a finished game: Engine.Debugger.cs
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Threading;

namespace JsEngine
{
	sealed partial class Runtime
	{
		// Says where the time of the scripts goes: ../Profiler.md. Made by Engine.StartProfiling, and in no program that does not call it.
		public sealed class Profiler : Watcher
		{
			// A function under the functions that called it.
			sealed class Node
			{
				public readonly int Id;
				public readonly FunctionCode Code; // null for a function of C#, and for the first two
				public readonly string Name;
				public readonly List<Node> Children = new List<Node>();
				public long Ticks, Bytes; // of the function itself
				public int Samples;
				public long[] ByPc; // Ticks by the instruction

				public Node(int id, FunctionCode code, string name)
				{
					Id = id;
					Code = code;
					Name = name;
				}
			}

			struct Sample
			{
				public Node Node;
				public long Ticks;
			}

			// A place where the script can have been since the check before this one: an instruction of the function at `Frame`, or a function of C# that was called there.
			struct Place
			{
				public int Frame, Pc, Weight;
				public bool IsCall;
			}

			const int MostSamples = 2000000, MostNodes = 20000, MostLevels = 100, MostPlaces = 300, CSharpWeight = 10;
			const long Budget = 128 << 10; // bytes between two samples of the garbage
			const int Turns = 3000; // checks between two samples when there is no thread

			// The thread: a script comes to its next check within a microsecond. When it takes longer than this, a function of C# was running.
			static readonly long s_Late = Math.Max(1, Stopwatch.Frequency / 200000), s_Pause = Stopwatch.Frequency / 1000;

			readonly Runtime m_Runtime;
			readonly Node m_Root = new Node(1, null, "(root)"), m_Idle = new Node(2, null, "(idle)"), m_Rest = new Node(3, null, "(more functions)");
			readonly Rows<Sample> m_Samples = new Rows<Sample>();
			readonly Rows<Place> m_Places = new Rows<Place>();
			readonly bool m_HasThread;
			public Watcher Next; // the debugger
			int m_Nodes = 3;
			uint m_Random = 2463534242;
			volatile bool m_IsRunning, m_IsWanted, m_IsOver;
			long m_Asked, m_AskedLast; // when the thread asked, for the first and the last time since the script answered
			long m_Started, m_Ended, m_Mark, m_Stopped; // m_Mark: until when the time is counted
			long m_Script, m_Between; // time that no sample has yet: in scripts, and between the calls of the host
			long m_Total, m_Garbage, m_Unsaid; // m_Unsaid: bytes that no sample has yet
			long m_Held, m_Before; // what the memory limit leaves without the budget; m_MemoryLeft at the last look
			bool m_IsBudget, m_IsGarbageWanted;

			public Profiler(Runtime runtime, bool withThread = true)
			{
				if (runtime.m_Watcher is Profiler)
					throw new InvalidOperationException("the engine is being profiled");

				m_Runtime = runtime;
				Next = runtime.m_Watcher;
				runtime.m_Watcher = this;
				m_Root.Children.Add(m_Idle);
				m_Started = m_Mark = Stopwatch.GetTimestamp();
				m_Before = runtime.m_MemoryLeft;
				m_Stopped = runtime.m_StoppedTime;
				m_IsRunning = runtime.m_NativeDepth > 0; // a function of C# that a script called

#if !UNITY_WEBGL || UNITY_EDITOR
				if (withThread)
				{
					m_HasThread = true;
					new Thread(Ask) { IsBackground = true, Name = "JsProfiler", Priority = ThreadPriority.AboveNormal }.Start(new WeakReference<Profiler>(this));
				}
#endif
				if (!m_HasThread)
					runtime.m_Countdown = 1;
			}

			public override void End() { Stop(); }

			public void Stop()
			{
				if (m_IsOver)
					return;

				Count();
				m_Ended = m_Mark;
				m_IsOver = true;
				TakeBudget();
				m_Runtime.m_Watcher = Next;
			}

			// ---- the thread ----

			// It ends with the engine, also with one that nobody disposes: a thread must not be what holds it.
			static void Ask(object profiler)
			{
				do
					Thread.Sleep(1);
				while (AskOnce((WeakReference<Profiler>)profiler));
			}

			// A method of its own, so that no register of a thread that sleeps has the profiler.
			[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
			static bool AskOnce(WeakReference<Profiler> profiler)
			{
				Profiler p;

				if (!profiler.TryGetTarget(out p) || p.m_IsOver)
					return false;

				if (p.m_IsRunning)
					p.WantLook();

				return true;
			}

			void WantLook()
			{
				long now = Stopwatch.GetTimestamp();
				Volatile.Write(ref m_AskedLast, now);

				// Else it is in C# since the last time.
				if (!m_IsWanted)
				{
					Volatile.Write(ref m_Asked, now);
					m_IsWanted = true;
				}

				// The script counts down at the same time, and the 0 can be lost. Only its answer says that it was not: this thread reads its own 0 before the script's number is there.
				for (int k = 0; k < 100 && m_IsWanted; k++)
				{
					Interlocked.Exchange(ref m_Runtime.m_Countdown, 0);
					Thread.SpinWait(20);
				}
			}

			// ---- the thread of the script ----

			void Count()
			{
				long now = Stopwatch.GetTimestamp(), passed = now - m_Mark;
				m_Mark = now;

				if (m_IsRunning)
				{
					passed = Math.Max(0, passed - (m_Runtime.m_StoppedTime - m_Stopped));
					m_Script += passed;
					m_Total += passed;
				}
				else
					m_Between += passed;

				m_Stopped = m_Runtime.m_StoppedTime;
			}

			public override void Left()
			{
				if (Next != null)
					Next.Left();

				Count();
				m_IsRunning = m_IsWanted = false;
			}

			public override void Look(bool isCall)
			{
				if (Next != null)
					Next.Look(isCall);

				Runtime r = m_Runtime;

				Count();

				if (isCall)
				{
					m_IsRunning = true;
					return;
				}

				Use();

				if (m_IsBudget && r.m_MemoryLeft < 0)
				{
					TakeBudget();
					m_IsGarbageWanted = true;
				}

				// In the middle of an instruction nobody knows which one. The next check does.
				bool isPlace = r.m_Check != Check.Elsewhere || r.m_NativeTop > 0;

				if (m_IsGarbageWanted && isPlace)
				{
					m_IsGarbageWanted = false;
					Walk(out bool isCSharp);
					Node node = Take(isCSharp, true, false);
					node.Bytes += m_Unsaid;
					m_Garbage += m_Unsaid;
					m_Unsaid = 0;
				}

				// Not in the middle of Room, which takes the bytes away again after this.
				if (!m_IsBudget && r.m_Check != Check.Elsewhere && r.m_MemoryLeft > 2 * Budget)
				{
					m_Held = r.m_MemoryLeft - Budget;
					r.m_MemoryLeft = Budget;
					m_IsBudget = true;
				}

				m_Before = r.m_MemoryLeft;

				if (!m_HasThread)
					r.m_Countdown = 1 + (int)(Random() % (2 * Turns - 1));
				else if (m_Script > 2 * s_Pause && !m_IsWanted)
				{
					// Thread.Sleep of IL2CPP starts anew after each collection of the garbage: when these come more than once in a millisecond, the thread sleeps on.
					m_Asked = m_AskedLast = m_Mark;
					m_IsWanted = true;
				}

				if (!isPlace && (m_IsWanted || !m_HasThread || m_IsGarbageWanted))
					r.m_Countdown = 1;
				else if (m_IsWanted || !m_HasThread)
				{
					m_IsWanted = false;
					bool isCSharp;
					long late = m_HasThread ? m_Mark - Volatile.Read(ref m_Asked) : 0;
					// What came after the thread asked is for the next sample. Else a function of C# would get a part of the time of the one after it.
					long rest = m_HasThread ? Math.Min(m_Script, Math.Max(0, m_Mark - Volatile.Read(ref m_AskedLast))) : 0;
					m_Script -= rest;
					Walk(out isCSharp);
					AddSample(Take(isCSharp || late > s_Late, false, late > s_Pause));
					m_Script = rest;
				}

				m_Mark = Stopwatch.GetTimestamp(); // the look is not the script's
			}

			public override void GiveBack()
			{
				if (!m_IsBudget)
					return;

				Use();
				TakeBudget();
				m_IsGarbageWanted = true;
				m_Runtime.m_Countdown = 1; // the next check says who it was
			}

			// The bytes since the last look.
			void Use()
			{
				long used = m_Before - m_Runtime.m_MemoryLeft;

				if (used > 0 && used < 1L << 40) // else the host has set a limit
					m_Unsaid += used;
			}

			void TakeBudget()
			{
				if (m_IsBudget)
					m_Runtime.m_MemoryLeft += m_Held;

				m_IsBudget = false;
				m_Before = m_Runtime.m_MemoryLeft;
			}

			void AddSample(Node node)
			{
				Place place = m_Chosen;
				node.Ticks += m_Script;
				node.Samples++;

				if (node.Code != null)
					(node.ByPc ?? (node.ByPc = new long[node.Code.Code.Length]))[place.Pc] += m_Script;

				if (m_Samples.Count + 2 <= MostSamples)
				{
					m_Idle.Ticks += m_Between;
					m_Samples.Add(new Sample { Node = m_Idle, Ticks = m_Between });
					m_Samples.Add(new Sample { Node = node, Ticks = m_Script });
				}

				m_Script = m_Between = 0;
			}

			uint Random()
			{
				m_Random ^= m_Random << 13;
				m_Random ^= m_Random >> 17;
				return m_Random ^= m_Random << 5;
			}

			// ---- where it was ----

			Place m_Chosen;

			static bool IsCall(Op op) { return op == Op.Call || op == Op.New || op >= Op.CallRegister && op <= Op.CallValue; }

			static bool IsJump(Op op) { return op >= Op.Jmp && op <= Op.LoopLt; }

			static bool Allocates(Op op)
			{
				switch (op)
				{
					case Op.NewObject: case Op.NewArray: case Op.AddItems: case Op.Closure: case Op.Class: case Op.New: case Op.Concat: case Op.RegExp: case Op.NewCell: case Op.NextCell: case Op.CellFrom:
					case Op.StartGenerator: case Op.SetElem: case Op.SetField: case Op.CopyProperties: case Op.RestProperties:
						return true;
					default:
						return false;
				}
			}

			// An island of the debugger is a copy of an instruction.
			static int Home(FunctionCode code, int pc) { return code.Debug is Info info ? info.Home(pc) : pc; }

			JsFunction CSharpAt(ref Frame frame, Instr call)
			{
				Value f = m_Runtime.Stack[frame.Base + call.A];
				return f.IsFunction && ((JsFunction)f.Object).Native != null ? (JsFunction)f.Object : null;
			}

			// All instructions between the check before this one and this one into m_Places. isCSharp: a function of C# runs, or has run until now and must have taken the time.
			void Walk(out bool isCSharp)
			{
				Runtime r = m_Runtime;
				m_Places.Count = 0;
				isCSharp = false;

				// The host asks for something without a script.
				if (r.m_FrameCount == 0)
					return;

				int top = r.m_FrameCount - 1;
				FunctionCode code = r.m_Frames[top].Function.Code;
				int pc = Home(code, Math.Max(0, r.m_Pc - 1));
				Instr here = code.Code[pc];

				if (r.m_NativeTop > 0)
				{
					Add(top, pc, 1, true);
					isCSharp = true;
					return;
				}

				// The loop checks before it calls a function of a script and after one of C#.
				if (r.m_Check == Check.AfterCSharp && IsCall(here.Op))
					Add(top, pc, CSharpWeight, true);

				Back(top, pc, r.m_Check == Check.InLoop && IsJump(here.Op) && here.Target <= pc ? here.Target : 0);
			}

			void Add(int frame, int pc, int weight, bool isCall)
			{
				if (m_Places.Count < MostPlaces)
					m_Places.Add(new Place { Frame = frame, Pc = pc, Weight = weight, IsCall = isCall });
			}

			// From pc back to the last check in this function. A frame that has returned is still there behind the last one that runs.
			void Back(int frame, int pc, int least)
			{
				Runtime r = m_Runtime;
				ref Frame f = ref r.m_Frames[frame];
				Instr[] code = f.Function.Code.Code;
				int first = pc;

				for (; pc >= least && m_Places.Count < MostPlaces; pc--)
				{
					Instr i = code[pc];

					if (pc < first || frame >= r.m_FrameCount)
					{
						if (IsJump(i.Op) && i.Target <= pc || i.Op == Op.ForOf || i.Op == Op.Yield || i.Op == Op.Await)
							return;

						if (IsCall(i.Op))
						{
							int next = frame + 1;

							if (next < r.m_Frames.Length && r.m_Frames[next].Function != null && r.m_Frames[next].Function.Code != null && !r.m_Frames[next].FromHost && r.m_Frames[next].Base == f.Base + i.A + 1)
							{
								FunctionCode called = r.m_Frames[next].Function.Code;
								Back(next, (called.Debug is Info info ? info.Islands : called.Code.Length) - 1, 0);
								Add(frame, pc, 1, false);
								return;
							}

							// The loop does not check after `new` of a class of C#.
							if (i.Op != Op.New)
								return;

							Add(frame, pc, CSharpWeight, true);
							continue;
						}
					}

					Add(frame, pc, 1, false);
				}
			}

			// One of the places by chance, and the node of its function. isPause: longer than any instructions between two checks take.
			Node Take(bool isCSharp, bool forGarbage, bool isPause)
			{
				Runtime r = m_Runtime;
				int all = 0, k = 0;
				bool hasCalls = false;

				for (int p = 0; p < m_Places.Count; p++)
					hasCalls |= isCSharp && m_Places.Items[p].IsCall;

				for (int pass = 0; pass < 2 && all == 0; pass++)
					for (int p = 0; p < m_Places.Count; p++)
					{
						ref Place one = ref m_Places.Items[p];
						bool counts = hasCalls ? one.IsCall : !forGarbage || pass == 1 || one.IsCall || Allocates(r.m_Frames[one.Frame].Function.Code.Code[one.Pc].Op);

						if (pass == 1 || !counts)
							one.Weight = counts ? Math.Max(1, one.Weight) : 0;

						all += one.Weight;
					}

				if (all == 0 || isPause && !hasCalls)
				{
					m_Chosen = default(Place);
					return ChildOf(m_Root, null, all == 0 ? "(engine)" : "(garbage collector or JIT compiler)");
				}

				for (int rest = (int)(Random() % (uint)all); (rest -= m_Places.Items[k].Weight) >= 0; k++) { }

				m_Chosen = m_Places.Items[k];
				Node node = m_Root;

				for (int f = 0; f <= m_Chosen.Frame; f++)
				{
					// A deep recursion: what is in its middle says nothing, and thousands of levels would be too many for whoever walks over them.
					if (f == MostLevels && m_Chosen.Frame > 2 * MostLevels)
						f = m_Chosen.Frame - MostLevels;

					ref Frame frame = ref r.m_Frames[f];

					// C# that a script called and that called this function.
					if (frame.FromHost && f > 0)
						node = CSharpOf(node, f - 1, Math.Max(0, r.m_Frames[f - 1].Pc - 1));

					node = ChildOf(node, frame.Function.Code, null);
				}

				return m_Chosen.IsCall ? CSharpOf(node, m_Chosen.Frame, m_Chosen.Pc) : node;
			}

			Node CSharpOf(Node node, int frame, int pc)
			{
				ref Frame f = ref m_Runtime.m_Frames[frame];
				FunctionCode code = f.Function.Code;
				Instr call = code.Code[Home(code, pc)];
				JsFunction called = IsCall(call.Op) ? CSharpAt(ref f, call) : null;
				string name = null;

				if (called != null)
				{
					Value self = call.Op != Op.New ? m_Runtime.Stack[f.Base + call.A + 1] : default(Value);
					string of = self.HasProperties && self.Object != m_Runtime.Global ? m_Runtime.TypeName((JsObject)self.Object) : self.IsText ? "String" : "";
					name = (call.Op == Op.New ? "new " : of.Length > 0 && of != "Object" ? of + "." : "") + called.Name;
				}
				else if (IsCall(call.Op)) // its result is where it was itself
					name = (call.Op == Op.New ? "new " : "") + SourceAt(code, Home(code, pc));

				return ChildOf(node, null, name ?? "a getter, a setter or a conversion");
			}

			Node ChildOf(Node node, FunctionCode code, string name)
			{
				foreach (Node one in node.Children)
					if (one.Code == code && one.Name == name)
						return one;

				// Without those that called it, and with a script that makes functions without an end without its name.
				if (m_Nodes >= MostNodes && node != m_Root)
					return ChildOf(m_Root, code, name);

				if (m_Nodes >= 2 * MostNodes)
				{
					if (!m_Root.Children.Contains(m_Rest))
						m_Root.Children.Add(m_Rest);

					return m_Rest;
				}

				var made = new Node(++m_Nodes, code, name);
				node.Children.Add(made);
				return made;
			}

			// ---- what comes out ----

			public double Milliseconds { get { return Ms(m_Total + (m_IsOver || !m_IsRunning ? 0 : Stopwatch.GetTimestamp() - m_Mark)); } }

			static double Ms(long ticks) { return ticks * 1000.0 / Stopwatch.Frequency; }

			sealed class Line
			{
				public string Name, Place;
				public long Self, Total, Bytes;
				public int Samples;
				public long[] ByLine = new long[0];
			}

			string NameOf(Node n) { return n.Code == null ? n.Name.Length > 0 ? n.Name : "(anonymous)" : n.Code.IsTop ? "(top of the file)" : m_Runtime.WrittenName(n.Code, null, 0) ?? (string.IsNullOrEmpty(n.Code.Name) ? "(anonymous)" : n.Code.Name); }

			string FileAndLine(FunctionCode code)
			{
				string file;
				int line, column;
				m_Runtime.PlaceOf(code, code.Start, out file, out line, out column);
				return line > 0 ? file + ":" + line : file;
			}


			// Those of ByPc by the line in the file.
			void AddLines(Node n, ref long[] lines)
			{
				string own = null, file;
				int line, column, first = 0;

				if (n.ByPc != null)
					m_Runtime.PlaceOf(n.Code, n.Code.Start, out own, out first, out column);

				for (int pc = 0; n.ByPc != null && pc < n.ByPc.Length; pc++)
					if (n.ByPc[pc] > 0)
					{
						m_Runtime.PlaceOf(n.Code, Places.Find(n.Code.Places, pc), out file, out line, out column);

						if (file != own)
							line = first; // a bundler put a function of another file into this one

						if (line >= lines.Length)
							Array.Resize(ref lines, 2 * line + 1); // 0: a file with compiled code that has no lines

						lines[line] += n.ByPc[pc];
					}
			}

			void Collect(Node n, Dictionary<object, Line> all, List<Line> above, out long total)
			{
				Line line = null;
				total = n.Ticks;

				if (n != m_Root && n != m_Idle)
				{
					object key = (object)n.Code ?? n.Name;

					if (!all.TryGetValue(key, out line))
						all[key] = line = new Line { Name = NameOf(n), Place = n.Code == null ? n.Name.StartsWith("(", StringComparison.Ordinal) ? "" : "C#" : FileAndLine(n.Code) };

					line.Self += n.Ticks;
					line.Bytes += n.Bytes;
					line.Samples += n.Samples;
					AddLines(n, ref line.ByLine);
				}

				bool isInside = line != null && above.Contains(line); // a recursion counts once
				above.Add(line);

				foreach (Node child in n.Children)
				{
					long of;
					Collect(child, all, above, out of);

					if (child != m_Idle)
						total += of;
				}

				above.RemoveAt(above.Count - 1);

				if (line != null && !isInside)
					line.Total += total;
			}

			public string Table(int count)
			{
				var all = new Dictionary<object, Line>();
				long total;
				Collect(m_Root, all, new List<Line>(), out total);
				var lines = new List<Line>(all.Values);
				lines.Sort((a, b) => b.Self != a.Self ? b.Self.CompareTo(a.Self) : b.Bytes != a.Bytes ? b.Bytes.CompareTo(a.Bytes) : b.Total.CompareTo(a.Total));
				int samples = 0;

				foreach (Line one in lines)
					samples += one.Samples;

				var text = new StringBuilder();
				text.AppendFormat(CultureInfo.InvariantCulture, "{0:0.0} ms in scripts, {1} samples, {2:0} KB of garbage\n  self   self ms  total ms  garbage KB  function\n", Ms(m_Total), samples, m_Garbage / 1024.0);

				for (int k = 0; k < lines.Count && k < count; k++)
				{
					Line one = lines[k];

					if (one.Self == 0 && one.Total == 0 && one.Bytes == 0)
						break;

					text.AppendFormat(CultureInfo.InvariantCulture, "{0,5:0.0}% {1,9:0.0} {2,9:0.0} {3,11:0}  {4}{5}\n", 100.0 * one.Self / Math.Max(1, total), Ms(one.Self), Ms(one.Total), one.Bytes / 1024.0, one.Name, one.Place.Length > 0 ? " (" + one.Place + ")" : "");

					// The three lines that take most of the function, if they take a part worth to look at.
					for (int n = 0; n < 3; n++)
					{
						int most = 0;

						for (int l = 1; l < one.ByLine.Length; l++)
							if (one.ByLine[l] > one.ByLine[most])
								most = l;

						if (most == 0 || one.ByLine[most] * 10 < one.Self || one.ByLine[most] * 100 < total)
							break;

						text.AppendFormat(CultureInfo.InvariantCulture, "{0,5:0.0}% {1,9:0.0} {2}line {3}\n", 100.0 * one.ByLine[most] / Math.Max(1, total), Ms(one.ByLine[most]), new string(' ', 25), most);
						one.ByLine[most] = 0;
					}
				}

				return text.ToString();
			}

			// https://chromedevtools.github.io/devtools-protocol/tot/Profiler/#type-Profile
			public string CpuProfile(string folder)
			{
				var b = new StringBuilder("{\"nodes\":[");
				Write(b, m_Root, folder);
				b.Length--; // the last comma
				b.Append("],\"startTime\":1000000,\"endTime\":");
				long at = 0, before = 0;

				var ids = new StringBuilder();
				var deltas = new StringBuilder();

				// A sample stands from its time to that of the next one. Chrome takes a start at 0 for none.
				for (int k = 0; k < m_Samples.Count; k++)
				{
					Sample one = m_Samples.Items[k];

					if (one.Ticks == 0)
						continue;

					long time = (long)(Ms(at) * 1000);
					ids.Append(ids.Length > 0 ? "," : "").Append(one.Node.Id.ToString(CultureInfo.InvariantCulture));
					deltas.Append(deltas.Length > 0 ? "," : "").Append((time - before).ToString(CultureInfo.InvariantCulture));
					before = time;
					at += one.Ticks;
				}

				return b.Append((1000000 + (long)(Ms(at) * 1000)).ToString(CultureInfo.InvariantCulture)).Append(",\"samples\":[").Append(ids).Append("],\"timeDeltas\":[").Append(deltas).Append("]}").ToString();
			}

			void Write(StringBuilder b, Node n, string folder)
			{
				int line = 0, column = 0;
				string url = "";

				if (n.Code != null)
				{
					m_Runtime.PlaceOf(n.Code, n.Code.Start, out url, out line, out column);
					url = folder == null ? url : "file://" + (folder.StartsWith("/", StringComparison.Ordinal) ? "" : "/") + folder.Replace('\\', '/').TrimEnd('/') + "/" + url;
				}

				b.AppendFormat(CultureInfo.InvariantCulture, "{{\"id\":{0},\"callFrame\":{{\"functionName\":", n.Id);
				Quote(b, n.Code != null && !n.Code.IsTop ? m_Runtime.WrittenName(n.Code, null, 0) ?? n.Code.Name ?? "" : NameOf(n));
				b.Append(",\"scriptId\":\"").Append(n.Code != null ? "1" : "0").Append("\",\"url\":");
				Quote(b, url);
				b.AppendFormat(CultureInfo.InvariantCulture, ",\"lineNumber\":{0},\"columnNumber\":{1}}},\"hitCount\":{2}", line - 1, column - 1, n.Samples);

				if (n.Children.Count > 0)
				{
					b.Append(",\"children\":[");

					foreach (Node child in n.Children)
						b.Append(child.Id.ToString(CultureInfo.InvariantCulture)).Append(',');

					b.Length--;
					b.Append(']');
				}

				if (n.ByPc != null)
				{
					var lines = new long[0];
					string before = ",\"positionTicks\":[";
					AddLines(n, ref lines);

					for (int at = 0; at < lines.Length; at++)
						if (lines[at] > 0)
						{
							b.Append(before).AppendFormat(CultureInfo.InvariantCulture, "{{\"line\":{0},\"ticks\":{1}}}", at, Math.Max(1, (int)Math.Round((double)lines[at] * n.Samples / Math.Max(1, n.Ticks))));
							before = ",";
						}

					if (before == ",")
						b.Append(']'); // else no sample was at a line
				}

				b.Append("},");

				foreach (Node child in n.Children)
					Write(b, child, folder);
			}

			static void Quote(StringBuilder b, string s)
			{
				b.Append('"');

				foreach (char c in s)
					if (c == '"' || c == '\\')
						b.Append('\\').Append(c);
					else if (c < ' ' || c >= 127)
						b.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
					else
						b.Append(c);

				b.Append('"');
			}
		}
	}
}
#endif
