using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.CoreLib;
using MoonSharp.Interpreter.Debugging;

namespace MoonSharp.Hosting
{
	/// <summary>
	/// One script context with a JSON-in, JSON-out API. The browser (WebAssembly), the JVM worker and the
	/// .NET CLI all wrap this class, so the same script sees the same values everywhere.
	///
	/// Every method returns a result envelope as JSON text and never throws for script problems:
	///   { "ok": true,  "value": ..., "output": "...", "timing": { "compileMs": n, "runMs": n } }
	///   { "ok": false, "error": { "kind": "...", "message": "...", "chunk": "...", "line": n, "column": n, "endLine": n, "endColumn": n,
	///                             "variable": { "kind": "...", "name": "..." }, "stack": [...], "frames": [...] }, "output": "..." }
	/// kind is "syntax", "runtime", "memory", "input", "output", "host" or "interrupted".
	///
	/// A ScriptHost is not thread-safe. Use one per thread, or a pool.
	/// </summary>
	public sealed class ScriptHost
	{
		/// <summary>Version of the JSON contract. Bump it when a value mapping or the envelope changes.</summary>
		public static readonly int ContractVersion = 1;

		readonly Script m_Script;
		readonly LuaJson m_Json;
		readonly InMemoryScriptLoader m_Loader = new InMemoryScriptLoader();
		// By module, then by function.
		readonly Dictionary<string, Dictionary<string, DynValue>> m_FunctionCache = new Dictionary<string, Dictionary<string, DynValue>>();
		// What the scripts printed, as it stands in the JSON of the envelope.
		StringBuilder m_Output = new StringBuilder();
		// The require of the library, taken before a script runs: a script can give the global another value.
		readonly DynValue m_Require;
		long m_Deadline;
		string m_Interruption;
		// Calls that run. More than one when a function of the host, called by a script, calls this host again.
		int m_Depth;

		/// <summary>
		/// The modules every host supports: everything except io, os system calls and debug, which have
		/// no browser equivalent (opening stdin throws PlatformNotSupportedException on WebAssembly).
		/// Using one set everywhere keeps a script from working on the server and failing in the browser.
		/// </summary>
		public static readonly CoreModules PortableModules = CoreModules.Preset_SoftSandbox | CoreModules.LoadMethods;

		/// <summary>A context with the default options.</summary>
		public ScriptHost()
			: this(new ScriptHostOptions())
		{
		}

		/// <summary>
		/// A context. Every transport makes its options into a <see cref="ScriptHostOptions"/>, so they offer the same choice.
		/// </summary>
		public ScriptHost(ScriptHostOptions options)
		{
			// The modules would not be there, and the script's first int64.new would say so only then.
			if (options.Int64 && options.LanguageVersion == LuaVersion.Lua55)
				throw new ArgumentException("int64 is for lua: '5.2'; Lua 5.5 has 64-bit integers of its own, leave the option out");

			m_Script = new Script(options.Int64 ? options.Modules | CoreModules.Int64 : options.Modules, options.LanguageVersion);
			m_Script.Options.ScriptLoader = m_Loader;
			m_Script.Options.DebugPrint = Print;
			m_Script.Options.InterruptHandler = CheckLimits;
			m_Script.Options.LuauFeatures = options.Luau ? LuauFeatures.All : LuauFeatures.None;
			// The loader holds only what the host passed to Load.
			m_Script.Options.BinaryChunks = options.AllowBytecode ? BinaryChunks.FromScriptLoader : BinaryChunks.Refused;
			m_Json = new LuaJson(m_Script) { CheckTime = CheckTime };
			m_Require = m_Script.Globals.Get("require");
		}

		/// <summary>
		/// The language version as the transports name it: "5.5", which is also what a missing option means,
		/// or "5.2".
		/// </summary>
		public static LuaVersion ParseLuaVersion(string text)
		{
			if (text == null || text == "5.5")
				return LuaVersion.Lua55;

			if (text == "5.2")
				return LuaVersion.Lua52;

			throw new ArgumentException("unknown Lua version '" + text + "' (5.2 or 5.5)");
		}

		bool AllowBytecode { get { return m_Script.Options.BinaryChunks == BinaryChunks.FromScriptLoader; } }

		/// <summary>
		/// Instructions one call into the script may run, or 0 for no limit. Every operation that runs Lua counts
		/// on its own: load runs the module body, invoke the function, and run the chunk and then the function it
		/// returns. A script over the limit stops with error kind "interrupted"; pcall cannot catch it, and the
		/// context stays usable. The VM checks every 10,000 instructions, and the count is the same on every host.
		/// </summary>
		public long InstructionLimit
		{
			get { return m_InstructionLimit; }
			set { m_InstructionLimit = Limit(value); }
		}

		/// <summary>
		/// Milliseconds one operation may take, compiling the source that the host brings included, or 0 for no limit:
		/// also <see cref="Interpreter.Script.TimeLimitMs"/>. Checked with the instruction limit, every
		/// 10,000 instructions, and every 10,000 steps of the compiler or a long library call (pattern matching,
		/// string.rep, table.concat, table.sort).
		/// </summary>
		public int TimeLimitMs
		{
			get { return m_Script.TimeLimitMs; }
			set { m_Script.TimeLimitMs = (int)Limit(value); }
		}

		long m_InstructionLimit;

		// A negative limit is a mistake of the host, such as a budget that ran out, and must not mean "no limit".
		static long Limit(long value)
		{
			if (value < 0)
				throw new ArgumentOutOfRangeException("value", "a limit is 0 (none) or positive");

			return value;
		}

		/// <summary>
		/// Bytes the values of the context may take, or 0 for no limit: <see cref="Interpreter.Script.MemoryLimit"/>.
		/// What a call prints and the JSON of its result may take as much each, and an error is cut there. A script
		/// that needs more gets the error "not enough memory" (kind "memory"), which pcall catches.
		/// </summary>
		public long MemoryLimit
		{
			get { return m_Script.MemoryLimit; }
			set { m_Script.MemoryLimit = Limit(value); }
		}

		/// <summary>The underlying script, for hosts that also expose CLR objects or call functions directly.</summary>
		public Script Script { get { return m_Script; } }

		public static string EngineVersion
		{
			get { return string.Format(CultureInfo.InvariantCulture, "moonsharp {0} (lua {1}, contract {2})", Script.VERSION, Script.LUA_VERSION, ContractVersion); }
		}

		// Source, or with AllowBytecode a dump as text (docs/hosting.md, "Precompiled scripts"). That dump is the
		// host's own, so it goes the way of the host's dumps; Script.LoadString refuses every dump here.
		DynValue LoadChunk(string source, string chunkName)
		{
			if (!AllowBytecode || !source.StartsWith(StringModule.BASE64_DUMP_HEADER, StringComparison.Ordinal))
				return m_Script.LoadString(source, null, chunkName);

			using (var stream = new MemoryStream(Encoding.ASCII.GetBytes(source)))
				return m_Script.LoadStream(stream, null, chunkName);
		}

		/// <summary>
		/// Compiles source without running it. Use it to reject scripts with syntax errors before publishing. The
		/// context keeps nothing of it, so it can check any number of scripts under a memory limit.
		/// </summary>
		public string Validate(string chunkName, string source)
		{
			return Execute(() =>
			{
				if (!AllowBytecode || !source.StartsWith(StringModule.BASE64_DUMP_HEADER, StringComparison.Ordinal))
					m_Script.CheckString(source, chunkName);
				else
					using (var stream = new MemoryStream(Encoding.ASCII.GetBytes(source)))
						m_Script.CheckStream(stream, chunkName);

				return null;
			}, true);
		}

		/// <summary>
		/// Registers a module and runs it, as require(moduleId) would. Loading the same id again replaces the
		/// module and drops cached functions, so a new script version takes effect on the next call.
		/// The result lists the function names the module exports: { "module": id, "functions": [...] }.
		/// </summary>
		public string Load(string moduleId, string source)
		{
			// A load that fails leaves no module: its source would run again with the next invoke or require, and
			// a module that the host was told is not there could answer.
			return Execute(() =>
			{
				Unload(moduleId);
				m_Loader.Set(moduleId, source);
				return Describe(moduleId, Require(moduleId));
			}, false, () => Unload(moduleId));
		}

		DynValue Describe(string moduleId, DynValue module)
		{
			var names = new List<string>();

			if (module.Type == DataType.Table)
				foreach (TablePair pair in module.Table.Pairs)
					if (pair.Key.Type == DataType.String && (pair.Value.Type == DataType.Function || pair.Value.Type == DataType.ClrFunction))
						names.Add(pair.Key.String);

			names.Sort(StringComparer.Ordinal);

			var functions = new Table(m_Script);
			functions.MetaTable = m_Json.ArrayMetatable;

			for (int i = 0; i < names.Count; i++)
				functions.Set(i + 1, DynValue.NewString(names[i]));

			var result = new Table(m_Script);
			result.Set("module", DynValue.NewString(moduleId));
			result.Set("functions", DynValue.NewTable(functions));
			return DynValue.NewTable(result);
		}

		public bool Unload(string moduleId)
		{
			Table loaded = PackageLoaded();

			if (loaded != null)
				loaded.Set(moduleId, DynValue.Nil);

			m_FunctionCache.Remove(moduleId);
			return m_Loader.Remove(moduleId);
		}

		/// <summary>
		/// Calls a function exported by a loaded module. argsJson is a JSON array of arguments.
		/// When functionName is null or empty, the module's return value itself is called.
		/// </summary>
		public string Invoke(string moduleId, string functionName, string argsJson)
		{
			return Execute(() =>
			{
				DynValue[] args = m_Json.ParseArguments(argsJson);
				DynValue function = ResolveFunction(moduleId, functionName);
				return m_Script.Call(function, args);
			}, false);
		}

		/// <summary>
		/// Compiles and runs a chunk once. If the chunk returns a function, it is called with the parsed
		/// input (a JSON value, or nothing when inputJson is empty) and its result is returned.
		/// </summary>
		public string Run(string chunkName, string source, string inputJson)
		{
			return Execute(() =>
			{
				DynValue chunk = LoadChunk(source, chunkName);
				DynValue result = m_Script.Call(chunk);

				if (result.Type == DataType.Function || result.Type == DataType.ClrFunction)
				{
					DynValue[] args = string.IsNullOrEmpty(inputJson) ? new DynValue[0] : new[] { m_Json.Parse(inputJson) };
					result = m_Script.Call(result, args);
				}

				return result;
			}, false);
		}

		DynValue Require(string moduleId)
		{
			if (m_Require.Type != DataType.Function && m_Require.Type != DataType.ClrFunction)
				throw new HostException("host", "require is not available: enable CoreModules.LoadMethods");

			return m_Script.Call(m_Require, DynValue.NewString(moduleId));
		}

		Table PackageLoaded()
		{
			DynValue package = m_Script.Globals.Get("package");

			if (package.Type != DataType.Table)
				return null;

			DynValue loaded = package.Table.Get("loaded");
			return loaded.Type == DataType.Table ? loaded.Table : null;
		}

		DynValue ResolveFunction(string moduleId, string functionName)
		{
			Dictionary<string, DynValue> functions;
			DynValue cached;

			if (m_FunctionCache.TryGetValue(moduleId, out functions) && functions.TryGetValue(functionName ?? "", out cached))
				return cached;

			if (!m_Loader.Contains(moduleId))
				throw new HostException("host", "module '" + moduleId + "' is not loaded");

			DynValue module = Require(moduleId);
			DynValue function = string.IsNullOrEmpty(functionName)
				? module
				: (module.Type == DataType.Table ? module.Table.Get(functionName) : DynValue.Nil);

			if (function.Type != DataType.Function && function.Type != DataType.ClrFunction)
				throw new HostException("host", string.IsNullOrEmpty(functionName)
					? "module '" + moduleId + "' did not return a function"
					: "module '" + moduleId + "' has no function '" + functionName + "'");

			if (functions == null)
				m_FunctionCache[moduleId] = functions = new Dictionary<string, DynValue>();

			functions[functionName ?? ""] = function;
			return function;
		}

		bool CheckLimits(long executed)
		{
			if (InstructionLimit > 0 && executed >= InstructionLimit)
				m_Interruption = string.Format(CultureInfo.InvariantCulture, "instruction limit of {0} exceeded", InstructionLimit);
			else if (m_Deadline != 0 && Stopwatch.GetTimestamp() >= m_Deadline)
				m_Interruption = TimeIsOver();

			return m_Interruption != null;
		}

		string TimeIsOver()
		{
			return string.Format(CultureInfo.InvariantCulture, "time limit of {0} ms exceeded", TimeLimitMs);
		}

		void CheckTime()
		{
			if (m_Deadline != 0 && CheckLimits(0))
				throw new HostException("interrupted", m_Interruption);
		}

		// The characters that one text of an envelope may take. The interpreter does not count these texts: they are
		// not values of the script.
		int MaxText
		{
			get { return MemoryLimit > 0 ? (int)Math.Min(MemoryLimit / sizeof(char), int.MaxValue) : int.MaxValue; }
		}

		void Print(string s)
		{
			int before = m_Output.Length;
			LuaJson.Escape(s, m_Output, MaxText);
			m_Output.Append("\\n");

			if (m_Output.Length > MaxText)
			{
				m_Output.Length = before;
				throw ScriptRuntimeException.NotEnoughMemory();
			}
		}

		string Execute(Func<DynValue> action, bool compileOnly, Action failed = null)
		{
			var sb = new StringBuilder();
			long start = Stopwatch.GetTimestamp();
			int printed = m_Output.Length;

			// A call inside a call leaves the outer one its output and its limits: a script that reaches such a
			// function of the host would otherwise get a new time limit with every call of it.
			if (m_Depth++ == 0)
			{
				m_Interruption = null;
				m_Json.MaxLength = MaxText;
				m_Deadline = TimeLimitMs > 0 ? start + TimeLimitMs * Stopwatch.Frequency / 1000 : 0;
			}

			try
			{
				DynValue value = action();
				double elapsedMs = ElapsedMs(start);

				// Serialize first: an unconvertible result must become an error envelope, not half a document.
				string valueJson = value == null ? "null" : m_Json.Serialize(value);

				sb.Append("{\"ok\":true,\"value\":").Append(valueJson);
				AppendOutput(sb, printed);
				sb.Append(",\"timing\":{\"").Append(compileOnly ? "compileMs" : "runMs").Append("\":")
					.Append(elapsedMs.ToString("0.###", CultureInfo.InvariantCulture)).Append("}}");
			}
			catch (Exception ex)
			{
				if (failed != null)
					failed();

				sb.Length = 0;
				AppendError(sb, ex, printed);
			}
			finally
			{
				// The time of this operation is not that of a call that the host makes through Script, and neither is its end.
				if (--m_Depth == 0)
				{
					m_Deadline = 0;
					m_Interruption = null;
				}

				// A StringBuilder keeps its capacity when its length goes back: without a new one, the context
				// would hold the longest output of all its calls for good, next to what its memory limit counts.
				if (printed == 0 && m_Output.Capacity > 4096)
					m_Output = new StringBuilder();
				else
					m_Output.Length = printed;
			}

			return sb.ToString();
		}

		// What the call printed: the text from the given position on.
		void AppendOutput(StringBuilder sb, int from)
		{
			sb.Append(",\"output\":\"").Append(m_Output.ToString(from, m_Output.Length - from)).Append('"');
		}

		void AppendError(StringBuilder sb, Exception ex, int printed)
		{
			string kind;
			string message = ex.Message;
			var position = new ScriptPosition();
			IReadOnlyList<ScriptStackFrame> frames = null;
			var stack = new List<string>();
			int stackLength = 0;
			int max = Math.Max(MaxText, 4096); // room for the message when the limit itself is the mistake

			var interpreterEx = ex as InterpreterException;
			var hostEx = ex as HostException;

			if (hostEx != null)
			{
				kind = hostEx.Kind;
			}
			else if (interpreterEx != null)
			{
				kind = interpreterEx.Kind.ToString().ToLowerInvariant();
				// Without a text of CheckLimits it was the clock of the Script, which also runs while the host's source compiles.
				message = ex is ScriptInterruptedException ? m_Interruption ?? TimeIsOver() : interpreterEx.DecoratedMessage ?? ex.Message;

				// The text of a message is the script's: error("other.lua:(99,1): ...", 0) has no position.
				position = new ScriptPosition(interpreterEx.ChunkName, interpreterEx.Line, interpreterEx.Column, interpreterEx.EndLine, interpreterEx.EndColumn);
				frames = interpreterEx.ScriptStack;

				if (interpreterEx.CallStack != null)
				{
					var calls = interpreterEx.CallStack;

					// A script chooses how long the names of its functions and chunks are.
					for (int i = 0; i < calls.Count && stackLength <= max; i++)
					{
						// Endless recursion has 131,072 frames, of which the exception keeps 200. The first and the last 50 tell where it began and what it repeats.
						if (i == 50 && calls.Count > 100)
						{
							stack.Add("...");
							i = calls.Count - 50;
						}

						stack.Add((calls[i].Name ?? "?") + " " + (calls[i].Location != null ? calls[i].Location.FormatLocation(m_Script) : "[clr]"));
						stackLength += stack[stack.Count - 1].Length;
					}
				}
			}
			else
			{
				// Trusted host code threw (for example a CLR callback). Report it instead of crashing the host.
				kind = "host";
				message = ex.GetType().FullName + ": " + ex.Message;
				frames = ex.Data[InterpreterException.ScriptStackKey] as IReadOnlyList<ScriptStackFrame>;
				ScriptStackFrame at = frames == null ? null : frames.FirstOrDefault(f => f.ChunkName != null);

				if (at != null)
					position = new ScriptPosition(at);
			}

			sb.Append("{\"ok\":false,\"error\":{\"kind\":");
			LuaJson.WriteString(kind, sb);
			sb.Append(",\"message\":");
			LuaJson.WriteString(message, sb, max);
			sb.Append(',');
			position.Write(sb, max);
			sb.Append(",\"variable\":");

			if (interpreterEx != null && interpreterEx.VariableKind != null)
			{
				sb.Append("{\"kind\":");
				LuaJson.WriteString(interpreterEx.VariableKind, sb);
				sb.Append(",\"name\":");
				WriteText(interpreterEx.VariableName, sb, max);
				sb.Append('}');
			}
			else
			{
				sb.Append("null");
			}

			sb.Append(",\"stack\":[");

			for (int i = 0; i < stack.Count; i++)
			{
				if (i > 0) sb.Append(',');
				LuaJson.WriteString(stack[i], sb, max);
			}

			sb.Append("],\"frames\":[");
			AppendFrames(sb, frames, max);
			sb.Append("]}");
			AppendOutput(sb, printed);
			sb.Append('}');
		}

		// The same calls as data: the first and the last 50, as in "stack".
		static void AppendFrames(StringBuilder sb, IReadOnlyList<ScriptStackFrame> frames, int max)
		{
			int start = sb.Length;

			for (int i = 0; frames != null && i < frames.Count && sb.Length - start <= max; i++)
			{
				if (i > 0) sb.Append(',');

				if (i == 50 && frames.Count > 100)
				{
					int omitted = 0;

					for (; i < frames.Count - 50; i++)
						omitted += Math.Max(frames[i].Omitted, 1);

					WriteOmitted(omitted, sb);
					sb.Append(',');
				}

				// In the middle of a long stack of which most is the library's.
				if (frames[i].Omitted > 0)
				{
					WriteOmitted(frames[i].Omitted, sb);
					continue;
				}

				sb.Append("{\"function\":");
				WriteText(frames[i].FunctionName, sb, max);
				sb.Append(',');
				new ScriptPosition(frames[i]).Write(sb, max);
				sb.Append('}');
			}
		}

		static void WriteOmitted(int count, StringBuilder sb)
		{
			sb.Append("{\"omitted\":").Append(count.ToString(CultureInfo.InvariantCulture)).Append('}');
		}

		static void WriteText(string text, StringBuilder sb, int max)
		{
			if (text != null)
				LuaJson.WriteString(text, sb, max);
			else
				sb.Append("null");
		}

		// A place in a script as the members of an error or a frame: null for what is not known.
		readonly struct ScriptPosition
		{
			readonly string m_Chunk;
			readonly int m_Line, m_Column, m_EndLine, m_EndColumn;

			public ScriptPosition(string chunk, int line, int column, int endLine, int endColumn)
			{
				m_Chunk = chunk;
				m_Line = line;
				m_Column = column;
				m_EndLine = endLine;
				m_EndColumn = endColumn;
			}

			public ScriptPosition(ScriptStackFrame frame)
				: this(frame.ChunkName, frame.Line, frame.Column, frame.EndLine, frame.EndColumn)
			{
			}

			public void Write(StringBuilder sb, int max)
			{
				sb.Append("\"chunk\":");
				WriteText(m_Chunk, sb, max);
				Write(sb, "line", m_Line);
				Write(sb, "column", m_Column);
				Write(sb, "endLine", m_EndLine);
				Write(sb, "endColumn", m_EndColumn);
			}

			static void Write(StringBuilder sb, string name, int value)
			{
				sb.Append(",\"").Append(name).Append("\":").Append(value > 0 ? value.ToString(CultureInfo.InvariantCulture) : "null");
			}
		}

		static double ElapsedMs(long start)
		{
			return (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
		}
	}
}
