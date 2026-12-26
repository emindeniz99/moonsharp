using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("JsEngine.Editor")]

namespace JsEngine
{
	/// <summary>
	/// The one engine that all <see cref="JsBehaviour"/> of a game share. It starts when somebody needs it, runs promises and timers once per frame, and shows
	/// errors and console.log in Unity's Console. In the editor it takes new code when a script file changes.
	/// </summary>
	public static partial class JsGame
	{
		static readonly List<Action<Engine>> s_Exports = new List<Action<Engine>> { UnityTypes.AddTo };
		static readonly Dictionary<string, string> s_Code = new Dictionary<string, string>(); // of the assets, by path
		internal static readonly List<JsBehaviour> Behaviours = new List<JsBehaviour>(), Starting = new List<JsBehaviour>(); // Starting: with a start() that is still to come
		internal static bool HasGone; // one of them was destroyed; JsRunner takes it out between two frames
		static Engine s_Engine;
		static JsValue s_Extends;
#if JSENGINE_PACKAGES
		static readonly JsPackages s_Packages = new JsPackages(HasPackageFile, ReadPackageFile); // JsGame.Packages.cs
#endif
		internal static JsRunner Runner;

		/// <summary>
		/// What the engine is like: 2 seconds for one call from C#, so that an endless loop does not freeze the editor, and 256 MB. Change it before the first script
		/// starts. Console, UnhandledError and ModuleLoader have a function already.
		/// </summary>
		public static EngineOptions Options { get; } = new EngineOptions
		{
			TimeLimitMs = 2000, MemoryLimit = 256 * 1024 * 1024, Console = Log, UnhandledError = e => { if (!IsGone(e)) Report(e, null); }, ModuleLoader = Load,
			Libraries =
			{
				JsLibrary.TypedArrays, JsLibrary.BigIntegers, // nothing without their ticks
#if JSENGINE_TEMPORAL // a tick in Project Settings > JavaScript Engine; a module that is added here is in all games with its tick
				JsTemporal.Library,
#endif
#if JSENGINE_INTL
				JsIntl.Library, // English; what a game adds later, JsIntl.For(locale, files), takes its place
#endif
#if JSENGINE_SOURCEMAPS
				JsSourceMaps.Library,
#endif
#if JSENGINE_ATOMICS
				JsAtomics.Library,
#endif
#if JSENGINE_DETERMINISTICMATH
				JsDeterministicMath.Library,
#endif
#if JSENGINE_JSX
				JsJsx.Library,
#endif
#if JSENGINE_PACKAGES
				s_Packages.Library,
#endif
			}
		};

		/// <summary>The engine. When the scripts start again it is another one, so ask each time.</summary>
		public static Engine Engine
		{
			get
			{
				if (s_Engine == null)
				{
					s_Engine = NewEngine();
					StartDebugger();

					if (Runner == null && Application.isPlaying)
					{
						var o = new GameObject("JavaScript");
						UnityEngine.Object.DontDestroyOnLoad(o);
						Runner = o.AddComponent<JsRunner>();
					}
				}

				return s_Engine;
			}
		}

		/// <summary>
		/// Does something with the engine, now or as soon as there is one, and again with each later one. Mostly <c>JsGame.Add(JsExports.AddTo)</c>, which gives the
		/// classes with [JsExport] of the calling assembly to the scripts: once, before the first script runs. The same function is not added twice.
		/// </summary>
		public static void Add(Action<Engine> exports)
		{
			if (exports == null)
				throw new ArgumentNullException(nameof(exports));

			if (s_Exports.Contains(exports))
				return;

			s_Exports.Add(exports);

			if (s_Engine != null)
				exports(s_Engine);
		}

		/// <summary>Runs a file, if it has not run yet, and gives the object with its exports. A promise of that, if the file has an await at its top.</summary>
		public static JsValue Import(JsFile file)
		{
			if (file == null)
				throw new ArgumentNullException(nameof(file));

			return Import(Engine, file);
		}

		static JsValue Import(Engine engine, JsFile file)
		{
			foreach (JsFile.Module m in file.m_Modules)
				s_Code[m.Path] = m.Code;

			return engine.Import(file.Path);
		}

		const string NoConstructor = "Remove the constructor and use `this`, which is the component: this.transform";

		// The script's object for a component. file: where the class comes from.
		internal static JsValue Make(JsBehaviour b, JsValue type, string file)
		{
			if (s_Extends.IsNullish)
				s_Extends = Engine.Run("C => typeof C === 'function' && C.prototype instanceof JsBehaviour", "JsBehaviour");

			bool hasArguments = type.Type == JsType.Function && type.Get("length").AsNumber() > 0;

			if (s_Extends.Call(type).AsBoolean())
				return !hasArguments ? Engine.Attach(b, type) : throw new InvalidOperationException((file ?? "the script") + ": a constructor gets no arguments. " + NoConstructor);

			string name = type.Type == JsType.Function ? type.Get("name").ToString() : "", line = "class " + (name == "" || name == "default" ? "MyScript" : name) + " extends JsBehaviour {";
			throw new InvalidOperationException((file != null ? file + " needs this line: export default " + line : "the script of a component is a class with this line: " + line) + (hasArguments ? " .. } " + NoConstructor : ""));
		}

		static readonly List<Action<JsBehaviour, JsValue>> s_Messages = new List<Action<JsBehaviour, JsValue>>();

		/// <summary>
		/// For messages of Unity that JsBehaviour does not send: find gets each new script object with its component, and adds a <see cref="JsMessages"/> if the script has a
		/// method for it. Once, before the first script runs.
		/// </summary>
		public static void AddMessages(Action<JsBehaviour, JsValue> find)
		{
			if (find == null)
				throw new ArgumentNullException(nameof(find));

			if (!s_Messages.Contains(find))
				s_Messages.Add(find);
		}

		internal static void FindMessages(JsBehaviour b, JsValue script)
		{
			foreach (Action<JsBehaviour, JsValue> find in s_Messages)
				find(b, script);

#if UNITY_EDITOR
			if (!ReferenceEquals(b.Messages, null))
				return;

			foreach (string name in new[] { "onCollisionEnter", "onCollisionExit", "onTriggerEnter", "onTriggerExit" })
				foreach (string end in new[] { "", "2D" })
					if (script.Get(name + end).Type == JsType.Function)
					{
						Debug.LogWarning("JavaScript: " + name + end + "() of a script is never called. Scripts get collisions with one line of C#: JsGame.Add(JsPhysics" + end + ".AddTo);", b);
						return;
					}
#endif
		}

		static Engine NewEngine()
		{
#if UNITY_EDITOR
			Options.HotReload = true;
#endif
#if JSENGINE_PACKAGES
			FindPackages();
#endif
			var engine = new Engine(Options);

			foreach (Action<Engine> add in s_Exports)
				add(engine);

			AddWaits(engine);
#if UNITY_EDITOR
			engine.Registry.Copied = Hint;
			engine.Used.ReloadsWhole = true;
#endif
			return engine;
		}

		const int DebuggerPort = 4711;

		// If a component has the switch, also one that is not awake yet: the engine writes down what the debugger needs only while it reads the scripts.
		static void StartDebugger()
		{
			if (!Array.Exists(Resources.FindObjectsOfTypeAll<JsBehaviour>(), b => b.HasDebugger))
				return;

			int port;

			try
			{
				port = s_Engine.StartDebugger(DebuggerPort);
			}
			catch (NotSupportedException e)
			{
				Debug.LogWarning("JavaScript: a component has the switch Debugger, but " + e.Message);
				return;
			}
			catch (System.Net.Sockets.SocketException)
			{
				port = s_Engine.StartDebugger(); // another game has it
			}

			Debug.Log("JavaScript: a code editor can connect to port " + port + " of this device");
		}

		static JsSource Load(string specifier, string importer)
		{
#if UNITY_EDITOR
			if (specifier.EndsWith(".map", StringComparison.Ordinal))
				return ReadMap(ModulePaths.For(specifier, importer)[0]);
#endif
			foreach (string path in ModulePaths.For(specifier, importer))
			{
				string code;
				JsSource source = Scripts != null ? Scripts.Find(path) : null;

				if (source != null)
					return source;

#if UNITY_EDITOR
				if (ReadFile(path, out code))
					return new JsSource(path, code);
#endif
				if (s_Code.TryGetValue(path, out code))
					return new JsSource(path, code);
			}

			return null;
		}

		static void Log(ConsoleLevel level, string text)
		{
#if UNITY_EDITOR
			text = JsError.WithLinks(text);
#endif
			Debug.LogFormat(level == ConsoleLevel.Error ? LogType.Error : level == ConsoleLevel.Warn ? LogType.Warning : LogType.Log, LogOption.NoStacktrace, null, "{0}", text);
		}

		static readonly Dictionary<string, int> s_Errors = new Dictionary<string, int>(); // by their place

		// An error of update() would come 60 times in a second: the first one from a place is shown whole, and then a line for 10, 100, 1000 ..
		internal static void Report(Exception e, JsBehaviour context) { Report(e, context, !ReferenceEquals(context, null) && !context.HadUpdate); }

		internal static void Report(Exception e, JsBehaviour context, bool isFirst)
		{
			Count(e, context, isFirst);
			var error = e as JsException;

			if (error != null && s_Engine != null)
				s_Engine.NoteError(error.Value);

			string place = error != null && error.Line > 0 ? error.FileName + ":" + error.Line + ":" + error.Column : e.Message;
			int count;
			s_Errors.TryGetValue(place, out count);
			s_Errors[place] = ++count;

			if (count == 1)
			{
				Debug.LogException(e, context);
#if UNITY_EDITOR
				string part = error != null && PartFor != null ? PartFor(error.ErrorText) : null;

				if (part != null)
					Debug.LogWarning("JavaScript: this game does not contain " + part + ". Project Settings > JavaScript Engine has a tick for it", context);
#endif
			}
			else if (IsPowerOfTen(count))
				Debug.LogError(count + " times: " + e.Message, context);
		}

#if UNITY_EDITOR
		internal static Func<string, string> PartFor; // the part of the language that an error is about and that is off, or null: Editor/JsModules.cs
#endif

		static bool IsPowerOfTen(int n)
		{
			while (n % 10 == 0)
				n /= 10;

			return n == 1;
		}

#if UNITY_EDITOR
		internal static bool IsUpdating; // JsRunner calls update, fixedUpdate and lateUpdate
		static bool s_HasHinted;

		static void Hint(string member)
		{
			if (!IsUpdating || s_HasHinted)
				return;

			s_HasHinted = true;
			string name = member.Substring(member.IndexOf('.') + 1);
			string stack = s_Engine.Used.ErrorFor(s_Engine.Used.NewError("")).ScriptStack;
			Log(ConsoleLevel.Log, "JavaScript: each read of " + member + " is a new object, and this one is in every frame. " + name + ".x, const { x, y } = .." + name + " and get" + char.ToUpperInvariant(name[0])
				+ name.Substring(1) + "(p), which writes into an object that you keep, make none. The editor says this once.\n" + stack.Substring(stack.IndexOf('\n') + 1));
		}
#endif

		// Another engine, or none.
		static void Use(Engine engine)
		{
			if (s_Engine != null)
				s_Engine.Dispose();

			s_Engine = engine;
			s_Extends = s_Gone = s_NewController = default(JsValue);
			s_Waits.Clear();
			Starting.Clear();
		}

		internal static void Tick()
		{
			try
			{
				LookAtWaits();

				if (s_Engine != null)
					s_Engine.Tick(Time.deltaTime);
			}
			catch (JsException e)
			{
				Report(e, null);
			}
		}

		// Also when play mode starts without a reload of the domain. Who gave exports stays, since Unity does not say who comes first here.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		internal static void End()
		{
			foreach (JsBehaviour b in Behaviours)
				b.Forget();

			Behaviours.Clear();
			Use(null);
			Runner = null;
			EndStart();
			s_Code.Clear();
			s_Errors.Clear();
#if UNITY_EDITOR
			s_HasHinted = false;
			s_Files.Clear();
			s_Wrong.Clear();
			s_Why = null;
#endif
		}

		// A new engine with the files of now. If one of them has a mistake, its error is shown and given back, and the old scripts go on. begins: before the first new one.
		internal static Exception Restart(Action begins)
		{
			Engine engine = null;
			s_Errors.Clear();

			try
			{
				engine = NewEngine();

				if (s_Engine != null)
					s_Engine.HandDebuggerTo(engine);

				foreach (JsBehaviour b in Behaviours)
					if (b.Script != null)
						try
						{
							Import(engine, b.Script);
						}
						catch (JsException) when (b.HasFailedToBegin) { } // as before, and Begin shows it
			}
			catch (Exception e)
			{
				Report(e, null);

				if (engine != null)
				{
					if (s_Engine != null)
						engine.HandDebuggerTo(s_Engine);

					engine.Dispose();
				}

				return e;
			}

			foreach (JsBehaviour b in Behaviours.ToArray())
				b.End();

			Use(engine);
			s_Failed.Clear();

			if (begins != null)
				begins();

			foreach (JsBehaviour b in Behaviours.ToArray())
				b.Begin();

			return null;
		}
	}
}
