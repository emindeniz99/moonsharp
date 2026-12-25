using System;
using System.Collections.Generic;

namespace JsEngine
{
	/// <summary>What a new <see cref="Engine"/> is like.</summary>
	public sealed class EngineOptions
	{
		/// <summary>The most milliseconds that one call from C# may take, 0 for no limit, reading a script included. No try of a script catches it, and no catch of C# that the script called.</summary>
		public int TimeLimitMs { get; set; }

		/// <summary>The most bytes that scripts may hold at a time, 0 for no limit. What the standard library itself takes does not count.</summary>
		public long MemoryLimit { get; set; }

		/// <summary>Where console.log and the others go. Without it they do nothing.</summary>
		public Action<ConsoleLevel, string> Console { get; set; }

		/// <summary>
		/// Gets the errors that no caller sees: of a timer, and of a promise that was rejected and that nobody asks. Without it <see cref="Engine.Tick"/>
		/// throws them.
		/// </summary>
		public Action<JsException> UnhandledError { get; set; }

		/// <summary>
		/// Gives the module that a specifier such as "./enemy.js" means in the module with the name in the second argument, which is "" for
		/// <see cref="Engine.Import"/>. Null if there is none. Without it no script can import.
		/// </summary>
		public Func<string, string, JsSource> ModuleLoader { get; set; }

		/// <summary>
		/// For <see cref="Engine.Reload"/>: each module can get another text while its objects live. It costs time and memory for each function that a script
		/// makes, so it is for the editor and not for players.
		/// </summary>
		public bool HotReload { get; set; }

		/// <summary>
		/// Keeps the compiled code of scripts and modules between two starts of the game, so that a text is compiled only once: <see cref="JsCache.InFolder"/>. Without effect while a debugger or
		/// <see cref="HotReload"/> is on.
		/// </summary>
		public JsCache Cache { get; set; }

		/// <summary>The local time of Date: minutes east of Greenwich. 0 is UTC.</summary>
		public int TimeZoneMinutes { get; set; }

		/// <summary>The name of that time zone, which the text of a Date shows.</summary>
		public string TimeZoneName { get; set; } = "Coordinated Universal Time";

		/// <summary>Makes Math.random give the same numbers each time. Null: others in each engine.</summary>
		public long? RandomSeed { get; set; }

		/// <summary>The parts of the standard library that not every game needs. A part that no code names is not in the finished game.</summary>
		public IList<JsLibrary> Libraries { get; } = new List<JsLibrary>();
	}

	/// <summary>A part of the standard library for <see cref="EngineOptions.Libraries"/>.</summary>
	public sealed class JsLibrary
	{
		internal readonly Action<Runtime> Install;

		internal JsLibrary(Action<Runtime> install) { Install = install; }

		/// <summary>ArrayBuffer, DataView and the typed arrays such as Uint8Array.</summary>
		public static JsLibrary TypedArrays { get { return new JsLibrary(Library.Buffers.Install); } }

		/// <summary>Integers of any size: <c>BigInt</c>, and literals such as <c>10n</c>, which are a mistake in the syntax without it.</summary>
		public static JsLibrary BigIntegers { get { return new JsLibrary(Library.BigInts.Install); } }
	}

	/// <summary>The text of a module or its bytecode, from <see cref="EngineOptions.ModuleLoader"/>.</summary>
	public sealed class JsSource
	{
		/// <param name="name">One name for one module, such as its path. It comes back as the second argument of the loader; .ts at its end means TypeScript.</param>
		/// <param name="code">Its text.</param>
		public JsSource(string name, string code)
		{
			Name = name ?? throw new ArgumentNullException(nameof(name));
			Code = code ?? throw new ArgumentNullException(nameof(code));
		}

		/// <param name="name">One name for one module, as above. It need not be the one that it was compiled with.</param>
		/// <param name="bytecode">What <see cref="CompiledScript.Save"/> wrote. It must not change any more.</param>
		public JsSource(string name, byte[] bytecode)
		{
			Name = name ?? throw new ArgumentNullException(nameof(name));
			Bytecode = bytecode ?? throw new ArgumentNullException(nameof(bytecode));
			Loader = Engine.BytecodeLoader;
		}

		/// <summary>The name of the module.</summary>
		public string Name { get; }

		/// <summary>The text of the module, or null.</summary>
		public string Code { get; }

		/// <summary>The module as bytecode, or null.</summary>
		public byte[] Bytecode { get; }

		internal readonly BytecodeLoader Loader;
	}
}
