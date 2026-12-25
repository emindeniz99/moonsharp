using System;
using System.IO;
using MoonSharp.Interpreter.Loaders;

namespace MoonSharp.Interpreter
{
	/// <summary>
	/// This class contains options to customize behaviour of Script objects.
	/// </summary>
	public class ScriptOptions
	{
		internal ScriptOptions()
		{
		}

		internal ScriptOptions(ScriptOptions defaults)
		{
			this.DebugInput = defaults.DebugInput;
			this.DebugPrint = defaults.DebugPrint;
			this.WarningHandler = defaults.WarningHandler;

			this.UseLuaErrorLocations = defaults.UseLuaErrorLocations;
			this.ColonOperatorClrCallbackBehaviour = defaults.ColonOperatorClrCallbackBehaviour;
			this.Stdin = defaults.Stdin;
			this.Stdout = defaults.Stdout;
			this.Stderr = defaults.Stderr;
			this.TailCallOptimizationThreshold = defaults.TailCallOptimizationThreshold;

			this.ScriptLoader = defaults.ScriptLoader;

			this.CheckThreadAccess = defaults.CheckThreadAccess;
			this.m_ExactInt64Interop = defaults.m_ExactInt64Interop;
			this.InterruptHandler = defaults.InterruptHandler;
			this.BinaryChunks = defaults.BinaryChunks;
			this.ScriptCache = defaults.ScriptCache;
			this.LuauFeatures = defaults.LuauFeatures;
			this.HotReload = defaults.HotReload;
			this.m_LanguageVersion = defaults.m_LanguageVersion;
		}

		LuaVersion m_LanguageVersion = LuaVersion.Lua55;
		internal bool VersionFixed;

		/// <summary>
		/// Gets or sets the version of the Lua language. A script takes it when it is created, from
		/// <see cref="Script.DefaultOptions"/> or from its constructor, and keeps it: its libraries, its
		/// compiled chunks and its values follow that version, so setting another one on the options of an
		/// existing script throws <see cref="InvalidOperationException"/>. Defaults to
		/// <see cref="LuaVersion.Lua55"/>; a host whose scripts were written for Lua 5.2 sets
		/// <c>Script.DefaultOptions.LanguageVersion = LuaVersion.Lua52</c> once, before it creates a script.
		/// </summary>
		public LuaVersion LanguageVersion
		{
			get { return m_LanguageVersion; }
			set
			{
				if (value != LuaVersion.Lua52 && value != LuaVersion.Lua55)
					throw new ArgumentOutOfRangeException("value");

				if (VersionFixed && value != m_LanguageVersion)
					throw new InvalidOperationException("A script keeps the version of Lua it was created with. Create it with new Script(LuaVersion.Lua52), or set Script.DefaultOptions.LanguageVersion before the first script is created.");

				m_LanguageVersion = value;
			}
		}

		/// <summary>
		/// Always true: every script runs as register code. False chose the stack engine, which is gone, and throws
		/// <see cref="NotSupportedException"/>. The property goes in a later version.
		/// </summary>
		[Obsolete("Every script runs as register code. Take the line out.")]
		public bool RegisterVm
		{
			get { return true; }
			set
			{
				if (!value)
					throw new NotSupportedException("ScriptOptions.RegisterVm = false: the stack engine is gone, and every script runs as register code. Take the line out.");
			}
		}

		/// <summary>
		/// Gets or sets the current script-loader.
		/// </summary>
		public IScriptLoader ScriptLoader { get; set; }

		/// <summary>
		/// Gets or sets the debug print handler
		/// </summary>
		public Action<string> DebugPrint { get; set; }

		/// <summary>
		/// Gets or sets what receives the warnings of <c>warn</c> in a Lua 5.5 script, each as one line that
		/// starts with "Lua warning: ". Null, the default, sends them to <see cref="DebugPrint"/>. Warnings are
		/// off until the script calls <c>warn("@on")</c>.
		/// </summary>
		public Action<string> WarningHandler { get; set; }

		/// <summary>
		/// Gets or sets the debug input handler (takes a prompt as an input, for interactive interpreters, like debug.debug).
		/// </summary>
		public Func<string, string> DebugInput { get; set; }

		/// <summary>
		/// Gets or sets a value indicating whether error messages will use Lua error locations instead of MoonSharp 
		/// improved ones. Use this for compatibility with legacy Lua code which parses error messages.
		/// With it, <c>main.lua:(3,5-9): message</c> reads <c>main.lua:3: message</c>, a chunk name loses the '=' or
		/// '@' it starts with, and load names a chunk without a name <c>[string "its first line"]</c>. Set it before
		/// loading code: the line of an operator, call or index in a statement over several lines is recorded
		/// when the statement is compiled.
		/// </summary>
		public bool UseLuaErrorLocations { get; set; }

		/// <summary>
		/// Gets or sets a value which dictates the behaviour of the colon (':') operator in callbacks to CLR code.
		/// </summary>
		public ColonOperatorBehaviour ColonOperatorClrCallbackBehaviour { get; set; }

		/// <summary>
		/// Gets or sets the stream used as stdin. If null, a default stream is used.
		/// </summary>
		public Stream Stdin { get; set; }

		/// <summary>
		/// Gets or sets the stream used as stdout. If null, a default stream is used.
		/// </summary>
		public Stream Stdout { get; set; }

		/// <summary>
		/// Gets or sets the stream used as stderr. If null, a default stream is used.
		/// </summary>
		public Stream Stderr { get; set; }

		/// <summary>
		/// Gets or sets the stack depth threshold at which MoonSharp starts doing
		/// tail call optimizations.
		/// TCOs can provide the little benefit of avoiding stack overflows in corner case
		/// scenarios, at the expense of losing debug information and error stack traces 
		/// in all other, more common scenarios. MoonSharp choice is to start performing
		/// TCOs only after a certain threshold of stack usage is reached - by default
		/// half the current stack depth (128K entries), thus 64K entries, on either
		/// the internal stacks.
		/// Set this to int.MaxValue to disable TCOs entirely, or to 0 to always have
		/// TCOs enabled.
		/// </summary>
		public int TailCallOptimizationThreshold { get; set; }

		/// <summary>
		/// Gets or sets a value indicating whether the thread check is enabled.
		/// A "lazy" thread check is performed everytime execution is entered to ensure that no two threads
		/// calls MoonSharp execution concurrently. However 1) the check is performed best effort (thus, it might
		/// not detect all issues) and 2) it might trigger in very odd legal situations (like, switching threads 
		/// inside a CLR-callback without actually having concurrency.
		/// 
		/// Disable this option if the thread check is giving problems in your scenario, but please check that
		/// you are not calling MoonSharp execution concurrently as it is not supported.
		/// </summary>
		public bool CheckThreadAccess { get; set; }

		/// <summary>
		/// Gets or sets a value indicating whether CLR <c>long</c> and <c>ulong</c> values reach scripts
		/// as exact <c>int64</c> and <c>uint64</c> userdata (see <see cref="LuaInt64"/>) instead of
		/// numbers, which round above 2^53-1. It applies to every CLR-to-Lua conversion done for this
		/// script: method results and out parameters, properties, fields, arguments of Script.Call and
		/// values stored through Table indexers. Defaults to false, which keeps the number behaviour.
		/// Passing int64 and uint64 values to CLR parameters works either way.
		/// A Lua 5.5 script has integers of its own, so there the option has no effect and is always false.
		/// </summary>
		public bool ExactInt64Interop
		{
			get { return m_ExactInt64Interop && m_LanguageVersion != LuaVersion.Lua55; }
			set { m_ExactInt64Interop = value; }
		}

		bool m_ExactInt64Interop;

		/// <summary>
		/// Gets or sets a handler the VM calls every 10,000 instructions with the number of instructions
		/// run since the host's outermost call into this script began (a call, a callback's call or a
		/// coroutine resume from the host). Return true to stop the script: the VM throws
		/// <see cref="ScriptInterruptedException"/>, which pcall cannot catch, and the script stays usable
		/// for later calls. A C# function that catches the exception does not end the stop: it is thrown again until the
		/// host's outermost call has returned. The count is the same on every platform, so <c>n =&gt; n &gt;= limit</c> is a
		/// deterministic budget; a handler can also check a deadline or a CancellationToken.
		/// Promised for later versions is that the handler is called and that true stops the script, not the number: a newer
		/// version can run the same script in fewer or more instructions, so leave room in a budget.
		/// Long library loops (pattern matching, string.rep, table.concat, table.sort) also call it every
		/// 10,000 steps, with the count unchanged: their steps are not instructions. A handler that stops by
		/// the count alone therefore does not bound one library call that works for long, such as
		/// <c>s:find(('a*'):rep(20) .. 'b')</c>: stop by time as well.
		/// When C# functions that the script calls take long, it is called after 10 ms in them, with the count of the last
		/// time again.
		/// </summary>
		public Func<long, bool> InterruptHandler { get; set; }

		/// <summary>
		/// Gets or sets which dumps the functions of a script (load, loadfile, dofile, require and their variants)
		/// and the host load. A script gets the error of load's mode argument for a refused one, "attempt to load a binary chunk
		/// (mode is 't')". So does the host for a dump as text that it gives to
		/// <see cref="Script.LoadString(string, Table, string)"/> or <see cref="Script.DoString(string, Table, string)"/>
		/// while the value is not <see cref="BinaryChunks.Allowed"/>: such a text can be a player's. The host's own
		/// calls of <see cref="Script.LoadStream(Stream, Table, string)"/>, <see cref="Script.LoadFile(string, Table, string)"/>
		/// and what uses them (DoStream, DoFile, RequireModule, CheckStream) take every dump, but none while the value is
		/// <see cref="BinaryChunks.Refused"/>. The default is <see cref="BinaryChunks.FromScriptLoader"/>.
		/// </summary>
		public BinaryChunks BinaryChunks { get; set; }

		/// <summary>
		/// Gets or sets where the bytecode of scripts is kept that the host or the script loader gives as text, so that the next start
		/// of the program does not compile them again. Null, the default: nowhere. Not used while <see cref="BinaryChunks"/> is
		/// <see cref="BinaryChunks.Refused"/>, while a debugger is attached, for files that can be reloaded
		/// (<see cref="HotReload"/>), and for what a script gives to load.
		/// </summary>
		public ScriptCache ScriptCache { get; set; }

		/// <summary>
		/// Gets or sets whether a file that is loaded from now on can get another text while the script lives
		/// (<see cref="Script.Reload(string)"/>): a designer changes a number, and the game goes on with it. False by default.
		/// It is for the editor and development builds: each function and coroutine that the script makes is then written down, and the
		/// local variables at the top of a file take a little longer. A player of Unity that is no development build does not have this
		/// feature, unless MOONSHARP_HOT_RELOAD is defined.
		/// It covers what the script loader gives and texts with a name (DoString with its codeFriendlyName), and no bytecode.
		/// </summary>
		public bool HotReload { get; set; }

		/// <summary>
		/// Gets or sets the parts of Luau's syntax that code can use, <see cref="MoonSharp.Interpreter.LuauFeatures.None"/>
		/// by default. It is read when code is loaded, also by load and require of a script; code that is loaded already
		/// does not change.
		/// </summary>
		public LuauFeatures LuauFeatures { get; set; }

	}
}
