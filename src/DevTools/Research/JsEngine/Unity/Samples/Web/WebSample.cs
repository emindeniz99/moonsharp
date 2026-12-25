using System;
using UnityEngine;

namespace JsEngine.Samples
{
	/// <summary>
	/// The parts of the web, such as URL, fetch and WebSocket, for the scripts of a game. Tick Web in Project Settings > JavaScript Engine, add this to an empty object and press Play:
	/// Resources/AskServer.js asks a server. The fields have the files of the parts: empty those that the game does not need, and they are not in it.
	/// </summary>
	[DefaultExecutionOrder(-1000)] // before the first script, which starts the engine
	public class WebSample : MonoBehaviour
	{
		[Tooltip("From Packages/JavaScript Engine/Modules/Web")]
		public JsFile DomException, Events, Url, Base64, Encoding, StructuredClone, Performance, Crypto, Fetch, WebSocket;

#if JSENGINE_WEB
		static bool s_IsAdded; // once for all scenes

		void Awake()
		{
			if (!s_IsAdded)
			{
				s_IsAdded = true;
				Add(DomException, JsWeb.DOMException);
				Add(Events, JsWeb.Events);
				Add(Url, JsWeb.Url);
				Add(Base64, JsWeb.Base64);
				Add(Encoding, JsWeb.Encoding);
				Add(StructuredClone, JsWeb.StructuredClone);
				Add(Performance, JsWeb.Performance);
				Add(Crypto, JsWeb.Crypto);
				Add(Fetch, text => JsWeb.Fetch(text, UnityNetwork.Send));
				Add(WebSocket, text => JsWeb.WebSocket(text, UnityNetwork.Connect));
			}

			gameObject.AddComponent<JsBehaviour>().Script = Resources.Load<JsFile>("AskServer");
		}

		static void Add(JsFile file, Func<Func<string>, JsLibrary> part)
		{
			if (file != null)
				JsGame.Options.Libraries.Add(part(() => file.Code));
		}
#else
		void Awake() { Debug.LogWarning("Project Settings > JavaScript Engine has a tick for Web, which this sample needs"); }
#endif

#if UNITY_EDITOR
		// Unity calls it when somebody adds the component.
		void Reset()
		{
			DomException = Part("dom-exception");
			Events = Part("events");
			Url = Part("url");
			Base64 = Part("base64");
			Encoding = Part("encoding");
			StructuredClone = Part("structured-clone");
			Performance = Part("performance");
			Crypto = Part("crypto");
			Fetch = Part("fetch");
			WebSocket = Part("websocket");
		}

		static JsFile Part(string name) { return UnityEditor.AssetDatabase.LoadAssetAtPath<JsFile>("Packages/org.moonsharp.jsengine/Modules/Web/" + name + ".js"); }
#endif
	}
}
