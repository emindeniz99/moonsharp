using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.Diagnostics
{
	/// <summary>
	/// Says which functions of a script cost the time: <c>profiler.Enabled = true</c>, some hundred frames, then
	/// <see cref="GetFunctions"/> or <see cref="ToString(int)"/>. It looks at the script about once in 4,000 instructions, so a
	/// function that runs once for some microseconds may be missing (docs/profiling.md). Use it on the thread of the script.
	/// </summary>
	public sealed class ScriptProfiler
	{
		// Instructions between two looks, on average. Random, or a loop of the same length would hide from them.
		const int Interval = 4000;
		// The same for the time in C#: a call that takes longer than this is counted by itself.
		static readonly long s_ClrInterval = Math.Max(1, Stopwatch.Frequency / 10000);

		// Of the calls of a C# function that was quicker than this, one in up to MaxClrCalls on average is timed: two looks at
		// the clock for each cost more than many of these functions.
		static readonly long s_Quick = Math.Max(1, Stopwatch.Frequency / 200000);
		const int MaxClrCalls = 64; // twice that fits into CallbackFunction.ProfilerSkip

		readonly Script m_Script;
		// A hash table of its own. For a Dictionary with a struct as its key, IL2CPP writes 40 KB of machine code.
		readonly ScriptProfileEntry[] m_Functions = new ScriptProfileEntry[256];
		uint m_Random = 2463534242;
		int m_Samples;

		// Where the time that no function has yet began, while Lua code runs.
		long m_Mark;
		// Time of Lua code since the last look, which the function found by the next look gets. Below 0 when the C# calls that
		// were not timed got more than there was.
		long m_LuaTicks;
		// All time so far that is known to be of Lua code or of a C# function.
		long m_Accounted;
		long m_NextClr = s_ClrInterval;
		// Processor's EntryDepth in which a C# function is being timed: the time there is not Lua's.
		int m_ClrDepth;

		// Instructions until the next look when the host's call began, then the count at which it is due.
		internal long Due;

		/// <summary>
		/// Makes a profiler that is off.
		/// </summary>
		public ScriptProfiler(Script script)
		{
			if (script == null)
				throw new ArgumentNullException("script");

			m_Script = script;
		}

		/// <summary>
		/// Gets or sets whether the profiler looks. A script has one at a time: the last that was turned on. While none is on, a
		/// script does nothing for it. What was found stays until <see cref="Reset"/>.
		/// </summary>
		public bool Enabled
		{
			get { return m_Script.MainProcessor.Profiler == this; }
			set
			{
				if (value != Enabled)
				{
					m_Mark = Stopwatch.GetTimestamp();
					m_LuaTicks = 0;
					m_ClrDepth = 0;
					Due = Random(Interval);
					m_Script.MainProcessor.SetProfiler(value ? this : null);
				}
			}
		}

		/// <summary>The time in the script since the last <see cref="Reset"/>, with the C# functions that it called.</summary>
		public double TotalMilliseconds { get { return ToMilliseconds(m_Accounted); } }

		/// <summary>How often the profiler looked.</summary>
		public int Samples { get { return m_Samples; } }

		/// <summary>Forgets what was found.</summary>
		public void Reset()
		{
			Array.Clear(m_Functions, 0, m_Functions.Length);
			m_Samples = 0;
			m_Accounted = 0;
		}

		/// <summary>
		/// The functions that were found, the most expensive by <see cref="ScriptProfileEntry.SelfMilliseconds"/> first.
		/// </summary>
		public IReadOnlyList<ScriptProfileEntry> GetFunctions()
		{
			var functions = new List<ScriptProfileEntry>();

			foreach (ScriptProfileEntry first in m_Functions)
			{
				for (ScriptProfileEntry function = first; function != null; function = function.Next)
					functions.Add(function);
			}

			functions.Sort((a, b) => b.SelfTicks != a.SelfTicks ? b.SelfTicks.CompareTo(a.SelfTicks) : b.TotalTicks.CompareTo(a.TotalTicks));
			return functions;
		}

		/// <summary>The ten most expensive functions as text.</summary>
		public override string ToString() { return ToString(10); }

		/// <summary>The <paramref name="count"/> most expensive functions as text for a log, one a line.</summary>
		public string ToString(int count)
		{
			IReadOnlyList<ScriptProfileEntry> functions = GetFunctions();
			double all = 0;

			foreach (ScriptProfileEntry f in functions)
				all += f.SelfTicks;

			var sb = new StringBuilder();
			sb.AppendFormat(CultureInfo.InvariantCulture, "{0:0.00} ms in the script, {1} samples\n   self    self ms   total ms  function\n", TotalMilliseconds, m_Samples);

			for (int i = 0; i < functions.Count && i < count; i++)
			{
				ScriptProfileEntry f = functions[i];
				sb.AppendFormat(CultureInfo.InvariantCulture, "{0,6:0.0}% {1,10:0.00} {2,10:0.00}  {3}\n", 100 * f.SelfTicks / Math.Max(all, 1), f.SelfMilliseconds, f.TotalMilliseconds, f);
			}

			return sb.ToString();
		}

		internal static double ToMilliseconds(double ticks) { return ticks * 1000 / Stopwatch.Frequency; }

		// xorshift: from 1 to 2 * average - 1.
		long Random(long average)
		{
			m_Random ^= m_Random << 13;
			m_Random ^= m_Random >> 17;
			m_Random ^= m_Random << 5;
			return 1 + m_Random % (2 * average - 1);
		}

		// Lua code ran until now.
		long EndLua()
		{
			long now = Stopwatch.GetTimestamp();
			m_LuaTicks += now - m_Mark;
			m_Accounted += now - m_Mark;
			m_Mark = now;
			return now;
		}

		/// <summary>C# calls the script, for the <paramref name="depth"/>th time inside one another.</summary>
		internal void Enter(int depth)
		{
			if (depth == 1)
				m_ClrDepth = 0; // an exception can have left it
			else if (m_ClrDepth != depth - 1)
				EndLua(); // from C# that is not timed, such as a property

			m_Mark = Stopwatch.GetTimestamp();
		}

		/// <summary>That call returns.</summary>
		internal void Leave() { EndLua(); }

		/// <summary>Between two instructions of the function on top of the stack.</summary>
		internal void Look(Processor processor, long executed)
		{
			EndLua();
			Due = executed + Random(Interval);
			long ticks = Math.Max(0, m_LuaTicks);
			m_LuaTicks -= ticks;
			processor.Profile(this, ticks, null, null);
			m_Mark = Stopwatch.GetTimestamp(); // the look itself is not the script's
		}

		/// <summary>What <see cref="EndClr"/> needs of the moment before a call of a C# function.</summary>
		internal struct ClrCall
		{
			public long Start, Accounted;
			public int Depth;
		}

		internal ClrCall BeginClr(int depth)
		{
			var call = new ClrCall { Depth = m_ClrDepth };
			call.Start = m_ClrDepth == depth ? Stopwatch.GetTimestamp() : EndLua();
			call.Accounted = m_Accounted;
			m_ClrDepth = depth;
			return call;
		}

		/// <summary>
		/// The function has returned, and its frame is on top of the stack. It counts for the calls before it that were not timed.
		/// A long time counts as it is. Of short ones, one in a while counts for the others, the more likely the longer it was.
		/// <paramref name="type"/> is the type it was called on.
		/// </summary>
		internal void EndClr(Processor processor, ref ClrCall call, CallbackFunction function, Interop.IUserDataDescriptor type)
		{
			long ticks = ClrTicks(ref call);
			int calls = function.ProfilerCalls + 1, skip = 0;

			if (ticks < s_Quick)
			{
				// what the others took is in the time of Lua code
				m_LuaTicks -= ticks * (calls - 1);
				ticks *= calls;
				skip = (int)Random(Math.Min(8 * calls, MaxClrCalls)) - 1;
			}

			function.ProfilerCalls = function.ProfilerSkip = (sbyte)skip;

			if (ticks < s_ClrInterval)
			{
				if ((m_NextClr -= ticks) > 0)
					return;

				m_NextClr += Random(s_ClrInterval);
				ticks = s_ClrInterval;
			}

			processor.Profile(this, ticks, function, type);
			m_Mark = Stopwatch.GetTimestamp();
		}

		/// <summary>The function threw, and its frame may be gone: the time is that of the Lua code around it.</summary>
		internal void AbandonClr(ref ClrCall call) { m_LuaTicks += ClrTicks(ref call); }

		// The time in the function without the functions that it called.
		long ClrTicks(ref ClrCall call)
		{
			m_Mark = Stopwatch.GetTimestamp();
			m_ClrDepth = call.Depth;
			long ticks = Math.Max(0, m_Mark - call.Start - (m_Accounted - call.Accounted));
			m_Accounted += ticks;
			return ticks;
		}

		internal void BeginSample() { m_Samples++; }

		/// <summary>A function on the stack; the first of a sample is the one at work.</summary>
		internal void Add(object owner, int address, Interop.IUserDataDescriptor type, long ticks, bool atWork)
		{
			ref ScriptProfileEntry first = ref m_Functions[(owner.GetHashCode() * 31 + address) & (m_Functions.Length - 1)];
			ScriptProfileEntry function = first;

			while (function != null && (function.Address != address || function.Type != type || !function.Owner.Equals(owner)))
				function = function.Next;

			if (function == null)
			{
				function = Describe(owner, address, type);
				function.Owner = owner;
				function.Address = address;
				function.Type = type;
				function.Next = first;
				first = function;
			}

			if (function.LastSample != m_Samples)
			{
				function.LastSample = m_Samples;
				function.TotalTicks += ticks;
			}

			if (atWork)
			{
				function.SelfTicks += ticks;
				function.Samples++;
			}
		}

		ScriptProfileEntry Describe(object owner, int address, Interop.IUserDataDescriptor type)
		{
			ByteCode chunk = owner as ByteCode;

			if (chunk == null)
				return new ScriptProfileEntry(type == null ? (string)owner : (type.Type != null ? type.Type.Name : type.Name) + "." + owner, null, 0);

			string name = ScriptStackTrace.FunctionName(chunk.Code[address].OpCode == OpCode.Meta ? chunk.NameOf(ref chunk.Code[address]) : null);
			RegisterProto registers = chunk.RegisterCodeAt(address);
			SourceRef location = registers != null ? chunk.SourceAt(registers.FirstSource) : null;

			for (int i = address; location == null && i < chunk.Count; i++)
				location = chunk.SourceOf(i);

			return location == null || location.SourceIdx < 0 ? new ScriptProfileEntry(name, "?", 0)
				: new ScriptProfileEntry(name, m_Script.GetSourceCode(location.SourceIdx).Name, location.FromLine);
		}
	}
}
