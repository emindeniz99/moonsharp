using System.Collections.Generic;
using UnityEngine;

namespace JsEngine
{
	/// <summary>
	/// Calls the scripts of all components in each frame, and then promises and timers. One loop costs less than an Update of each object, which Unity would have to call
	/// one by one. JsGame makes the object.
	/// </summary>
	[AddComponentMenu("")]
	[DefaultExecutionOrder(1000)] // after the C# of the same frame
	sealed class JsRunner : MonoBehaviour
	{
		enum Phase { Update, Fixed, Late }

#if UNITY_EDITOR
		float m_NextLook;
#endif

		int m_Frame;

		void Update()
		{
			// Unity compiled C# in play mode: the static fields are new, and there is a new object like this one.
			if (JsGame.Runner != this)
			{
				Destroy(gameObject);
				return;
			}

			m_Frame++;
			JsGame.BeginFrame();
			Begin();
			CallAll(Phase.Update, Time.deltaTime);
			JsGame.Tick();
			JsGame.Updates++;
#if UNITY_EDITOR
			if (Time.realtimeSinceStartup < m_NextLook)
				return;

			m_NextLook = Time.realtimeSinceStartup + 0.5f;

			JsGame.LookForChanges();
#endif
		}

		void FixedUpdate()
		{
			if (JsGame.Runner != this)
				return;

			Begin();
			CallAll(Phase.Fixed, Time.fixedDeltaTime);
			JsGame.FixedUpdates++;
		}

		void LateUpdate()
		{
			if (JsGame.Runner != this)
				return;

			CallAll(Phase.Late, Time.deltaTime);
			JsGame.LateUpdates++;
			JsGame.EndFrame();
		}

		// What comes before the first update of an object, and before its first fixedUpdate, whichever is first.
		void Begin()
		{
			List<JsBehaviour> all = JsGame.Behaviours, starting = JsGame.Starting;

			if (JsGame.HasGone)
			{
				all.RemoveAll(b => b.IsGone);
				JsGame.HasGone = false;
			}

			for (int k = 0; k < all.Count; k++)
				if (all[k].IsWaiting)
					all[k].Make();

			if (starting.Count == 0)
				return;

			// One that a script makes now has its turn in the next frame, and one that is not enabled waits.
			for (int k = 0, count = starting.Count; k < count; k++)
				if (starting[k].IsOn && starting[k].StartOnce != null)
				{
					System.Action start = starting[k].StartOnce;
					starting[k].StartOnce = null;
					starting[k].Call(start);
				}

			starting.RemoveAll(b => b.StartOnce == null);
		}

		void CallAll(Phase phase, float seconds)
		{
			List<JsBehaviour> all = JsGame.Behaviours;
			int k = 0, count = all.Count;
#if UNITY_EDITOR
			JsGame.IsUpdating = true;
#endif

			// The try stands around the loop, so that it is not entered for each object.
			while (k < count)
			{
				try
				{
					for (; k < count; k++)
					{
						JsBehaviour b = all[k];
						System.Action<float> method = phase == Phase.Update ? b.UpdateEach : phase == Phase.Fixed ? b.FixedEach : b.LateEach;

						if (method == null || !b.IsOn)
							continue;

						// The class of the script in Unity's Profiler. A release build has no such symbol.
#if ENABLE_PROFILER
						b.Marker.Begin();
#endif
						method(seconds);
#if ENABLE_PROFILER
						b.Marker.End();
#endif
					}
				}
				catch (JsException e)
				{
#if ENABLE_PROFILER
					all[k].Marker.End();
#endif
					JsBehaviour b = all[k++];
					b.Failed(e, m_Frame, phase == Phase.Update ? !b.HadUpdate : phase == Phase.Fixed ? !b.HadFixedUpdate : !b.HadLateUpdate);
				}
			}
#if UNITY_EDITOR
			JsGame.IsUpdating = false;
#endif
		}

		// A phone: true when the game goes to the background, false when it is back.
		void OnApplicationPause(bool paused)
		{
			if (JsGame.Runner != this)
				return;

			foreach (JsBehaviour b in JsGame.Behaviours.ToArray())
				if (b.IsOn && b.Paused != null)
					try
					{
						b.Paused(paused);
					}
					catch (JsException e)
					{
						JsGame.Report(e, b);
					}
		}

		// Before Unity destroys the objects of the scene, which it does in any order.
		void OnApplicationQuit()
		{
			foreach (JsBehaviour b in JsGame.Behaviours.ToArray())
				b.End();
		}

		void OnDestroy()
		{
			if (JsGame.Runner == this)
				JsGame.End();
		}
	}
}
