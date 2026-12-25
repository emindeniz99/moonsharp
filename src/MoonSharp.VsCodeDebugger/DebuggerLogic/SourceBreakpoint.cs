#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || MOONSHARP_DEBUG_SERVER // see ReleaseBuild.cs

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using MoonSharp.Interpreter;

namespace MoonSharp.VsCodeDebugger.DebuggerLogic
{
	/// <summary>
	/// A breakpoint, conditional breakpoint or log point that a client asked for in a file, and the places it has in
	/// the scripts that loaded that file.
	/// </summary>
	internal sealed class SourceBreakpoint
	{
		static readonly Regex s_HitCondition = new Regex(@"^\s*(>=|<=|==|=|>|<|%|)\s*(\d+)\s*$");
		static readonly Regex s_LogExpression = new Regex(@"\{([^{}]+)\}");

		sealed class Place
		{
			public AsyncDebugger Debugger;
			public int SourceId;
			public int Line;
			public int Hits;
		}

		readonly List<Place> m_Places = new List<Place>();
		readonly int m_RequestedLine;
		readonly string m_Condition;
		readonly string m_LogMessage;
		readonly string m_HitOperator;
		readonly int m_HitCount;
		readonly string m_Error;
		bool m_NoCode;

		public SourceBreakpoint(int id, int line, string condition, string hitCondition, string logMessage)
		{
			Id = id;
			m_RequestedLine = line;
			m_Condition = condition;
			m_LogMessage = logMessage;

			if (condition != null)
				m_Error = CheckExpression(condition, "condition");

			if (logMessage != null)
			{
				foreach (Match match in s_LogExpression.Matches(logMessage))
					m_Error = m_Error ?? CheckExpression(match.Groups[1].Value, "log message");
			}

			if (hitCondition != null)
			{
				Match match = s_HitCondition.Match(hitCondition);

				if (match.Success && int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out m_HitCount)
					&& (m_HitCount > 0 || match.Groups[1].Value != "%"))
					m_HitOperator = match.Groups[1].Value;
				else
					m_Error = m_Error ?? "Invalid hit count: a number is expected, after one of >= > == < <= % or nothing";
			}
		}

		public int Id { get; }
		public bool Verified => m_Places.Count > 0;
		public int Line => Verified ? m_Places[m_Places.Count - 1].Line : m_RequestedLine;
		public string Message => m_Error ?? (Verified ? null : m_NoCode ? "No code at or after this line" : "No script has loaded this file yet");

		/// <summary>
		/// Finds an error in an expression without the debugged script, whose thread may be running. A file can belong
		/// to scripts of both versions of Lua, so only what neither version reads is an error here; the other errors
		/// come when the breakpoint is reached.
		/// </summary>
		static string CheckExpression(string expression, string what)
		{
			string error = null;

			foreach (LuaVersion version in new[] { LuaVersion.Lua55, LuaVersion.Lua52 })
			{
				try
				{
					new Script(CoreModules.None, version).CreateDynamicExpression(expression);
					return null;
				}
				catch (InterpreterException ex)
				{
					error = error ?? "Invalid " + what + ": " + (ex.DecoratedMessage ?? ex.Message);
				}
			}

			return error;
		}

		/// <param name="lines">The lines with code, in order.</param>
		public void AddPlace(AsyncDebugger debugger, int sourceId, List<int> lines)
		{
			if (m_Error != null)
				return;

			int index = lines.BinarySearch(m_RequestedLine);

			if (index < 0)
				index = ~index;

			if (index < lines.Count)
				m_Places.Add(new Place { Debugger = debugger, SourceId = sourceId, Line = lines[index] });
			else
				m_NoCode = true;
		}

		public void RemovePlaces(AsyncDebugger debugger)
		{
			m_Places.RemoveAll(p => p.Debugger == debugger);
		}

		public IEnumerable<int> LinesIn(AsyncDebugger debugger, int sourceId)
		{
			foreach (Place place in m_Places)
			{
				if (place.Debugger == debugger && place.SourceId == sourceId)
					yield return place.Line;
			}
		}

		/// <summary>
		/// Called on the script's thread when it reaches a line with a breakpoint. True when the script stops for this one.
		/// </summary>
		public bool IsHit(AsyncDebugger debugger, int sourceId, int line, Action<string> print)
		{
			Place place = m_Places.Find(p => p.Debugger == debugger && p.SourceId == sourceId && p.Line == line);

			if (place == null)
				return false;

			if (m_Condition != null)
			{
				try
				{
					if (!debugger.Evaluate(m_Condition, -1).CastToBool())
						return false;
				}
				catch (Exception ex)
				{
					print("Breakpoint condition '" + m_Condition + "' failed: " + ex.Message);
					return true;
				}
			}

			++place.Hits;

			if (m_HitOperator != null && !IsHitCountReached(place.Hits))
				return false;

			if (m_LogMessage == null)
				return true;

			print(FormatLogMessage(debugger));
			return false;
		}

		bool IsHitCountReached(int hits)
		{
			switch (m_HitOperator)
			{
				case ">": return hits > m_HitCount;
				case "<": return hits < m_HitCount;
				case "<=": return hits <= m_HitCount;
				case "=":
				case "==": return hits == m_HitCount;
				case "%": return hits % m_HitCount == 0;
				default: return hits >= m_HitCount;
			}
		}

		string FormatLogMessage(AsyncDebugger debugger)
		{
			return s_LogExpression.Replace(m_LogMessage, match =>
			{
				try
				{
					return debugger.Evaluate(match.Groups[1].Value, -1).ToPrintString(debugger.Script);
				}
				catch (Exception ex)
				{
					return "<" + ex.Message + ">";
				}
			});
		}
	}
}

#endif
