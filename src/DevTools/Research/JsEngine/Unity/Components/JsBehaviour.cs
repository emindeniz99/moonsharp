using System;
using UnityEngine;

namespace JsEngine
{
	/// <summary>
	/// Runs the class that a .js or .ts file exports as its default: one object of it for each component. The constructor gets this component, whose
	/// transform and gameObject the script can use. <c>start()</c>, <c>update(seconds)</c> and <c>onDestroy()</c> are called if the class has them.
	/// </summary>
	[AddComponentMenu("Scripts/JavaScript")]
	[JsExport]
	public sealed partial class JsBehaviour : MonoBehaviour
	{
		[SerializeField, Tooltip("A .js or .ts file with an export default class")] JsFile script;
		[SerializeField, Tooltip("Lets a code editor stop the scripts of the game at breakpoints, in the editor and in development builds. One component with it is enough.")] bool debugger = false;
		Engine m_Engine; // of the instance
		JsValue m_Module, m_Instance;
		bool m_IsWaiting, m_Updates;
		bool m_IsStarted; // Unity keeps it when it compiles C# in play mode
		[NonSerialized] bool m_IsOpen;
		const int MostFailures = 100;
		int m_Failures; // of update, one after the other

		/// <summary>The file. Setting another one ends the old script and starts the new one.</summary>
		[JsHidden]
		public JsFile Script
		{
			get { return script; }
			set
			{
				End();
				script = value;
				Begin();
			}
		}

		internal bool HasDebugger { get { return debugger; } }

		/// <summary>The object of the script's class, for C#: <c>behaviour.Instance.Invoke("hit", 5)</c>. Undefined if there is none.</summary>
		[JsHidden]
		public JsValue Instance { get { return m_Engine != null && m_Engine == JsGame.Current ? m_Instance : default(JsValue); } }

		void Awake() { Open(); }

		// Unity compiled C# in play mode: there is no Awake then, and the engine is gone.
		void OnEnable()
		{
#if UNITY_EDITOR
			if (!m_IsOpen)
				JsGame.AddAll();
#endif
			Open();
		}

		void Open()
		{
			if (m_IsOpen)
				return;

			m_IsOpen = true;
			JsGame.Behaviours.Add(this);
			Begin();
		}

		void Start()
		{
			m_IsStarted = true;
			Call("start");
		}

		void Update()
		{
			if (m_IsWaiting)
				Make();

			if (!m_Updates || m_Engine != JsGame.Current)
				return;

			try
			{
				m_Instance.Invoke("update", Time.deltaTime);
				m_Failures = 0;
			}
			catch (JsException e)
			{
				JsGame.Report(e, this);

				if (++m_Failures == MostFailures)
				{
					m_Updates = false;
					Debug.LogError(script.Path + ": update() of " + name + " failed " + MostFailures + " times in a row and is not called any more, until a script changes", this);
				}
			}
		}

		void OnDestroy()
		{
			JsGame.Behaviours.Remove(this);
			End();
		}

		internal void Begin()
		{
			if (script == null)
				return;

			try
			{
				m_Engine = JsGame.Engine;
				m_Module = JsGame.Import(script);
				m_IsWaiting = true;
			}
			catch (JsException e)
			{
				JsGame.Report(e, this);
				return;
			}

			Make();
		}

		// The object, as soon as the file has run to its end.
		void Make()
		{
			try
			{
				JsValue exports;

				if (m_Engine != JsGame.Current || !m_Module.TryGetResult(out exports))
					return;

				m_IsWaiting = false;
				JsValue made = exports.Get("default");

				if (made.Type != JsType.Function)
					throw new InvalidOperationException(script.Path + " has no `export default class`");

				m_Instance = m_Engine.Run("(C, self) => new C(self)", "JsBehaviour").Call(made, m_Engine.Export(this));
				m_Updates = m_Instance.Get("update").Type == JsType.Function;
			}
			catch (Exception e)
			{
				m_IsWaiting = false;
				JsGame.Report(e, this);
				return;
			}

			if (m_IsStarted)
				Call("start");
		}

		internal void End()
		{
			Call("onDestroy");
			m_Engine = null;
			m_Module = m_Instance = default(JsValue);
			m_IsWaiting = m_Updates = false;
			m_Failures = 0;
		}

		void Call(string name)
		{
			if (Instance.IsNullish)
				return;

			try
			{
				if (m_Instance.Get(name).Type == JsType.Function)
					m_Instance.Invoke(name);
			}
			catch (JsException e)
			{
				JsGame.Report(e, this);
			}
		}
	}
}
