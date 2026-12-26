using System;
using System.Collections.Generic;
using UnityEngine;

namespace JsEngine
{
	// Scripts that come after the game is in the store.
	public static partial class JsGame
	{
		static JsScripts s_Next;
		static Action<Exception> s_Done;
		static bool s_HasNext, s_IsOnTrial;
		internal static int Updates, FixedUpdates, LateUpdates; // how many this game had for all scripts
		static int s_TrialUpdates; // when the trial began
		static Exception s_Failure; // the first one of the trial that counts
		static string s_FailedFile;
		static readonly HashSet<string> s_Failed = new HashSet<string>(); // the files of scripts that had an error since they started
		static HashSet<string> s_FailedBefore; // those before the trial; null if no script ran before it

		// For who only reads files: with the modules that change what a file can have.
		internal static Runtime NewReader()
		{
			var r = new Runtime();
#if JSENGINE_JSX
			JsJsx.Library.Install(r);
#endif
			return r;
		}

		// The same for all files of a new version of the scripts.
		internal static void Check(JsScripts scripts)
		{
			Runtime r = NewReader();
			r.Cache = Options.HotReload ? null : Options.Cache?.Code; // what it has was read before
			Library.BigInts.Install(r); // a file that needs it and a game without it is found when it is imported
			scripts.Check(r);
		}

		/// <summary>The scripts of <see cref="Start"/> that run in place of the game's own, or null.</summary>
		public static JsScripts Scripts { get; private set; }

		/// <summary>
		/// Runs these files in place of those of the game with the same path. A mistake in the syntax of one of them is an exception here, and nothing has changed. Else all
		/// scripts start again with the next frame, and nothing is kept: onDestroy(), a new object, start(). If a script fails until each has had its first
		/// update and fixedUpdate, the game's own scripts start again; one that failed before too does not count. For scripts that the game has kept call it before the first
		/// script runs, in a static method with <c>[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]</c>. done gets null when that time has gone well, and the error when not: keep the bytes for the next start
		/// of the game only after a null, so scripts that stop the game are not there again. null in place of scripts goes back to the game's own.
		/// </summary>
		public static void Start(JsScripts scripts, Action<Exception> done = null)
		{
			if (scripts != null)
				Check(scripts);

			Action<Exception> before = s_Done;
			s_Next = scripts;
			s_Done = done;

			// No component has begun, so there is nothing to end.
			if (Behaviours.Count == 0 && (s_Engine == null || !s_Engine.Used.IsRunning))
			{
				Use(null);
				Scripts = scripts;
				s_FailedBefore = null;
				Try();
			}
			else
			{
				s_HasNext = true;

				if (Updates == 0)
					Debug.LogWarning("JavaScript: scripts of the build have begun before JsGame.Start. In a static method with [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)] it comes first");
			}

			// Of two in one frame the later one counts. Last, since who hears this can call Start too.
			if (before != null)
				before(new OperationCanceledException("JsGame.Start was called again"));
		}

		static void Try()
		{
			s_IsOnTrial = true;
			s_TrialUpdates = Updates;
			s_Failure = null;
		}

		static void Tell(Exception error)
		{
			Action<Exception> done = s_Done;
			s_Done = null;

			if (done != null)
				done(error);
		}

		// Before the first script of a frame.
		internal static void BeginFrame()
		{
			if (!s_HasNext)
				return;

			s_HasNext = s_IsOnTrial = false;
			JsScripts before = Scripts;
			Scripts = s_Next;
			s_FailedBefore = new HashSet<string>(s_Failed);
			Exception error = Restart(Try);

			if (error == null)
				return;

			// It did not begin: the scripts that ran go on, and what failed now is not theirs.
			Scripts = before;
			s_Failed.Clear();
			s_Failed.UnionWith(s_FailedBefore);
			Tell(error);
		}

		// After the last one.
		internal static void EndFrame()
		{
			if (!s_IsOnTrial)
				return;

			if (s_Failure == null)
			{
				// Without time there is no fixedUpdate.
				if (IsTrying || Behaviours.Exists(b => b.IsOnTrial && b.IsStillToRun(Time.timeScale > 0)))
					return;

				s_IsOnTrial = false;
				Tell(null);
				return;
			}

			Exception error = s_Failure;
			s_IsOnTrial = false;

			if (Scripts != null)
			{
				Debug.LogWarning("JavaScript: the scripts " + Scripts.Version + " are not used, and the game's own start again. " + s_FailedFile + " failed at its start: " + error.Message);
				Scripts = null;
				Restart(null);
			}

			Tell(error);
		}

		// The trial is for the first scripts, and those that these make before the first update is over.
		internal static bool IsTrying { get { return s_IsOnTrial && Updates == s_TrialUpdates; } }

		// An error of a script, or of a timer or a promise: then b is null. isFirst: the script has not yet had what failed.
		static void Count(Exception e, JsBehaviour b, bool isFirst)
		{
			var error = e as JsException;
			string file = b != null && b.Script != null ? b.Script.Path : error != null && error.FileName != null ? error.FileName : "a script";
			s_Failed.Add(file);

			if (!s_IsOnTrial || s_Failure != null || !(b != null ? b.IsOnTrial && isFirst : IsTrying))
				return;

			// It is not the fault of the new files if it failed with the ones before. When none ran before, a script counts if one of its files is another one now.
			if (Scripts != null && (s_FailedBefore != null ? s_FailedBefore.Contains(file) : !IsNew(file, b)))
				return;

			s_Failure = e;
			s_FailedFile = file;
		}

		static bool IsNew(string file, JsBehaviour b)
		{
			if (b != null && b.Script != null)
				return Array.Exists(b.Script.m_Modules, m => IsNew(m.Path, m.Code));

			string code;
			return !s_Code.TryGetValue(file, out code) || IsNew(file, code);
		}

		static bool IsNew(string path, string code)
		{
			string now;
			return Scripts.Files.TryGetValue(path, out now) && now != code;
		}

		static void EndStart()
		{
			s_HasNext = s_IsOnTrial = false;
			s_Next = Scripts = null;
			s_Done = null;
			s_Failure = null;
			s_FailedBefore = null;
			s_Failed.Clear();
			Updates = FixedUpdates = LateUpdates = 0;
		}
	}
}
