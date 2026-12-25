using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("JsEngine.Editor")]

namespace JsEngine
{
	/// <summary>
	/// The one engine that all <see cref="JsBehaviour"/> of a game share. It starts when somebody needs it, runs promises and timers once per frame, and shows
	/// errors and console.log in Unity's Console. In the editor it starts again when a script file changes.
	/// </summary>
	public static class JsGame
	{
		static readonly List<Action<Engine>> s_Exports = new List<Action<Engine>> { JsExports.AddTo };
		static readonly Dictionary<string, string> s_Code = new Dictionary<string, string>(); // of the assets, by path
		internal static readonly List<JsBehaviour> Behaviours = new List<JsBehaviour>(), Starting = new List<JsBehaviour>(); // Starting: with a start() that is still to come
		internal static bool HasGone; // one of them was destroyed; JsRunner takes it out between two frames
		static Engine s_Engine;
		static JsValue s_Extends, s_New;
		internal static JsRunner Runner;

		/// <summary>
		/// What the engine is like: 2 seconds for one call from C#, so that an endless loop does not freeze the editor, and 256 MB. Change it before the first script
		/// starts. Console, UnhandledError and ModuleLoader have a function already.
		/// </summary>
		public static EngineOptions Options { get; } = new EngineOptions
		{
			TimeLimitMs = 2000, MemoryLimit = 256 * 1024 * 1024, Console = Log, UnhandledError = Debug.LogException, ModuleLoader = Load, Libraries = { JsLibrary.TypedArrays }
		};

		/// <summary>The engine. After a change of a script file in the editor it is another one, so ask each time.</summary>
		public static Engine Engine
		{
			get
			{
				if (s_Engine == null)
				{
					s_Engine = NewEngine();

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

		// The script's object for a component.
		internal static JsValue Make(JsBehaviour b, JsValue type)
		{
			if (s_Extends.IsNullish)
			{
				s_Extends = Engine.Run("C => C.prototype instanceof JsBehaviour", "JsBehaviour");
				s_New = Engine.Run("(C, self) => new C(self)", "JsBehaviour");
			}

			return s_Extends.Call(type).AsBoolean() ? Engine.Attach(b, type) : s_New.Call(type, Engine.Export(b));
		}

		static Engine NewEngine()
		{
			var engine = new Engine(Options);

			foreach (Action<Engine> add in s_Exports)
				add(engine);

			return engine;
		}

		static JsSource Load(string specifier, string importer)
		{
			foreach (string path in ModulePaths.For(specifier, importer))
			{
				string code;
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

		// Another engine, or none.
		static void Use(Engine engine)
		{
			if (s_Engine != null)
				s_Engine.Dispose();

			s_Engine = engine;
			s_Extends = s_New = default(JsValue);
			Starting.Clear();
		}

		internal static void Tick()
		{
			try
			{
				if (s_Engine != null)
					s_Engine.Tick(Time.deltaTime);
			}
			catch (JsException e)
			{
				Debug.LogException(e);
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
			s_Code.Clear();
#if UNITY_EDITOR
			s_Files.Clear();
#endif
		}

#if UNITY_EDITOR
		// Unity compiled C# in play mode, and does not call again what gave the exports: takes those of all assemblies.
		internal static void AddAll()
		{
			foreach (System.Reflection.Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
			{
				Type type = assembly.IsDynamic || assembly == typeof(JsGame).Assembly ? null : assembly.GetType("JsEngine.JsExports");

				if (type != null)
					Add((Action<Engine>)Delegate.CreateDelegate(typeof(Action<Engine>), type.GetMethod("AddTo")));
			}
		}

		// ---- the editor reads the files themselves and looks for changes ----

		static readonly Dictionary<string, DateTime> s_Files = new Dictionary<string, DateTime>(); // also those that are not there yet

		static bool ReadFile(string path, out string code)
		{
			s_Files[path] = File.GetLastWriteTimeUtc(path);
			code = null;

			if (!File.Exists(path))
				return false;

			try
			{
				code = File.ReadAllText(path);
				return true;
			}
			catch (IOException)
			{
				s_Files.Remove(path); // somebody is writing it: the text of the asset now, and the new one in the next look
				s_Files[path] = default(DateTime);
				return false;
			}
		}

		internal static bool HaveFilesChanged()
		{
			foreach (KeyValuePair<string, DateTime> file in s_Files)
				if (File.GetLastWriteTimeUtc(file.Key) != file.Value)
					return true;

			return false;
		}

		// A new engine with the new files. If one of them has a mistake, its error is shown and the old scripts go on.
		internal static void Restart()
		{
			Engine engine = null;
			s_Files.Clear();

			try
			{
				engine = NewEngine();

				foreach (JsBehaviour b in Behaviours)
					if (b.Script != null)
						Import(engine, b.Script);
			}
			catch (Exception e)
			{
				Debug.LogException(e);

				if (engine != null)
					engine.Dispose();

				return;
			}

			foreach (JsBehaviour b in Behaviours.ToArray())
				b.End();

			Use(engine);

			foreach (JsBehaviour b in Behaviours.ToArray())
				b.Begin();

			Debug.Log("JavaScript: started again with the changed files");
		}
#endif
	}
}
