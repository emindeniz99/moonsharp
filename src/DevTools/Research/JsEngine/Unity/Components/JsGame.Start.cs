using System;
using UnityEngine;

namespace JsEngine
{
	// Scripts that come after the game is in the store.
	public static partial class JsGame
	{
		static JsScripts s_Next;
		static Action<Exception> s_Done;
		static bool s_HasNext, s_IsOnTrial;
		internal static bool HadUpdate, HadFixedUpdate; // since the trial began
		static Exception s_Failure; // the first one of the trial

		/// <summary>The scripts of <see cref="Start"/> that run in place of the game's own, or null.</summary>
		public static JsScripts Scripts { get; private set; }

		/// <summary>
		/// Runs these files in place of those of the game with the same path. A mistake in the syntax of one of them is an exception here, and nothing has changed. Else all
		/// scripts start again with the next frame, as when a file changes in the editor: onDestroy(), a new object, start(). If a script fails until each has had its first
		/// update and fixedUpdate, the game's own scripts start again. done gets null when that time has gone well, and the error when not: keep the bytes for the next start
		/// of the game only after a null, so scripts that stop the game are not there again. null in place of scripts goes back to the game's own.
		/// </summary>
		public static void Start(JsScripts scripts, Action<Exception> done = null)
		{
			if (scripts != null)
				scripts.Check();

			Action<Exception> before = s_Done;
			s_Next = scripts;
			s_Done = done;

			// Nothing runs yet, so there is nothing to end.
			if (s_Engine == null)
			{
				Scripts = scripts;
				Try();
			}
			else
				s_HasNext = true;

			// Of two in one frame the later one counts. Last, since who hears this can call Start too.
			if (before != null)
				before(new OperationCanceledException("JsGame.Start was called again"));
		}

		static void Try()
		{
			s_IsOnTrial = true;
			HadUpdate = HadFixedUpdate = false;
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
			Exception error = Restart(Try);

			if (error == null)
				return;

			Scripts = before; // it did not begin: the scripts that ran go on
			Tell(error);
		}

		// After the last one.
		internal static void EndFrame()
		{
			if (!s_IsOnTrial)
				return;

			if (s_Failure == null)
			{
				// Without time there is no fixedUpdate. One that waits for something at its top has not begun.
				if (!HadUpdate || !HadFixedUpdate && Time.timeScale > 0 || Behaviours.Exists(b => b.IsWaiting))
					return;

				s_IsOnTrial = false;
				Tell(null);
				return;
			}

			Exception error = s_Failure;
			s_IsOnTrial = false;

			if (Scripts != null)
			{
				Debug.LogWarning("JavaScript: the scripts " + Scripts.Version + " failed in their first frame, so the game's own start again");
				Scripts = null;
				Restart(null);
			}

			Tell(error);
		}

		static void EndStart()
		{
			s_HasNext = s_IsOnTrial = false;
			s_Next = Scripts = null;
			s_Done = null;
			s_Failure = null;
		}
	}
}
