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
			JsGame.Tick();
#if UNITY_EDITOR
			if (Time.realtimeSinceStartup < m_NextLook)
				return;

			m_NextLook = Time.realtimeSinceStartup + 0.5f;

			if (JsGame.HaveFilesChanged())
				JsGame.Restart();
#endif
		}

		void OnDestroy() { JsGame.End(); }
	}
}
