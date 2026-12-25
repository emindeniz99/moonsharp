using UnityEngine;

namespace JsEngine
{
	// The object that gives JsGame its frames.
	[AddComponentMenu("")]
	[DefaultExecutionOrder(1000)] // after the scripts of the same frame
	sealed class JsRunner : MonoBehaviour
	{
#if UNITY_EDITOR
		float m_NextLook;
#endif

		void Update()
		{
			// Unity compiled C# in play mode: the static fields are new, and there is a new object like this one.
			if (JsGame.Runner != this)
			{
				Destroy(gameObject);
				return;
			}

			JsGame.Tick();
#if UNITY_EDITOR
			if (Time.realtimeSinceStartup < m_NextLook)
				return;

			m_NextLook = Time.realtimeSinceStartup + 0.5f;

			if (JsGame.HaveFilesChanged())
				JsGame.Restart();
#endif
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
