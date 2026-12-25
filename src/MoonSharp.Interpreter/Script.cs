using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using MoonSharp.Interpreter.CoreLib;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Diagnostics;
using MoonSharp.Interpreter.Execution.VM;
using MoonSharp.Interpreter.Interop;
using MoonSharp.Interpreter.Interop.Converters;
using MoonSharp.Interpreter.IO;
using MoonSharp.Interpreter.Loaders;
using MoonSharp.Interpreter.Platforms;
using MoonSharp.Interpreter.Tree.Expressions;
using MoonSharp.Interpreter.DataStructs;
using MoonSharp.Interpreter.Tree.Fast_Interface;

namespace MoonSharp.Interpreter
{
	/// <summary>
	/// This class implements a MoonSharp scripting session. Multiple Script objects can coexist in the same program but cannot share
	/// data among themselves unless some mechanism is put in place.
	/// </summary>
	public class Script : IScriptPrivateResource
	{
		/// <summary>
		/// The version of the MoonSharp engine. Not a constant: the compiler would copy it into the DLL that asks.
		/// </summary>
		public static readonly string VERSION = "3.0.0.0";

		/// <summary>
		/// The version of Lua that a script runs when nobody chose one (<see cref="ScriptOptions.LanguageVersion"/>).
		/// What a given script runs is in its <see cref="Options"/>, and for the script itself in
		/// <c>_MOONSHARP.luacompat</c>.
		/// </summary>
		public static readonly string LUA_VERSION = "5.5";

		Processor m_MainProcessor = null;
		readonly GrowingArray<SourceCode> m_Sources = new GrowingArray<SourceCode>();
		Table m_GlobalTable;
		IDebugger m_Debugger;
		// The texts that were held for one wait for LetGoOfTexts.
		volatile bool m_DebuggerLeft;
		Table[] m_TypeMetatables = new Table[(int)LuaTypeExtensions.MaxMetaTypes];
		long m_MemoryLimit;
		int m_TimeLimitMs;
		// What the host asked for, for the text of an error (WhyWithout).
		readonly CoreModules m_Modules;
		const CoreModules ModulesOfEveryPlatform = CoreModules.Preset_Default & ~(CoreModules.IO | CoreModules.OS_System);
		// The bytes the script may allocate before CheckMemory measures what it holds.
		internal long MemoryLeft = long.MaxValue;
		// The last long strings charged since the last measurement (ChargeString). Weak: the script may be done with them.
		const int REMEMBERED_LENGTH = 1024;
		WeakReference<string>[] m_Charged;
		int m_ChargedCount;
		// The texts that m_Sources holds, and an entry for each chunk ever loaded.
		long m_SourceBytes;

		// What the syntax trees of the running loads hold, and the code they make: the interrupt handler can load inside a
		// load.
		long m_LoadBytes;
		readonly GrowingArray<ByteCode> m_Loading = new GrowingArray<ByteCode>();
		int m_SeenByMeter;
		// With a memory limit: the tables json.parse is filling, which nothing refers to yet.
		internal List<Table> Unfinished;
		// Where the VM last found "__index" in the string metatable: a hint, checked on every use.
		internal int StringIndexEntry;

		// Of the string library: the patterns it used last, and the match state when no match runs (LuaPatterns).
		internal CoreLib.StringLib.LuaPatternCode[] Patterns;
		internal CoreLib.StringLib.LuaPatterns FreePatternState;
		// The builder of concat, rep and char when none of them runs (LongText.Rent).
		internal System.Text.StringBuilder FreeBuilder;
		// What a pattern takes that is being taken apart.
		internal long PatternBytes;
		// The numbers of the objects that the script shows (RefIdObject): the last one given, and which script counted.
		internal int LastObjectNumber;
		internal readonly int Number = System.Threading.Interlocked.Increment(ref s_Scripts);
		static int s_Scripts;
		// The numbers here of objects that have one from elsewhere.
		ConditionalWeakTable<RefIdObject, object> m_SharedNumbers;

		internal int NumberOfShared(RefIdObject o)
		{
			m_SharedNumbers = m_SharedNumbers ?? new ConditionalWeakTable<RefIdObject, object>();
			return (int)m_SharedNumbers.GetValue(o, shared => ++LastObjectNumber);
		}

		// Whether the script runs Lua 5.5 (ScriptOptions.LanguageVersion): numbers have the integer subtype.
		internal readonly bool Lua55;

		// The same for a number that C# gives. Without a script it stays the integer it is: a table without a script and what
		// it holds are converted when they enter a Lua 5.2 script (Table.EnterScript).
		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
		internal static bool HasIntegers(Script script)
		{
			return script == null || script.Lua55;
		}

		// Whether a number with a fraction is refused for an integral type of C#. A value without a script follows the default.
		internal static bool RefusesFractions(Script script)
		{
			return script != null ? script.Lua55 : DefaultOptions.LanguageVersion == LuaVersion.Lua55;
		}

		/// <summary>
		/// Initializes the <see cref="Script"/> class.
		/// </summary>
		static Script()
		{
			GlobalOptions = new ScriptGlobalOptions();

			DefaultOptions = new ScriptOptions()
			{
				BinaryChunks = BinaryChunks.FromScriptLoader,
				DebugPrint = s => { Script.GlobalOptions.Platform.DefaultPrint(s); },
				DebugInput = s => { return Script.GlobalOptions.Platform.DefaultInput(s); },
				CheckThreadAccess = true,
				ScriptLoader = PlatformAutoDetector.GetDefaultScriptLoader(),
				TailCallOptimizationThreshold = 65536
			};
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Script"/> class with the modules of
		/// <see cref="CoreModules.Preset_Default"/> but for IO and OS_System: no files, no processes and no environment
		/// variables, on .NET as in Unity. A script that needs them gets <c>new Script(CoreModules.Preset_Default)</c>. This
		/// is no sandbox: require and dofile read Lua files, and nothing is limited (<see cref="CreateSandboxed"/>).
		/// </summary>
		public Script()
			: this(ModulesOfEveryPlatform)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Script"/> class.
		/// </summary>
		/// <param name="coreModules">The core modules to be pre-registered in the default global table.</param>
		public Script(CoreModules coreModules)
			: this(coreModules, DefaultOptions.LanguageVersion)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Script"/> class that runs the given version of Lua, with
		/// the modules of <see cref="Script()"/>.
		/// </summary>
		/// <param name="languageVersion">The version of the language (see <see cref="ScriptOptions.LanguageVersion"/>).</param>
		public Script(LuaVersion languageVersion)
			: this(ModulesOfEveryPlatform, languageVersion)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Script"/> class that runs the given version of Lua.
		/// </summary>
		/// <param name="coreModules">The core modules to be pre-registered in the default global table.</param>
		/// <param name="languageVersion">The version of the language (see <see cref="ScriptOptions.LanguageVersion"/>).</param>
		public Script(CoreModules coreModules, LuaVersion languageVersion)
		{
			if (languageVersion != LuaVersion.Lua52 && languageVersion != LuaVersion.Lua55)
				throw new ArgumentOutOfRangeException("languageVersion");

			Options = new ScriptOptions(DefaultOptions);
			Options.LanguageVersion = languageVersion;
			Options.VersionFixed = true;
			Lua55 = languageVersion == LuaVersion.Lua55;
			m_Modules = coreModules;
			PerformanceStats = new PerformanceStatistics();
			Registry = new Table(this);

			CompiledNames = new Tree.NameTable(this);
			m_MainProcessor = new Processor(this, m_GlobalTable);
			m_GlobalTable = new Table(this).RegisterCoreModules(coreModules);
		}


		/// <summary>
		/// Creates a <see cref="Script"/> for code that you do not trust: a mod, a level from a player, a script from a
		/// server. It has no files, no programs and no bytecode, its libraries are read-only (<see cref="MakeLibrariesReadOnly"/>),
		/// and a call that runs too long or takes too much memory ends with an error. A script then reaches only this
		/// and what you put into <see cref="Globals"/>: a table that you add there stays writable until you set its
		/// <see cref="Table.ReadOnly"/>. docs/safe-scripts.md says what is not protected.
		/// </summary>
		/// <param name="modules">The modules of the script. The default is <see cref="CoreModules.Preset_SoftSandbox"/> without
		/// the module dynamic: all of Lua but load, require, files, programs and debug.
		/// <see cref="CoreModules.Preset_HardSandbox"/> leaves out pcall, metatables, coroutines, the time and json too. With <see cref="CoreModules.LoadMethods"/> set
		/// <see cref="ScriptOptions.ScriptLoader"/> too: until then require, dofile and loadfile find nothing, and neither does
		/// <see cref="DoFile"/>. IO, OS_System and Debug are refused.</param>
		/// <param name="timeLimitMs"><see cref="TimeLimitMs"/>, 0 for none. The default is for loading a script. Set a few
		/// milliseconds before you call a function of it in each frame. A DoString can take up to twice the limit.</param>
		/// <param name="memoryLimit"><see cref="MemoryLimit"/> in bytes, 0 for none.</param>
		/// <param name="languageVersion">The version of Lua, or null for that of <see cref="DefaultOptions"/>.</param>
		public static Script CreateSandboxed(CoreModules modules = CoreModules.Preset_SoftSandbox & ~CoreModules.Dynamic, int timeLimitMs = 100,
			long memoryLimit = 16 * 1024 * 1024, LuaVersion? languageVersion = null)
		{
			const CoreModules unsafeModules = CoreModules.IO | CoreModules.OS_System | CoreModules.Debug;

			if ((modules & unsafeModules) != 0)
				throw new ArgumentException("A sandboxed script cannot have the modules " + (modules & unsafeModules) + ". For a script that you trust use new Script(modules).", "modules");

			if (memoryLimit < 0)
				throw new ArgumentOutOfRangeException("memoryLimit", "a limit is 0 (none) or positive");

			var script = new Script(modules, languageVersion ?? DefaultOptions.LanguageVersion);
			script.Options.BinaryChunks = BinaryChunks.Refused;
			// The one of DefaultOptions reads the files of the machine.
			script.Options.ScriptLoader = new UnityAssetsScriptLoader(new Dictionary<string, string>());
			script.MakeLibrariesReadOnly();
			script.TimeLimitMs = timeLimitMs;
			script.MemoryLimit = memoryLimit;
			return script;
		}

		/// <summary>
		/// Gets or sets the script loader which will be used as the value of the
		/// ScriptLoader property for all newly created scripts.
		/// </summary>
		public static ScriptOptions DefaultOptions { get; private set; }

		/// <summary>
		/// Gets access to the script options.
		/// </summary>
		public ScriptOptions Options { get; private set; }

		/// <summary>
		/// Gets the global options, that is options which cannot be customized per-script.
		/// </summary>
		public static ScriptGlobalOptions GlobalOptions { get; private set; }

		/// <summary>
		/// Gets access to performance statistics.
		/// </summary>
		public PerformanceStatistics PerformanceStats { get; private set; }

		/// <summary>
		/// The identifiers of the code this script compiled, one string per name, so equal field names in
		/// different places of the code are the same string and the VM's field caches compare them by
		/// reference. Created by the first compile.
		/// </summary>
		internal readonly Tree.NameTable CompiledNames;

		// The generator of math.random and math.randomseed. Null without the math module.
		internal CoreLib.Xoshiro256 Random;

		// The exception with which the host is stopping this script, while the C# __close functions of what it
		// leaves run: a call into the script is refused then.
		internal Exception Stopping;

		/// <summary>
		/// The end of the error about a nil value where a script expects <paramref name="module"/>: why it is not there and
		/// what the host can do. Empty when the script was created with it, so that something else took it away.
		/// </summary>
		internal string WhyWithout(CoreModules module)
		{
			string what = module == CoreModules.IO ? "io" : "os";

			if (GlobalOptions.Platform.FilterSupportedCoreModules(module) == 0)
				return ": MoonSharp has no files and no system functions (" + what + ") on this platform";

			return m_Modules.Has(module) ? "" : ": this script was created without " + (module == CoreModules.IO ? "files" : "system functions")
				+ "; the host can give them with new Script(CoreModules.Preset_Default)";
		}

		/// <summary>
		/// Gets the default global table for this script. Unless a different table is intentionally passed (or setfenv has been used)
		/// execution uses this table.
		/// </summary>
		public Table Globals
		{
			get { return m_GlobalTable; }
		}

		/// <summary>
		/// Gets or sets how much memory, in bytes, the values of this script may take: tables, strings, functions,
		/// coroutines, stacks and compiled code. 0, the default, is no limit. A script that needs more gets the error
		/// "not enough memory" where it allocates, as in Lua, which pcall can catch. Memory that the script no longer
		/// refers to does not count: when the script has allocated as much as the limit leaves, MoonSharp measures
		/// what the script can still reach (<see cref="MeasureMemory"/>) and goes on when that fits. So the limit has
		/// a cost that depends on the memory the script holds; a limit of four times that or more keeps it low. A
		/// script close to its limit can go up to a quarter over it between two measurements.
		/// C# objects behind userdata, and values that only C# code refers to, are not counted.
		/// </summary>
		public long MemoryLimit
		{
			get { return m_MemoryLimit; }
			set
			{
				m_MemoryLimit = value;
				MemoryLeft = value > 0 ? 0 : long.MaxValue;
				m_ChargedCount = 0;
			}
		}

		/// <summary>
		/// Gets or sets how many milliseconds one call from the host may run Lua code: a DoString, a Call, a resume of a
		/// coroutine. 0, the default, is no limit. The clock starts when the call begins, and goes on through a callback
		/// that calls the script again. A script that runs longer ends with <see cref="ScriptInterruptedException"/>, which
		/// pcall cannot catch, and the next call has the whole time again. The clock is looked at where
		/// <see cref="ScriptOptions.InterruptHandler"/> is called, which a host can use as well: every 10,000 instructions
		/// or steps of a library function, and after 10 ms in C# functions. A stop holds until the call has returned, also
		/// when a C# function in between catches the exception. A new value holds from the next call on. Compiling a text that the host loads
		/// (DoString, LoadString, LoadFile) comes before its call and has the same time for itself, with the same exception:
		/// a DoString can take up to twice the limit.
		/// </summary>
		public int TimeLimitMs
		{
			get { return m_TimeLimitMs; }
			set
			{
				// A budget that ran out must not mean "no limit".
				if (value < 0)
					throw new ArgumentOutOfRangeException("value", "a limit is 0 (none) or positive");

				m_TimeLimitMs = value;
			}
		}

		/// <summary>
		/// Measures the memory, in bytes, that the script holds now, as <see cref="MemoryLimit"/> counts it. It visits
		/// every table, string and function the script can reach.
		/// </summary>
		public long MeasureMemory()
		{
			return Measure().Bytes;
		}

		// Weak tables that only C# reaches, through a function that it holds, are not found from the globals.
		readonly List<WeakReference> m_WeakTables = new List<WeakReference>();
		int m_NextWeakTable;

		/// <summary>
		/// Whether the code of this script, or a metatable that a table got, has the word __mode.
		/// </summary>
		internal bool HasWeakTables;

		internal void AddWeakTable(Table table)
		{
			Charge(MemoryMeter.WeakTableBytes);
			HasWeakTables = true;

			bool isPlaced = false;

			// Two looks for each new table: it goes into the place of one that is gone, and a second such place goes away. So the
			// list is at most twice as long as what lives in it.
			for (int i = 0; i < 2 && m_WeakTables.Count > 0; i++)
			{
				m_NextWeakTable = (m_NextWeakTable + 1) % m_WeakTables.Count;
				WeakReference place = m_WeakTables[m_NextWeakTable];

				if (place.IsAlive)
					continue;

				if (!isPlaced)
				{
					place.Target = table;
					isPlaced = true;
				}
				else
				{
					int last = m_WeakTables.Count - 1;
					m_WeakTables[m_NextWeakTable] = m_WeakTables[last];
					m_WeakTables.RemoveAt(last);
				}
			}

			if (!isPlaced)
				m_WeakTables.Add(new WeakReference(table));
		}

		/// <summary>
		/// Removes the entries of weak tables (a metatable with <c>__mode</c>) whose key or value nothing else holds, neither a script nor
		/// C#. A weak table keeps them until this call or until a script calls <c>collectgarbage()</c>. When there is an entry to decide
		/// about, this is a full garbage collection of the whole process that blocks the thread, and 2 microseconds or so for each such
		/// entry: call it where a pause does not show, at a change of level or in a menu.
		/// </summary>
		/// <returns>How many entries went.</returns>
		public int CollectWeakTablesBlocking()
		{
			return Math.Max(CollectWeakTables(), 0);
		}

		/// <summary>
		/// The same, or -1 when there was no entry to decide about, and so no collection.
		/// </summary>
		internal int CollectWeakTables()
		{
			bool entered = m_MainProcessor.EnterLoad(); // no other thread may see the tables without the entries in question

			try
			{
				int gone = WeakEntries.Collect(this, m_WeakTables);
				m_WeakTables.RemoveAll(t => !t.IsAlive);
				return gone;
			}
			finally
			{
				m_MainProcessor.LeaveLoad(entered);
			}
		}

		// Kept for the next load, with the room of its lists.
		internal Tree.RegisterCompiler RegisterCompiler;

		// No function of any chunk has more registers, also of those that are gone (Processor.ClearRegisters).
		internal int LargestFrame;

		internal void AllowRegisters()
		{
			m_MainProcessor.AllowRegisters();
		}

		MemoryMeter Measure()
		{
			MemoryMeter meter = NewMeter();
			meter.Run();
			meter.Bytes += CompiledNames.Keep(meter.Chunks, m_Loading, meter);
			meter.Run();
			m_SeenByMeter = meter.Seen;
			return meter;
		}

		// With all that the script can reach from, not yet followed.
		internal MemoryMeter NewMeter()
		{
			LetGoOfTexts();
			m_MainProcessor.ForgetLastChunk();
			MemoryMeter meter = new MemoryMeter(m_SeenByMeter);
			Patterns = null; // made anew when they are used again, and counted then
			meter.Bytes = m_SourceBytes + m_LoadBytes + PatternBytes;

			// Nothing refers to the code that a load makes.
			for (int k = 0; k < m_Loading.Count; k++)
			{
				ByteCode chunk = m_Loading[k];
				meter.Bytes += chunk.CountedBytes;

				foreach (string s in chunk.LongStrings)
					meter.Add(s);
			}

			meter.Add(m_GlobalTable);
			meter.Add(Registry);

			foreach (Table metatable in m_TypeMetatables)
				meter.Add(metatable);

			if (Unfinished != null)
				foreach (Table table in Unfinished)
					meter.Add(table);

			if (m_Debugger != null)
				for (int k = 0; k < m_Sources.Count; k++)
					if (m_Sources[k].HoldsText)
						meter.Add(m_Sources[k].TextOrNull.Chunk);

			m_MainProcessor.Measure(meter);
			return meter;
		}

		// The characters of a text and a number that ".." joins, until they are a string.
		char[] m_JoinBuffer;

		internal char[] JoinBuffer()
		{
			return m_JoinBuffer ?? (m_JoinBuffer = new char[NumberFormatting.JoinBuffer]);
		}

		/// <summary>
		/// Counts <paramref name="bytes"/> bytes that the script is about to allocate, or raises "not enough memory".
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		internal void Charge(long bytes)
		{
			if (bytes > MemoryLeft)
				CheckMemory(bytes);

			MemoryLeft -= bytes;
		}

		/// <summary>
		/// <see cref="Charge"/> for a string that a function gave. One that the script holds already costs nothing. Only
		/// a measurement knows, so it uses up the room until the next one. A long one that C# code gives again and again
		/// uses it up once.
		/// </summary>
		internal void ChargeString(string s)
		{
			bool remember = s.Length >= REMEMBERED_LENGTH && m_MemoryLimit != 0;

			if (remember && IsCharged(s))
				return;

			long bytes = MemoryMeter.StringBytes(s.Length);

			if (bytes > MemoryLeft)
				CheckMemory(bytes, s);

			MemoryLeft -= bytes;

			if (remember)
				Remember(s);
		}

		bool IsCharged(string s)
		{
			for (int i = Math.Min(m_ChargedCount, 4) - 1; i >= 0; i--)
				if (m_Charged[i].TryGetTarget(out string charged) && ReferenceEquals(charged, s))
					return true;

			return false;
		}

		void Remember(string s)
		{
			if (m_Charged == null)
				m_Charged = new[] { new WeakReference<string>(null), new WeakReference<string>(null), new WeakReference<string>(null), new WeakReference<string>(null) };

			// The oldest goes. The count passes 4 and stays small enough not to overflow.
			m_Charged[m_ChargedCount & 3].SetTarget(s);
			m_ChargedCount = m_ChargedCount == 7 ? 4 : m_ChargedCount + 1;
		}

		/// <summary>
		/// <see cref="Charge"/> for a value that C# code gives to the script: a string, a function or a userdata. A table
		/// has counted itself.
		/// </summary>
		internal void ChargeValue(ref LuaValue value)
		{
			if (value.Type == DataType.String && value.Object != null)
				ChargeString((string)value.Object);
			else if (value.Type == DataType.ClrFunction || value.Type == DataType.UserData)
				Charge(MemoryMeter.ObjectBytes(value.Type, value.Object));
		}

		/// <summary>
		/// The value of an error that pcall catches: when its text does not fit in the memory limit, "not enough memory".
		/// </summary>
		internal DynValue ChargeErrorValue(DynValue value)
		{
			if (m_MemoryLimit == 0 || value.Type != DataType.String)
				return value;

			try
			{
				ChargeString(value.String);
				return value;
			}
			catch (ScriptRuntimeException ex)
			{
				return ex.ErrorValue;
			}
		}

		/// <summary>
		/// <see cref="Charge"/> for a buffer that a library function fills: checks that its size fits, each time it
		/// grew, and leaves the count to the string made from it.
		/// </summary>
		internal void CheckBuffer(int length)
		{
			if (MemoryMeter.StringBytes(length) > MemoryLeft)
				CheckMemory(MemoryMeter.StringBytes(length));
		}

		/// <summary>
		/// Reports <paramref name="steps"/> places that one operation on a table looked at, so that the interrupt
		/// handler can stop a script that makes a table do that again and again.
		/// </summary>
		internal void TableWork(int steps)
		{
			m_MainProcessor.WorkInCall(steps);
		}

		void CheckMemory(long bytes, string given = null)
		{
			MemoryMeter meter = Measure();
			m_ChargedCount = 0;

			if (given != null && meter.Has(given))
				bytes = 0;

			long left = m_MemoryLimit - meter.Bytes;

			// The room a script close to its limit gets anyway, so that it is not measured on every allocation.
			MemoryLeft = bytes > left ? Math.Max(left, 0) : Math.Max(left, m_MemoryLimit / 4);

			// A script that catches the error in a loop is measured every time, so the time counts.
			m_MainProcessor.CountMeasurement(meter.Steps);

			if (bytes > left)
			{
				PatternBytes = 0;
				throw ScriptRuntimeException.NotEnoughMemory();
			}
		}

		/// <summary>
		/// Loads a string containing a Lua/MoonSharp function.
		/// </summary>
		/// <param name="code">The code.</param>
		/// <param name="globalTable">The global table to bind to this chunk.</param>
		/// <param name="funcFriendlyName">Name of the function used to report errors, etc.</param>
		/// <returns>
		/// A DynValue containing a function which will execute the loaded code.
		/// </returns>
		public DynValue LoadFunction(string code, Table globalTable = null, string funcFriendlyName = null)
		{
			this.CheckScriptOwnership(globalTable);

			return CompileFunctionSource(AddFunctionSource(code, funcFriendlyName), globalTable);
		}

		/// <summary>
		/// Registers the source of a function as LoadFunction does, without compiling it yet, so that the
		/// numbering of later chunks does not depend on when it is compiled.
		/// </summary>
		internal SourceCode AddFunctionSource(string code, string funcFriendlyName)
		{
			string chunkName = string.Format("libfunc_{0}", funcFriendlyName ?? m_Sources.Count.ToString());

			return AddSource(chunkName, code);
		}

		SourceCode AddSource(string name, string code)
		{
			// Every load comes through here before it changes anything.
			bool entered = m_MainProcessor.EnterLoad();

			try
			{
				return AddSourceEntered(name, code);
			}
			finally
			{
				m_MainProcessor.LeaveLoad(entered);
			}
		}

		SourceCode AddSourceEntered(string name, string code)
		{
			// The entry stays for good, the text goes with the chunk. The lines are counted when they are made.
			// The name is also in the two instructions around the code.
			long entry = MemoryMeter.SourceBytes + MemoryMeter.StringBytes(name.Length);
			long text = MemoryMeter.StringBytes(code.Length) + 2 * MemoryMeter.StringBytes(name.Length);

			// Before the source takes its number: this can call the interrupt handler, which can load a chunk.
			Charge(entry + text);

			SourceCode source = new SourceCode(name, code, m_Sources.Count, this);
			m_Sources.Add(source);
			source.TextOrNull.ChargedBytes += text;
			m_SourceBytes += entry + (source.HoldsText ? text : 0);
			return source;
		}

		/// <summary>
		/// Counts <paramref name="bytes"/> bytes that <paramref name="text"/>, the text of <paramref name="source"/>, is
		/// about to hold, or raises "not enough memory".
		/// </summary>
		void ChargeSource(SourceCode source, SourceText text, long bytes)
		{
			Charge(bytes);
			text.ChargedBytes += bytes;

			if (source.HoldsText)
				m_SourceBytes += bytes;
		}

		/// <summary>
		/// <see cref="ChargeSource"/> for the lines of a source. A debugger that asks for them on its own thread while a
		/// script runs is not counted: a measurement there would read tables that the script changes.
		/// </summary>
		internal void ChargeLines(SourceCode source, SourceText text, long bytes)
		{
			if (!m_MainProcessor.IsAnotherThreadInside)
				ChargeSource(source, text, bytes);
		}

		/// <summary>
		/// Makes <paramref name="source"/> hold its text, or leave that to its chunk (<see cref="SourceCode.HoldText"/>).
		/// </summary>
		void HoldText(SourceCode source, bool hold)
		{
			SourceText text = source.TextOrNull;
			bool held = source.HoldsText;
			source.HoldText(hold);

			if (source.HoldsText != held)
				m_SourceBytes += hold ? text.ChargedBytes : -text.ChargedBytes;
		}

		/// <summary>
		/// Leaves the texts to their chunks after a debugger was detached. That can happen on another thread, so it is done
		/// at the next load or measurement.
		/// </summary>
		void LetGoOfTexts()
		{
			if (!m_DebuggerLeft)
				return;

			m_DebuggerLeft = false;

			for (int k = 0; k < m_Sources.Count; k++)
				HoldText(m_Sources[k], false);
		}

		/// <summary>
		/// Forgets the source of a load that failed, with what it was charged: a script can fail to load as many chunks
		/// as it likes. The next chunk takes its number, unless the interrupt handler loaded one meanwhile.
		/// </summary>
		void DropSource(SourceCode source, SourceText text)
		{
			long bytes = text.ChargedBytes;

			if (m_Sources[m_Sources.Count - 1] == source)
			{
				m_Sources.RemoveLast();
				bytes += MemoryMeter.SourceBytes + MemoryMeter.StringBytes(source.Name.Length);
			}

			source.DropText();
			m_SourceBytes -= bytes;
			MemoryLeft += bytes;
		}

		/// <summary>
		/// Counts what a load has read since the last time: <paramref name="tokens"/> tokens, which hold their syntax tree
		/// until the load ends, with <paramref name="textLength"/> characters. <paramref name="work"/> goes to the interrupt
		/// handler, as instructions.
		/// </summary>
		internal void ChargeLoad(long bytes)
		{
			Charge(bytes);
			m_LoadBytes += bytes;
		}

		internal void CountTokens(int tokens, long textLength, int work)
		{
			long bytes = (long)MemoryMeter.TokenBytes * tokens + 2 * textLength;
			Charge(bytes);
			m_LoadBytes += bytes;
			m_MainProcessor.CountLoadWork(work);
		}

		/// <summary>
		/// Counts the instructions that a load has added to <paramref name="chunk"/> since the last time.
		/// </summary>
		internal void CountCode(ByteCode chunk)
		{
			long bytes = chunk.Bytes - chunk.CountedBytes;
			int added = chunk.Count - chunk.CountedInstructions;
			Charge(bytes);
			chunk.CountedBytes += bytes;
			chunk.CountedInstructions += added;
			m_MainProcessor.CountLoadWork(added);
		}

		/// <summary>
		/// What <see cref="Measure"/> does with the names, without looking for the chunks that the script can reach: it
		/// takes those that the collector has not freed.
		/// </summary>
		void DropUnusedNames()
		{
			var chunks = new List<ByteCode>();

			for (int k = 0; k < m_Sources.Count; k++)
			{
				SourceText text = m_Sources[k].TextOrNull;

				if (text != null && text.Chunk != null)
					chunks.Add(text.Chunk);
			}

			CompiledNames.Keep(chunks, m_Loading);
		}

		/// <summary>
		/// Loads the chunk of <paramref name="source"/>: <paramref name="load"/> fills the code it is given and returns
		/// the function. A load that fails, or only checks, leaves nothing.
		/// </summary>
		DynValue Load(SourceCode source, Func<ByteCode, DynValue> load, bool checkOnly = false)
		{
			bool entered = m_MainProcessor.EnterLoad();

			try
			{
				return LoadEntered(source, load, checkOnly);
			}
			finally
			{
				m_MainProcessor.LeaveLoad(entered);
			}
		}

		DynValue LoadEntered(SourceCode source, Func<ByteCode, DynValue> load, bool checkOnly)
		{
			LetGoOfTexts();
			m_MainProcessor.ForgetLastChunk();

			if (CompiledNames.IsFull)
				DropUnusedNames();

			SourceText text = source.TextOrNull; // there is one, because there is no chunk yet

			ByteCode chunk = new ByteCode(this);
			DynValue function = null;
			m_Loading.Add(chunk);
			List<string> namesBefore = CompiledNames.Use(chunk.Names);
			try
			{
				function = load(chunk);

				if (checkOnly)
					function = null;
			}
			finally
			{
				m_Loading.RemoveLast();
				CompiledNames.Use(namesBefore);

				if (function == null)
				{
					MemoryLeft += chunk.CountedBytes;
					DropSource(source, text);
				}
			}

			if (function != null)
			{
				chunk.Text = text;
				text.Chunk = chunk;
				// Read once: another thread can detach it now.
				IDebugger debugger = m_Debugger;

				if (debugger == null) // else it asks for the text now
				{
					long saved = text.Pack();
					text.ChargedBytes -= saved;
					m_SourceBytes -= saved; // the source still holds the text
					MemoryLeft += saved;
				}

				HoldText(source, debugger != null);

				if (debugger != null)
				{
					SignalSourceCodeChange(debugger, source);
					SignalByteCodeChange(debugger, chunk);
					m_MainProcessor.TrapsChanged(chunk); // a debugger can set breakpoints before the chunk is whole
				}
			}

			return function;
		}

		/// <summary>
		/// What the syntax trees of the running loads hold. Setting it to what it was before a load gives the rest back.
		/// </summary>
		internal long LoadBytes
		{
			get { return m_LoadBytes; }
			set
			{
				MemoryLeft += m_LoadBytes - value;
				m_LoadBytes = value;
			}
		}

		/// <summary>
		/// Compiles a source registered with AddFunctionSource.
		/// </summary>
		internal DynValue CompileFunctionSource(SourceCode source, Table globalTable)
		{
			return Load(source, chunk => MakeClosure(chunk,
				Loader_Fast.LoadFunction(this, source, chunk, globalTable != null || m_GlobalTable != null), globalTable ?? m_GlobalTable));
		}

		private void SignalByteCodeChange(IDebugger debugger, ByteCode chunk)
		{
			if ((debugger.GetDebuggerCaps() & DebuggerCaps.CanDebugByteCode) != 0)
			{
				debugger.SetByteCode(chunk.ToText());
			}
		}

		private void SignalSourceCodeChange(IDebugger debugger, SourceCode source)
		{
			if ((debugger.GetDebuggerCaps() & DebuggerCaps.CanDebugSourceCode) != 0)
			{
				debugger.SetSourceCode(source);
			}
		}


		/// <summary>
		/// Loads a string containing a Lua/MoonSharp script. A dump as text (string.dump's result) is loaded only
		/// while <see cref="ScriptOptions.BinaryChunks"/> is <see cref="BinaryChunks.Allowed"/>: a text can come
		/// from a player, and a host decides whether players may send bytecode.
		/// </summary>
		/// <param name="code">The code.</param>
		/// <param name="globalTable">The global table to bind to this chunk.</param>
		/// <param name="codeFriendlyName">Name of the code - used to report errors, etc. Also used by debuggers to locate the original source file.</param>
		/// <returns>
		/// A DynValue containing a function which will execute the loaded code.
		/// </returns>
		public DynValue LoadString(string code, Table globalTable = null, string codeFriendlyName = null)
		{
			return LoadString(code, globalTable, codeFriendlyName, Options.BinaryChunks == BinaryChunks.Allowed ? null : "t", named: codeFriendlyName != null);
		}

		/// <summary>
		/// Compiles a chunk as <see cref="LoadString(string, Table, string)"/> does, and keeps nothing of it: the
		/// source, the code and what they count of <see cref="MemoryLimit"/> are taken back, as for a chunk that does
		/// not compile. For a host that checks scripts before it stores them: a <see cref="Script"/> keeps the name of
		/// every chunk that it loads. Throws what LoadString throws.
		/// </summary>
		public void CheckString(string code, string codeFriendlyName = null)
		{
			LoadString(code, null, codeFriendlyName, Options.BinaryChunks == BinaryChunks.Allowed ? null : "t", true);
		}

		/// <summary>
		/// <see cref="CheckString"/> for what <see cref="LoadStream(Stream, Table, string)"/> loads, a dump too.
		/// </summary>
		public void CheckStream(Stream stream, string codeFriendlyName = null)
		{
			LoadStream(stream, null, codeFriendlyName, null, true);
		}

		/// <summary>
		/// <see cref="LoadString(string, Table, string)"/> with load's mode argument: null for any chunk, else a
		/// string with a 'b' to accept a dumped chunk and a 't' to accept source text.
		/// </summary>
		internal DynValue LoadString(string code, Table globalTable, string codeFriendlyName, string mode, bool checkOnly = false, bool ofScript = false, bool named = false)
		{
			this.CheckScriptOwnership(globalTable);

			if (code.StartsWith(StringModule.BASE64_DUMP_HEADER, StringComparison.Ordinal))
			{
				// With this start it is a dump, whatever follows.
				CheckMode(mode, "binary");
				code = code.Substring(StringModule.BASE64_DUMP_HEADER.Length);
				byte[] data;

				try
				{
					data = Convert.FromBase64String(code);
				}
				catch (FormatException ex)
				{
					throw BadBinaryFormat(ex);
				}

				using (MemoryStream ms = new MemoryStream(data))
				{
					if (!Processor.IsDumpStream(new UndisposableStream(ms)))
						throw BadBinaryFormat(new ArgumentException("Not a MoonSharp chunk"));

					return LoadStream(ms, globalTable, codeFriendlyName, mode, checkOnly, whole: true);
				}
			}

			CheckMode(mode, "text");

			string chunkName = string.Format("{0}", codeFriendlyName ?? "chunk_" + m_Sources.Count.ToString());

			bool isFile = m_LoadingFile;
			m_LoadingFile = false;
			string fileName = m_LoadingFileName;
			m_LoadingFileName = null;

#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || MOONSHARP_HOT_RELOAD
			if (Options.HotReload && !checkOnly && (isFile || named))
			{
				SourceCode source = AddSource(chunkName, code);
				source.IsFile = isFile;
				return LoadHot(source, new Execution.Reload.HotFile(this, chunkName, fileName, isFile, code).Source, globalTable);
			}
#endif

			if (Options.ScriptCache != null && code.Length >= ScriptCache.LeastText && !checkOnly && !ofScript
				&& Options.BinaryChunks != BinaryChunks.Refused && m_Debugger == null)
				return LoadCached(Options.ScriptCache, code, globalTable, chunkName, isFile);

			return Compile(code, globalTable, chunkName, isFile, checkOnly);
		}

		DynValue Compile(string code, Table globalTable, string chunkName, bool isFile, bool checkOnly)
		{
			SourceCode source = AddSource(chunkName, code);
			source.IsFile = isFile;

			return Load(source, chunk => MakeClosure(chunk, Loader_Fast.LoadChunk(this, source, chunk), globalTable ?? m_GlobalTable), checkOnly);
		}

		DynValue LoadCached(ScriptCache cache, string code, Table globalTable, string chunkName, bool isFile)
		{
			// Everything that makes other code of the same text.
			string name = cache.NameOf(code, string.Format("{0} {1} {2} {3} {4} {5}", VERSION, Processor.DUMP_CHUNK_VERSION, (int)Options.LanguageVersion,
				(int)Options.LuauFeatures, Options.UseLuaErrorLocations, isFile));

			if (name == null)
				return Compile(code, globalTable, chunkName, isFile, false);

			DynValue function;
			bool refused = false;
			MemoryStream dump = cache.Read(name);

			if (dump != null)
			{
				try
				{
					// With the text as its source, so that errors and a debugger that comes later find what they find without a cache.
					SourceCode source = AddSource(chunkName, code);
					source.IsFile = isFile;
					function = LoadDump(source, dump, globalTable, true, false, false);
					cache.Used(name);
					return function;
				}
				catch (SyntaxErrorException)
				{
					// The check refused it, as it does a function that would take too long to check. The same bytes again would not help.
					refused = true;
				}
			}

			function = Compile(code, globalTable, chunkName, isFile, false);

			cache.Compiled(name, this, refused ? null : function);
			return function;
		}

		/// <summary>
		/// The files that can get another text (ScriptOptions.HotReload), or null.
		/// </summary>
		internal Execution.Reload.HotFiles HotFiles;

		/// <summary>
		/// Gives a file that this script has loaded its new text from the <see cref="ScriptOptions.ScriptLoader"/>, and the game goes on: functions
		/// change wherever they are held, variables and tables stay, and of the statements at the top of the file those run that are new or have
		/// changed. When the new text is wrong, the exception says so and the old one goes on. docs/script-reload.md has the rules.
		/// </summary>
		/// <param name="file">The name of the file as it was loaded, or of the module as require has it.</param>
		/// <exception cref="SyntaxErrorException">The new text does not compile.</exception>
		/// <exception cref="ScriptRuntimeException">A statement of the new text raised an error.</exception>
		/// <exception cref="InvalidOperationException">The file cannot be reloaded, as the message says: <see cref="ScriptOptions.HotReload"/>
		/// was not set when it was loaded, it was bytecode, or the script is running now.</exception>
		public ScriptReload Reload(string file)
		{
			return Reload(file, null);
		}

		/// <summary>
		/// <see cref="Reload(string)"/> with a text that the host has.
		/// </summary>
		public ScriptReload Reload(string file, string text)
		{
#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || MOONSHARP_HOT_RELOAD
			if (file == null)
				throw new ArgumentNullException("file");

			if (HotFiles == null)
				throw Execution.Reload.HotFiles.NotLoaded(this, file);

			return HotFiles.Reload(file, text);
#else
			throw new InvalidOperationException("Script.Reload is not in this build, which is no development build: define MOONSHARP_HOT_RELOAD to have it");
#endif
		}

#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || MOONSHARP_HOT_RELOAD
		DynValue LoadHot(SourceCode source, Execution.Reload.HotSource hot, Table globalTable)
		{
			HotFiles = HotFiles ?? new Execution.Reload.HotFiles(this);

			return Load(source, chunk =>
			{
				chunk.Hot = hot;
				DynValue function = MakeClosure(chunk, Loader_Fast.LoadChunk(this, source, chunk), globalTable ?? m_GlobalTable);

				if (hot.Before == null)
					HotFiles.Loaded(hot, chunk, function.Function);

				return function;
			});
		}

		/// <summary>
		/// Compiles the new text of a file.
		/// </summary>
		internal void LoadHot(Execution.Reload.HotSource hot)
		{
			SourceCode source = AddSource(hot.File.Name, hot.Text);
			source.IsFile = hot.File.IsFile;
			LoadHot(source, hot, null);
		}
#endif

		/// <summary>
		/// Loads a Lua/MoonSharp script from a System.IO.Stream. NOTE: This will *NOT* close the stream!
		/// </summary>
		/// <param name="stream">The stream containing code.</param>
		/// <param name="globalTable">The global table to bind to this chunk.</param>
		/// <param name="codeFriendlyName">Name of the code - used to report errors, etc.</param>
		/// <returns>
		/// A DynValue containing a function which will execute the loaded code.
		/// </returns>
		public DynValue LoadStream(Stream stream, Table globalTable = null, string codeFriendlyName = null)
		{
			return LoadStream(stream, globalTable, codeFriendlyName, null);
		}

		/// <summary>
		/// Loads a dump (<see cref="Dump(DynValue, Stream)"/>, string.dump) whose bytes the host has verified itself, without the
		/// check of its code: the load is faster by what the check takes. Only for bytes that are proved to be what this
		/// version of MoonSharp wrote, by a signature or by a hash that came on a way no player can write to. Code that
		/// somebody changed runs here as it is: it can read and write the values of the host and of other scripts, fail with
		/// any exception and go around the limits of the Script, and one wrong byte can end the process, not only the script.
		/// Bytes from a download are verified only after the check of the signature: a hash that came with them proves
		/// nothing. A file beside the game is not verified, and neither is one that came over HTTPS alone. Every other load
		/// checks a dump; nothing turns the check off for them.
		/// Source is refused, and so is every dump while <see cref="ScriptOptions.BinaryChunks"/> is
		/// <see cref="BinaryChunks.Refused"/>. This will not close the stream.
		/// </summary>
		/// <param name="stream">The stream with the dump, and nothing after it.</param>
		/// <param name="globalTable">The global table to bind to this chunk.</param>
		/// <param name="codeFriendlyName">Name of the code - used to report errors, etc.</param>
		/// <returns>A function that runs the loaded code.</returns>
		public DynValue LoadVerifiedDump(Stream stream, Table globalTable = null, string codeFriendlyName = null)
		{
			return LoadStream(stream, globalTable, codeFriendlyName, "b", false, true, true);
		}

		// Lua 5.2's checkmode (ldo.c).
		static void CheckMode(string mode, string kind)
		{
			if (mode != null && mode.IndexOf(kind[0]) < 0)
				throw new SyntaxErrorException(default(Tree.Token), "attempt to load a {0} chunk (mode is '{1}')", kind, mode);
		}

		static SyntaxErrorException BadBinaryFormat(Exception reason)
		{
			string text = reason.Message;

			// These are .NET's, with another text on Mono and on IL2CPP. The reader and the checks throw none of them.
			if (reason is EndOfStreamException)
				text = "the chunk ends too early";
			else if (reason is FormatException || reason is IndexOutOfRangeException || reason is ArgumentOutOfRangeException)
				text = "the chunk is damaged";

			return new SyntaxErrorException(default(Tree.Token), "bad binary format ({0})", text);
		}

		// whole: the stream holds one chunk and nothing else, as a string or a file does.
		DynValue LoadStream(Stream stream, Table globalTable, string codeFriendlyName, string mode, bool checkOnly = false, bool whole = false, bool verified = false)
		{
			this.CheckScriptOwnership(globalTable);

			// To see whether it is a dump, the first bytes are read twice.
			if (!stream.CanSeek)
			{
				MemoryStream copy = new MemoryStream();
				stream.CopyTo(copy);
				copy.Position = 0;
				stream = copy;
			}

			Stream codeStream = new UndisposableStream(stream);

			if (!Processor.IsDumpStream(codeStream))
			{
				if (verified)
					throw new SyntaxErrorException(default(Tree.Token), "attempt to load a text chunk (mode is 'b')");

				using (StreamReader sr = new StreamReader(codeStream))
				{
					string scriptCode = sr.ReadToEnd();
					return LoadString(scriptCode, globalTable, codeFriendlyName, mode, checkOnly);
				}
			}
			else
			{
				CheckMode(mode, "binary");

				if (Options.BinaryChunks == BinaryChunks.Refused)
					throw new SyntaxErrorException(default(Tree.Token), "attempt to load a binary chunk (ScriptOptions.BinaryChunks is Refused)");

				string chunkName = string.Format("{0}", codeFriendlyName ?? "dump_" + m_Sources.Count.ToString());

				SourceCode source = AddSource(codeFriendlyName ?? chunkName,
					string.Format("-- This script was decoded from a binary dump - dump_{0}", m_Sources.Count));
				source.IsDump = true;

				return LoadDump(source, stream, globalTable, whole, verified, checkOnly);
			}
		}

		DynValue LoadDump(SourceCode source, Stream stream, Table globalTable, bool whole, bool verified, bool checkOnly)
		{
			long held = LoadBytes; // what the reader and the check need while they run

			return Load(source, chunk =>
			{
				DynValue function;

				try
				{
					bool hasUpvalues;
					int address = m_MainProcessor.Undump(chunk, stream, source.SourceID, whole, verified, out hasUpvalues);
					function = hasUpvalues ? MakeClosure(chunk, address, globalTable ?? m_GlobalTable) : MakeClosure(chunk, address);
				}
				catch (Exception ex) when (!(ex is InterpreterException))
				{
					// A dump that is cut, corrupt or of another version: the reader fails in many ways.
					throw BadBinaryFormat(ex);
				}
				finally
				{
					LoadBytes = held;
				}

				// The places that can have a breakpoint. For source code, the compiler registers them.
				var places = new GrowingArray<SourceRef>();
				chunk.AddPlacesTo(places);
				source.Refs = places.ToArray();

				return function;
			}, checkOnly);
		}

		/// <summary>
		/// Whether <paramref name="stream"/> starts with a dump that this version of MoonSharp wrote, for the version of Lua that this
		/// Script runs and the syntax that it takes. A host that keeps dumps of source code asks this first, and compiles the source again when it is false. Reads
		/// only the start and goes back to where the stream was. A dump that is damaged further on fails when it is loaded, with a
		/// <see cref="SyntaxErrorException"/>.
		/// </summary>
		/// <param name="stream">A stream that can seek.</param>
		public bool CanLoadDump(Stream stream)
		{
			long start = stream.Position;

			try
			{
				return m_MainProcessor.CanLoadDump(new UndisposableStream(stream));
			}
			finally
			{
				stream.Position = start;
			}
		}

		/// <summary>
		/// The signature of MoonSharp 2.0.0, for a DLL that was compiled against it; new code gets the method
		/// with one more optional parameter.
		/// </summary>
		[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
		public void Dump(DynValue function, Stream stream)
		{
			Dump(function, stream, true);
		}

		/// <summary>
		/// Dumps on the specified stream.
		/// </summary>
		/// <param name="function">The function.</param>
		/// <param name="stream">The stream.</param>
		/// <param name="includeSourceLocations">If true, the dump keeps each instruction's source location, so
		/// errors and the debugger report real line numbers. If false, the dump is smaller and every
		/// location loads as line 0, as in dumps from older MoonSharp versions.</param>
		/// <exception cref="System.ArgumentException">
		/// function arg is not a function!
		/// or
		/// stream is readonly!
		/// or
		/// function arg has upvalues other than _ENV
		/// </exception>
		public void Dump(DynValue function, Stream stream, bool includeSourceLocations = true)
		{
			this.CheckScriptOwnership(function);

			if (function.Type != DataType.Function)
				throw new ArgumentException("function arg is not a function!");

			if (!stream.CanWrite)
				throw new ArgumentException("stream is readonly!");

#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || MOONSHARP_HOT_RELOAD
			// The chunk of a file that can be reloaded has variables around it: its text is compiled as without the option.
			if (function.Function.Chunk.Hot != null && function.Function.Register.IsChunk)
			{
				string text = function.Function.Chunk.Hot.Text;
				function = LoadString(text.StartsWith("#", StringComparison.Ordinal) ? "--" + text : text, null, function.Function.Chunk.Hot.File.Name, "t");
			}
#endif

			Closure.UpvaluesType upvaluesType = function.Function.GetUpvaluesType();

			if (upvaluesType == Closure.UpvaluesType.Closure)
				throw new ArgumentException("function arg has upvalues other than _ENV");

			UndisposableStream outStream = new UndisposableStream(stream);
			m_MainProcessor.Dump(outStream, function.Function.Chunk, function.Function.EntryPointByteCodeLocation, upvaluesType == Closure.UpvaluesType.Environment, includeSourceLocations);
		}


		/// <summary>
		/// Loads a string containing a Lua/MoonSharp script.
		/// </summary>
		/// <param name="filename">The code.</param>
		/// <param name="globalContext">The global table to bind to this chunk.</param>
		/// <param name="friendlyFilename">The filename to be used in error messages.</param>
		/// <returns>
		/// A DynValue containing a function which will execute the loaded code.
		/// </returns>
		public DynValue LoadFile(string filename, Table globalContext = null, string friendlyFilename = null)
		{
			return LoadFile(filename, globalContext, friendlyFilename, null);
		}

		internal DynValue LoadFile(string filename, Table globalContext, string friendlyFilename, string mode)
		{
			this.CheckScriptOwnership(globalContext);

#pragma warning disable 618
			filename = Options.ScriptLoader.ResolveFileName(filename, globalContext ?? m_GlobalTable);
#pragma warning restore 618

			object code = Options.ScriptLoader.LoadFile(filename, globalContext ?? m_GlobalTable);

			try
			{
				m_LoadingFile = true;
				m_LoadingFileName = filename;
				return LoadFileCode(code, filename, globalContext, friendlyFilename, mode);
			}
			finally
			{
				m_LoadingFile = false;
				m_LoadingFileName = null;
			}
		}

		// True while LoadFile compiles what the loader gave: the text is a file's (Lexer.File).
		bool m_LoadingFile;
		string m_LoadingFileName; // what the loader was asked for

		DynValue LoadFileCode(object code, string filename, Table globalContext, string friendlyFilename, string mode)
		{
			if (code is string)
			{
				return LoadString((string)code, globalContext, friendlyFilename ?? filename, mode);
			}
			else if (code is byte[])
			{
				using (MemoryStream ms = new MemoryStream((byte[])code))
					return LoadStream(ms, globalContext, friendlyFilename ?? filename, mode, whole: true);
			}
			else if (code is Stream)
			{
				try
				{
					return LoadStream((Stream)code, globalContext, friendlyFilename ?? filename, mode);
				}
				finally
				{
					((Stream)code).Dispose();
				}
			}
			else
			{
				if (code == null)
					throw new InvalidCastException("Unexpected null from IScriptLoader.LoadFile");
				else
					throw new InvalidCastException(string.Format("Unsupported return type from IScriptLoader.LoadFile : {0}", code.GetType()));
			}
		}


		/// <summary>
		/// Loads and executes a string containing a Lua/MoonSharp script.
		/// </summary>
		/// <param name="code">The code.</param>
		/// <param name="globalContext">The global context.</param>
		/// <param name="codeFriendlyName">Name of the code - used to report errors, etc. Also used by debuggers to locate the original source file.</param>
		/// <returns>
		/// A DynValue containing the result of the processing of the loaded chunk.
		/// </returns>
		public DynValue DoString(string code, Table globalContext = null, string codeFriendlyName = null)
		{
			DynValue func = LoadString(code, globalContext, codeFriendlyName);
			return Call(func);
		}

		/// <summary>
		/// Loads and executes a stream containing a Lua/MoonSharp script.
		/// </summary>
		/// <param name="stream">The stream.</param>
		/// <param name="globalContext">The global context.</param>
		/// <param name="codeFriendlyName">Name of the code - used to report errors, etc. Also used by debuggers to locate the original source file.</param>
		/// <returns>
		/// A DynValue containing the result of the processing of the loaded chunk.
		/// </returns>
		public DynValue DoStream(Stream stream, Table globalContext = null, string codeFriendlyName = null)
		{
			DynValue func = LoadStream(stream, globalContext, codeFriendlyName);
			return Call(func);
		}


		/// <summary>
		/// Loads and executes a file containing a Lua/MoonSharp script.
		/// </summary>
		/// <param name="filename">The filename.</param>
		/// <param name="globalContext">The global context.</param>
		/// <param name="codeFriendlyName">Name of the code - used to report errors, etc. Also used by debuggers to locate the original source file.</param>
		/// <returns>
		/// A DynValue containing the result of the processing of the loaded chunk.
		/// </returns>
		public DynValue DoFile(string filename, Table globalContext = null, string codeFriendlyName = null)
		{
			DynValue func = LoadFile(filename, globalContext, codeFriendlyName);
			return Call(func);
		}


		/// <summary>
		/// Runs the specified file with all possible defaults for quick experimenting.
		/// </summary>
		/// <param name="filename">The filename.</param>
		/// A DynValue containing the result of the processing of the executed script.
		public static DynValue RunFile(string filename)
		{
			Script S = new Script();
			return S.DoFile(filename);
		}

		/// <summary>
		/// Runs the specified code with all possible defaults for quick experimenting.
		/// </summary>
		/// <param name="code">The Lua/MoonSharp code.</param>
		/// A DynValue containing the result of the processing of the executed script.
		public static DynValue RunString(string code)
		{
			Script S = new Script();
			return S.DoString(code);
		}

		/// <summary>
		/// Creates a closure from a bytecode address.
		/// </summary>
		/// <param name="address">The address.</param>
		/// <param name="envTable">The env table to create a 0-upvalue</param>
		/// <returns></returns>
		private DynValue MakeClosure(ByteCode chunk, int address, Table envTable = null)
		{
			this.CheckScriptOwnership(envTable);
			Closure c;

			if (envTable == null)
			{
				// if we find the meta for a new chunk, we use the value in the meta for the _ENV upvalue
				if (chunk.RegisterCodeAt(address).IsChunk)
				{
					c = new Closure(chunk, address,
						new SymbolRef[] { SymbolRef.Upvalue(WellKnownSymbols.ENV, 0) },
						new DynValue[1]);
				}
				else
				{
					c = new Closure(chunk, address, new SymbolRef[0], new DynValue[0]);
				}
			}
			else
			{
				var syms = new SymbolRef[] {
					new SymbolRef() { i_Env = null, i_Index= 0, i_Name = WellKnownSymbols.ENV, i_Type =  SymbolRefType.DefaultEnv },
				};

				var vals = new DynValue[] {
					DynValue.NewTable(envTable)
				};

				c = new Closure(chunk, address, syms, vals);
			}

			// A call from C# enters the register code by the function, not by its first instruction.
			c.Register = chunk.RegisterCodeAt(address);

			return DynValue.NewClosure(c);
		}

		/// <summary>
		/// Calls the specified function.
		/// </summary>
		/// <param name="function">The Lua/MoonSharp function to be called</param>
		/// <returns>
		/// The return value(s) of the function call.
		/// </returns>
		/// <exception cref="System.ArgumentException">Thrown if function is not of DataType.Function</exception>
		public DynValue Call(DynValue function)
		{
			if (IsOwnFunction(function))
				return m_MainProcessor.CallFromHost(function.Function).ToDynValue();

			return Call(function, DynValue.NoValues);
		}

		// A Lua function of this Script, which needs none of the other checks.
		private bool IsOwnFunction(DynValue function)
		{
			return function != null && function.Type == DataType.Function && function.Function.OwnerScript == this;
		}

		/// <summary>
		/// Calls the specified function.
		/// </summary>
		/// <param name="function">The Lua/MoonSharp function to be called</param>
		/// <param name="args">The arguments to pass to the function.</param>
		/// <returns>
		/// The return value(s) of the function call.
		/// </returns>
		/// <exception cref="System.ArgumentException">Thrown if function is not of DataType.Function</exception>
		public DynValue Call(DynValue function, params DynValue[] args)
		{
			if (!IsOwnFunction(function))
				this.CheckScriptOwnership(function);

			this.CheckScriptOwnership(args);

			if (function.Type != DataType.Function && function.Type != DataType.ClrFunction)
			{
				DynValue metafunction = m_MainProcessor.GetMetamethod(function, "__call");

				if (metafunction == null)
					throw new ArgumentException("a " + function.Type.ToLuaTypeString() + " value is not a function and has no __call metamethod"
						+ (function.Type == DataType.Thread ? ", call Coroutine.Resume"
							: function.Type == DataType.Nil || function.Type == DataType.Void ? ": does the script define the function that you call, and did the script load?" : ""), "function");

				return this.CreateDynamicExecutionContext().Call(function, args);
			}
			else if (function.Type == DataType.ClrFunction)
			{
				Processor.EnterNative();

				try
				{
					DynValue ret = function.Callback.Invoke(this.CreateDynamicExecutionContext(function.Callback), args);

					// A C# function can end with a plain tail call (dofile, require): finish it rather than
					// handing the request to the host.
					if (ret.Type == DataType.TailCallRequest)
					{
						if (ret.TailCallData.Continuation == null && ret.TailCallData.ErrorHandler == null)
							return Call(ret.TailCallData.Function, ret.TailCallData.Args);

						return FinishTailCall(ret);
					}

					return ret;
				}
				finally
				{
					Processor.LeaveNative();
				}
			}

			return m_MainProcessor.Call(function, args);
		}

		DynValue m_TailCallTrampoline;

		/// <summary>
		/// Runs a tail call request that carries a continuation or an error handler (pcall, xpcall, tostring
		/// with __tostring) the way the VM runs it for a Lua caller: a Lua function calls a C# function that
		/// returns the request, so the handlers and the error unwinding of the instruction loop apply.
		/// </summary>
		internal DynValue FinishTailCall(DynValue request)
		{
			if (m_TailCallTrampoline == null)
				m_TailCallTrampoline = LoadFunction("function(f) return f() end", null, "tailcall");

			DynValue forward = DynValue.NewCallback((ctx, args) => request, "tailcall");
			return m_MainProcessor.Call(m_TailCallTrampoline, new DynValue[] { forward });
		}

		/// <summary>
		/// The processor that calls from C# start on (they move on to the running coroutine, if any).
		/// </summary>
		internal Processor MainProcessor
		{
			get { return m_MainProcessor; }
		}

		private ScriptExecutionContext m_MemberContext;

		/// <summary>
		/// The context of the userdata members that the VM reads or indexes without a call. It has no callback and
		/// no location, so nothing in it changes, and one serves every member. A member leaves its result in it
		/// (<see cref="ScriptExecutionContext.Return(double)"/>), and code that may keep a context gets a copy.
		/// </summary>
		internal ScriptExecutionContext MemberContext
		{
			get
			{
				return m_MemberContext ?? (m_MemberContext = new ScriptExecutionContext(m_MainProcessor, null, null, true) { LentByProcessor = true });
			}
		}

		/// <summary>
		/// The arguments of the last finished indexer call, for the next one; null while one runs.
		/// </summary>
		internal CallbackArguments.StackArguments FreeIndexerArguments;

		/// <summary>
		/// The same for a property or field that is written (<see cref="CallbackArguments.StackArguments.ForValue"/>).
		/// </summary>
		internal CallbackArguments.StackArguments FreeValueArguments;

		/// <summary>
		/// Calls the specified function.
		/// </summary>
		/// <param name="function">The Lua/MoonSharp function to be called</param>
		/// <param name="args">The arguments to pass to the function.</param>
		/// <returns>
		/// The return value(s) of the function call.
		/// </returns>
		/// <exception cref="System.ArgumentException">Thrown if function is not of DataType.Function</exception>
		public DynValue Call(DynValue function, params object[] args)
		{
			// A Lua function with up to four arguments, the usual call from a host's update loop: the arguments
			// go onto the value stack as VM values, without a DynValue array and a DynValue each (168 bytes for
			// three objects). The conversions and checks are those of the general path below.
			if (function.Type == DataType.Function && args.Length <= 4)
			{
				int count = args.Length;
				LuaValue a1 = count > 0 ? ClrToScriptConversions.ObjectToLuaValue(this, args[0]) : LuaValue.Nil;
				LuaValue a2 = count > 1 ? ClrToScriptConversions.ObjectToLuaValue(this, args[1]) : LuaValue.Nil;
				LuaValue a3 = count > 2 ? ClrToScriptConversions.ObjectToLuaValue(this, args[2]) : LuaValue.Nil;
				LuaValue a4 = count > 3 ? ClrToScriptConversions.ObjectToLuaValue(this, args[3]) : LuaValue.Nil;

				return CallClosure(function.Function, count, ref a1, ref a2, ref a3, ref a4);
			}

			DynValue[] dargs = new DynValue[args.Length];

			for (int i = 0; i < dargs.Length; i++)
				dargs[i] = DynValue.FromObject(this, args[i]);

			return Call(function, dargs);
		}

		/// <summary>
		/// Calls the specified function.
		/// </summary>
		/// <param name="function">The Lua/MoonSharp function to be called</param>
		/// <returns></returns>
		/// <exception cref="System.ArgumentException">Thrown if function is not of DataType.Function</exception>
		public DynValue Call(object function)
		{
			return Call(DynValue.FromObject(this, function));
		}

		/// <summary>
		/// Calls the specified function.
		/// </summary>
		/// <param name="function">The Lua/MoonSharp function to be called </param>
		/// <param name="args">The arguments to pass to the function.</param>
		/// <returns></returns>
		/// <exception cref="System.ArgumentException">Thrown if function is not of DataType.Function</exception>
		public DynValue Call(object function, params object[] args)
		{
			return Call(DynValue.FromObject(this, function), args);
		}

		/// <summary>
		/// Calls the specified function: <see cref="Call(DynValue, object[])"/> without garbage for the call when it
		/// is a Lua function, as in <c>script.Call(update, self, deltaTime)</c>.
		/// </summary>
		/// <param name="function">The Lua/MoonSharp function to be called</param>
		/// <returns>
		/// The return value(s) of the function call.
		/// </returns>
		/// <exception cref="System.ArgumentException">Thrown if function is not of DataType.Function</exception>
		public DynValue Call<T1>(DynValue function, T1 arg1)
		{
			return CallValue(function.ToLuaValue(), arg1);
		}

		/// <inheritdoc cref="Call{T1}(DynValue, T1)"/>
		public DynValue Call<T1, T2>(DynValue function, T1 arg1, T2 arg2)
		{
			return CallValue(function.ToLuaValue(), arg1, arg2);
		}

		/// <inheritdoc cref="Call{T1}(DynValue, T1)"/>
		public DynValue Call<T1, T2, T3>(DynValue function, T1 arg1, T2 arg2, T3 arg3)
		{
			return CallValue(function.ToLuaValue(), arg1, arg2, arg3);
		}

		/// <inheritdoc cref="Call{T1}(DynValue, T1)"/>
		public DynValue Call<T1, T2, T3, T4>(DynValue function, T1 arg1, T2 arg2, T3 arg3, T4 arg4)
		{
			return CallValue(function.ToLuaValue(), arg1, arg2, arg3, arg4);
		}

		/// <summary>
		/// <see cref="Call{T1}(DynValue, T1)"/> for a <see cref="Closure"/>, or anything else that converts to a function.
		/// </summary>
		public DynValue Call<T1>(object function, T1 arg1)
		{
			return CallValue(ClrToScriptConversions.ObjectToLuaValue(this, function), arg1);
		}

		/// <inheritdoc cref="Call{T1}(object, T1)"/>
		public DynValue Call<T1, T2>(object function, T1 arg1, T2 arg2)
		{
			return CallValue(ClrToScriptConversions.ObjectToLuaValue(this, function), arg1, arg2);
		}

		/// <inheritdoc cref="Call{T1}(object, T1)"/>
		public DynValue Call<T1, T2, T3>(object function, T1 arg1, T2 arg2, T3 arg3)
		{
			return CallValue(ClrToScriptConversions.ObjectToLuaValue(this, function), arg1, arg2, arg3);
		}

		/// <inheritdoc cref="Call{T1}(object, T1)"/>
		public DynValue Call<T1, T2, T3, T4>(object function, T1 arg1, T2 arg2, T3 arg3, T4 arg4)
		{
			return CallValue(ClrToScriptConversions.ObjectToLuaValue(this, function), arg1, arg2, arg3, arg4);
		}

		private DynValue CallValue<T1>(LuaValue function, T1 arg1)
		{
			// params object[] takes a string[] as the list of the arguments, and so does this.
			if (ClrToScript<T1>.IsArgumentList)
				return Call(function.ToDynValue(), (object[])(object)arg1);

			if (function.Type != DataType.Function)
				return Call(function.ToDynValue(), new object[] { arg1 });

			LuaValue a1 = ClrToScript<T1>.Convert(this, arg1);
			return CallClosure(function.Function, 1, ref a1, ref a1, ref a1, ref a1);
		}

		private DynValue CallValue<T1, T2>(LuaValue function, T1 arg1, T2 arg2)
		{
			if (function.Type != DataType.Function)
				return Call(function.ToDynValue(), new object[] { arg1, arg2 });

			LuaValue a1 = ClrToScript<T1>.Convert(this, arg1);
			LuaValue a2 = ClrToScript<T2>.Convert(this, arg2);
			return CallClosure(function.Function, 2, ref a1, ref a2, ref a2, ref a2);
		}

		private DynValue CallValue<T1, T2, T3>(LuaValue function, T1 arg1, T2 arg2, T3 arg3)
		{
			if (function.Type != DataType.Function)
				return Call(function.ToDynValue(), new object[] { arg1, arg2, arg3 });

			LuaValue a1 = ClrToScript<T1>.Convert(this, arg1);
			LuaValue a2 = ClrToScript<T2>.Convert(this, arg2);
			LuaValue a3 = ClrToScript<T3>.Convert(this, arg3);
			return CallClosure(function.Function, 3, ref a1, ref a2, ref a3, ref a3);
		}

		private DynValue CallValue<T1, T2, T3, T4>(LuaValue function, T1 arg1, T2 arg2, T3 arg3, T4 arg4)
		{
			if (function.Type != DataType.Function)
				return Call(function.ToDynValue(), new object[] { arg1, arg2, arg3, arg4 });

			LuaValue a1 = ClrToScript<T1>.Convert(this, arg1);
			LuaValue a2 = ClrToScript<T2>.Convert(this, arg2);
			LuaValue a3 = ClrToScript<T3>.Convert(this, arg3);
			LuaValue a4 = ClrToScript<T4>.Convert(this, arg4);
			return CallClosure(function.Function, 4, ref a1, ref a2, ref a3, ref a4);
		}

		// By reference and past the count unread, as in Processor.CallFromHost.
		private DynValue CallClosure(Closure function, int count, ref LuaValue a1, ref LuaValue a2, ref LuaValue a3, ref LuaValue a4)
		{
			if (function.OwnerScript != this)
				this.CheckScriptOwnership(function);

			if (count > 0) TypedConversions.CheckOwnership(this, ref a1);
			if (count > 1) TypedConversions.CheckOwnership(this, ref a2);
			if (count > 2) TypedConversions.CheckOwnership(this, ref a3);
			if (count > 3) TypedConversions.CheckOwnership(this, ref a4);

			return m_MainProcessor.CallFromHost(function, count, ref a1, ref a2, ref a3, ref a4).ToDynValue();
		}

		/// <summary>
		/// Creates a coroutine pointing at the specified function.
		/// </summary>
		/// <param name="function">The function.</param>
		/// <returns>
		/// The coroutine handle.
		/// </returns>
		/// <exception cref="System.ArgumentException">Thrown if function is not of DataType.Function or DataType.ClrFunction</exception>
		public DynValue CreateCoroutine(DynValue function)
		{
			this.CheckScriptOwnership(function);

			if (function.Type == DataType.Function || function.Type == DataType.ClrFunction)
				return m_MainProcessor.Coroutine_Create(function);
			else
				throw new ArgumentException("function is not of DataType.Function or DataType.ClrFunction");
		}

		/// <summary>
		/// Creates a new coroutine, recycling buffers from a dead coroutine to skip slower buffer creation in Mono.
		/// </summary>
		/// <param name="coroutine">The <see cref="Coroutine"/> to recycle. This coroutine's state must be <see cref="CoroutineState.Dead"/></param>
		/// <param name="function">The function</param>
		/// <returns>
		/// The new coroutine handle.
		/// </returns>
		/// <exception cref="InvalidOperationException">The coroutine is not dead or was not made from a Lua function, or
		/// the new function is not a Lua function.</exception>
		[Obsolete("Use CreateCoroutine. This method goes in a later version.")]
		public DynValue RecycleCoroutine(Coroutine coroutine, DynValue function)
		{
			this.CheckScriptOwnership(coroutine);
			this.CheckScriptOwnership(function);

			if (coroutine == null || coroutine.Type != Coroutine.CoroutineType.Coroutine)
				throw new InvalidOperationException("coroutine is not CoroutineType.Coroutine");
			if (function == null || function.Type != DataType.Function)
				throw new InvalidOperationException("function is not DataType.Function");
			if (coroutine.State != CoroutineState.Dead)
				throw new InvalidOperationException("coroutine's state must be CoroutineState.Dead to recycle");

			return coroutine.Recycle(m_MainProcessor, function.Function);
		}

		/// <summary>
		/// Creates a coroutine pointing at the specified function.
		/// </summary>
		/// <param name="function">The function.</param>
		/// <returns>
		/// The coroutine handle.
		/// </returns>
		/// <exception cref="System.ArgumentException">Thrown if function is not of DataType.Function or DataType.ClrFunction</exception>
		public DynValue CreateCoroutine(object function)
		{
			return CreateCoroutine(DynValue.FromObject(this, function));
		}

		/// <summary>
		/// Gets or sets a value indicating whether the debugger is enabled.
		/// Use this property if you want to disable the debugger for some
		/// executions.
		/// </summary>
		public bool DebuggerEnabled
		{
			get { return m_MainProcessor.DebuggerEnabled; }
			set { m_MainProcessor.DebuggerEnabled = value; }
		}


		/// <summary>
		/// Attaches a debugger. This usually should be called by the debugger itself and not by user code.
		/// </summary>
		/// <param name="debugger">The debugger object.</param>
		public void AttachDebugger(IDebugger debugger)
		{
			if (debugger != m_Debugger)
			{
				DetachDebugger();

				m_Debugger = debugger;
				m_MainProcessor.AttachDebugger(debugger);

				// The breakpoints are in the texts, so they stay while the debugger does.
				m_DebuggerLeft = false;

				for (int k = 0; k < m_Sources.Count; k++)
				{
					SourceCode src = m_Sources[k];
					HoldText(src, true);

					if (!src.HoldsText)
						continue; // gone

					SignalSourceCodeChange(debugger, src);

					if (src.TextOrNull.Chunk != null)
						SignalByteCodeChange(debugger, src.TextOrNull.Chunk);
				}

				m_MainProcessor.ForgetBreakpoints(b => !m_Sources[b.SourceIdx].HoldsText);
			}

			DebuggerEnabled = true; // detaching the one before turned it off
		}

		/// <summary>
		/// Detach the attached debugger. This usually should be called by the debugger itself and not by user code.
		/// </summary>
		public void DetachDebugger()
		{
			DebuggerEnabled = false;
			m_Debugger = null;
			m_DebuggerLeft = true;

			m_MainProcessor.DetachDebugger();
		}

		/// <summary>
		/// Gets the source code.
		/// </summary>
		/// <param name="sourceCodeID">The source code identifier.</param>
		/// <returns></returns>
		public SourceCode GetSourceCode(int sourceCodeID)
		{
			return m_Sources[sourceCodeID];
		}


		/// <summary>
		/// Gets the source code count.
		/// </summary>
		/// <value>
		/// The source code count.
		/// </value>
		public int SourceCodeCount
		{
			get { return m_Sources.Count; }
		}



		/// <summary>
		/// Loads a module as per the "require" Lua function. http://www.lua.org/pil/8.1.html
		/// </summary>
		/// <param name="modname">The module name</param>
		/// <param name="globalContext">The global context.</param>
		/// <returns></returns>
		/// <exception cref="ScriptRuntimeException">Raised if module is not found</exception>
		public DynValue RequireModule(string modname, Table globalContext = null)
		{
			this.CheckScriptOwnership(globalContext);

			Table globals = globalContext ?? m_GlobalTable;
			string filename = Options.ScriptLoader.ResolveModuleName(modname, globals);

			if (filename == null)
				throw new ScriptRuntimeException("module '{0}' not found", modname);

			DynValue func = LoadFile(filename, globalContext, filename);
			return func;
		}



		/// <summary>
		/// Gets a type metatable.
		/// </summary>
		/// <param name="type">The type.</param>
		/// <returns></returns>
		public Table GetTypeMetatable(DataType type)
		{
			int t = (int)type;

			if (t >= 0 && t < m_TypeMetatables.Length)
				return m_TypeMetatables[t];

			return null;
		}

		/// <summary>
		/// Sets a type metatable.
		/// </summary>
		/// <param name="type">The type. Must be Nil, Boolean, Number, String or Function</param>
		/// <param name="metatable">The metatable.</param>
		/// <exception cref="System.ArgumentException">Specified type not supported :  + type.ToString()</exception>
		public void SetTypeMetatable(DataType type, Table metatable)
		{
			this.CheckScriptOwnership(metatable);

			int t = (int)type;

			if (t >= 0 && t < m_TypeMetatables.Length)
				m_TypeMetatables[t] = metatable;
			else
				throw new ArgumentException("Specified type not supported : " + type.ToString());
		}

		/// <summary>
		/// Makes the tables that global variables hold read-only (<see cref="Table.ReadOnly"/>), with their
		/// metatables and the type metatables, so that a script cannot replace string.format or change what
		/// ("x"):format() calls. These are the standard library's tables and any table the host put into
		/// <see cref="Globals"/>: call this after the host has set those up. <see cref="Globals"/> itself stays
		/// writable, so scripts still define their global variables, and one can give the name "string" or
		/// "print" another value for the scripts that share the table; docs/hosting.md shows how to give a chunk
		/// globals of its own. Tables inside these tables (package.loaded) stay writable too, but not a Lua 5.5 script's bit32,
		/// which is only there.
		/// </summary>
		public void MakeLibrariesReadOnly()
		{
			foreach (TablePair pair in m_GlobalTable.Pairs)
			{
				if (pair.Value.Type != DataType.Table || pair.Value.Table == m_GlobalTable)
					continue;

				pair.Value.Table.ReadOnly = true;

				if (pair.Value.Table.MetaTable != null)
					pair.Value.Table.MetaTable.ReadOnly = true;
			}

			foreach (Table metatable in m_TypeMetatables)
			{
				if (metatable != null)
					metatable.ReadOnly = true;
			}

			Table package = m_GlobalTable.RawGetValue("package").Object as Table;
			Table loaded = package != null ? package.RawGetValue("loaded").Object as Table : null;
			Table bit32 = loaded != null ? loaded.RawGetValue("bit32").Object as Table : null;

			if (bit32 != null)
				bit32.ReadOnly = true;
		}


		/// <summary>
		/// Does once what otherwise the first scripts do: runs the static constructors of the library and creates and
		/// runs a <see cref="Script"/> with every module, so that what is cached on first use is there. Later scripts
		/// start faster. Call it before threads of your own run scripts: with IL2CPP on ARM64 a thread could otherwise
		/// find what another thread has just cached before it is complete.
		/// </summary>
		public static void WarmUp()
		{
			foreach (Type type in typeof(Script).Assembly.SafeGetTypes())
			{
				// By name: the sources may be compiled into the assembly of a game, whose constructors are its own business.
				if (type.ContainsGenericParameters || !(type.Namespace ?? "").StartsWith("MoonSharp.Interpreter", StringComparison.Ordinal))
					continue;

				try { RuntimeHelpers.RunClassConstructor(type.TypeHandle); }
				catch (NotSupportedException) { } // NativeAOT made no code for the type
			}

			var script = new Script(CoreModules.Preset_Complete);

			// Descriptors that are not registered, so that no type becomes known to scripts.
			script.Globals["signed"] = UserData.CreateStatic(new StandardEnumUserDataDescriptor(typeof(SignedFlags)));
			script.Globals["unsigned"] = UserData.CreateStatic(new StandardEnumUserDataDescriptor(typeof(UnsignedFlags)));
			script.Globals["reflected"] = CallbackFunction.FromDelegate(script, (Func<int, int>)(x => x), InteropAccessMode.Reflection);

			// Two overloads: more than one are sorted.
			script.Globals["overloaded"] = new OverloadedMethodMemberDescriptor("overloaded", typeof(Script),
				new[] { new ObjectCallbackMemberDescriptor("overloaded"), new ObjectCallbackMemberDescriptor("overloaded") }).GetValue(script, script);

			DynValue values = script.DoString(@"
				for _, library in ipairs { math, bit32 } do
					for _, f in pairs(library) do
						if type(f) == 'function' then pcall(f, 1, 1) end
					end
				end

				for _, name in ipairs { 'flagsAnd', 'flagsOr', 'flagsXor', 'flagsNot', 'hasAll', 'hasAny' } do
					pcall(signed[name], 1, 1)
					pcall(unsigned[name], 1, 1)
				end

				reflected(1)
				overloaded()
				do goto done end
				::done::
				return {}, 1, 'a', true, print, function() end, signed, string.format('%5.1f %s', 1.5, {}), ('a b'):gsub('%w', '%0')");

			foreach (Type type in new[] { typeof(object), typeof(Dictionary<object, object>), typeof(Dictionary<DynValue, DynValue>), typeof(List<object>), typeof(List<DynValue>), typeof(object[]),
				typeof(DynValue[]), typeof(string), typeof(int), typeof(double?), typeof(StringBuilder), typeof(DataType), typeof(Func<DynValue, DynValue>) })
			{
				foreach (DynValue value in values.Tuple)
				{
					try { value.ToObject(type); }
					catch (ScriptRuntimeException) { }
				}
			}

			// Only what never becomes userdata: a policy may register every type that a script gets.
			foreach (object value in new object[] { 1, 1.5m, 'a', "a", true, new StringBuilder(), values })
				DynValue.FromObject(script, value);

			values.ToString();
			values.ToPrintStringPlain();
			values.ToDebugPrintString();
			DynValue.NewTupleNested(values, values);
			ScriptLoaderBase.UnpackStringPaths("?");
		}

		[Flags] private enum SignedFlags { }
		[Flags] private enum UnsignedFlags : uint { }


		/// <summary>
		/// Creates a new dynamic expression.
		/// </summary>
		/// <param name="code">The code of the expression.</param>
		/// <returns></returns>
		public DynamicExpression CreateDynamicExpression(string code)
		{
			bool entered = m_MainProcessor.EnterLoad();

			try
			{
				DynamicExprExpression dee = Loader_Fast.LoadDynamicExpr(this, new SourceCode("__dynamic", code, -1, this));
				return new DynamicExpression(this, code, dee);
			}
			finally
			{
				m_MainProcessor.LeaveLoad(entered);
			}
		}

		/// <summary>
		/// Creates a new dynamic expression which is actually quite static, returning always the same constant value.
		/// </summary>
		/// <param name="code">The code of the not-so-dynamic expression.</param>
		/// <param name="constant">The constant to return.</param>
		/// <returns></returns>
		public DynamicExpression CreateConstantDynamicExpression(string code, DynValue constant)
		{
			this.CheckScriptOwnership(constant);

			return new DynamicExpression(this, code, constant);
		}

		/// <summary>
		/// Gets an execution context exposing only partial functionality, which should be used for
		/// those cases where the execution engine is not really running - for example for dynamic expression
		/// or calls from CLR to CLR callbacks
		/// </summary>
		/// <param name="func">The callback that gets the context, or null.</param>
		/// <param name="stackFrameIndex">While a debugger has stopped the script, the frame whose local variables a dynamic
		/// expression reads (<see cref="Debugging.WatchItem.FrameIndex"/>), or -1 for the innermost.</param>
		public ScriptExecutionContext CreateDynamicExecutionContext(CallbackFunction func = null, int stackFrameIndex = -1)
		{
			return new ScriptExecutionContext(m_MainProcessor, func, null, true, stackFrameIndex);
		}

		/// <summary>
		/// MoonSharp (like Lua itself) provides a registry, a predefined table that can be used by any CLR code to
		/// store whatever Lua values it needs to store.
		/// Any CLR code can store data into this table, but it should take care to choose keys
		/// that are different from those used by other libraries, to avoid collisions.
		/// Typically, you should use as key a string GUID, a string containing your library name, or a
		/// userdata with the address of a CLR object in your code.
		/// </summary>
		public Table Registry
		{
			get;
			private set;
		}

		/// <summary>
		/// Gets a banner string with copyright info, link to website, version, etc.
		/// </summary>
		public static string GetBanner(string subproduct = null)
		{
			subproduct = (subproduct != null) ? (subproduct + " ") : "";

			// Joined, not formatted: every start of a game waits for this.
			return string.Concat(new string[] { "MoonSharp ", subproduct, Script.VERSION, " [", Script.GlobalOptions.Platform.GetPlatformName(), "]", Environment.NewLine,
				"Copyright (C) 2014-2016 Marco Mastropaolo", Environment.NewLine, "http://www.moonsharp.org", Environment.NewLine });
		}

		Script IScriptPrivateResource.OwnerScript
		{
			get { return this; }
		}
	}
}
