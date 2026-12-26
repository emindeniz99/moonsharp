using System;
using UnityEngine;

[assembly: JsEngine.JsExport(typeof(Action), typeof(Action<float>), typeof(Action<bool>))]

namespace JsEngine
{
	/// <summary>
	/// Runs the class that a .js or .ts file exports as its default, <c>export default class Player extends JsBehaviour</c>: one object of it for each component. It is
	/// this component for the script, with <c>this.transform</c> and the like. <c>start()</c>, <c>update(seconds)</c>, <c>fixedUpdate(seconds)</c>, <c>lateUpdate(seconds)</c>, <c>onEnable()</c>, <c>onDisable()</c>, <c>onDestroy()</c> and <c>onApplicationPause(paused)</c> are called if the class has them,
	/// and with JsPhysics also <c>onCollisionEnter(collision)</c> and the like.
	/// </summary>
	[AddComponentMenu("Scripts/JavaScript")]
	[JsExport
#if UNITY_EDITOR || JS_EXPORT_TYPES
	(TypeScript = "start?(): void;\nupdate?(seconds: number): void;\nfixedUpdate?(seconds: number): void;\nlateUpdate?(seconds: number): void;\nonEnable?(): void;\nonDisable?(): void;\nonDestroy?(): void;\nonApplicationPause?(paused: boolean): void;")
#endif
	]
	public sealed partial class JsBehaviour : MonoBehaviour
	{
		[SerializeField, Tooltip("A .js or .ts file with a class: export default class Player extends JsBehaviour")] JsFile script;
		[SerializeField, Tooltip("Lets a code editor stop the scripts of the game at breakpoints, in the editor and in development builds. One component with it is enough.")] bool debugger = false;
		JsValue m_Module, m_Class, m_Instance; // m_Class: of the instance, or for one that is still to come
		Action m_Enable, m_Disable, m_Destroy;
		internal Action StartOnce;
#if ENABLE_PROFILER
		internal Unity.Profiling.ProfilerMarker Marker;
#endif
		internal Action<float> UpdateEach, FixedEach, LateEach;
		internal Action<bool> Paused;
		internal JsMessages Messages;
		internal JsValue Controller; // of this.destroyed, once a script has asked for it
		[NonSerialized] internal bool IsWaiting; // for the end of the file, which has an await at its top
		[NonSerialized] internal bool IsOn, IsGone; // enabled, and destroyed: JsRunner does not ask Unity for each object in each frame
		[NonSerialized] bool m_IsOpen;
		const int MostFailures = 100;
		int m_Failures, m_FailedIn; // frames with an error, one after the other, and the last one

		// How many of each the game had when this object was made.
		[NonSerialized] int m_Updates, m_FixedUpdates, m_LateUpdates;
		[NonSerialized] internal bool IsOnTrial; // one of the first scripts after JsGame.Start
		internal bool HadUpdate { get { return JsGame.Updates > m_Updates; } }
		internal bool HadFixedUpdate { get { return JsGame.FixedUpdates > m_FixedUpdates; } }
		internal bool HadLateUpdate { get { return JsGame.LateUpdates > m_LateUpdates; } }
		internal bool IsStillToRun(bool hasTime) { return IsWaiting || !HadUpdate || !HadLateUpdate || hasTime && !HadFixedUpdate; }

		// A mistake keeps it from having an object.
		internal bool HasFailedToBegin { get { return script != null && m_Instance.IsNullish && !IsWaiting; } }

		/// <summary>Adds a component that runs this class of a script, without a file: <c>JsBehaviour.Create(o, JsGame.Engine.Run("Enemy"))</c>.</summary>
		[JsHidden]
		public static JsBehaviour Create(GameObject to, JsValue type)
		{
			var b = to.AddComponent<JsBehaviour>();
			b.m_Class = type;

			if (b.m_IsOpen) // else in Awake, when Unity activates the object
				b.Begin();

			return b;
		}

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
		public JsValue Instance { get { return m_Instance; } }

		void Awake() { Open(); }

		void OnEnable()
		{
#if UNITY_EDITOR
			// Unity compiled C# in play mode: there is no Awake then, and the engine is gone.
			if (!m_IsOpen)
				JsGame.AddAll();
#endif
			Open();
			IsOn = true;
			Call(m_Enable);
		}

		void OnDisable()
		{
			IsOn = false;
			Call(m_Disable);
		}

		void OnDestroy()
		{
			IsGone = true;
			JsGame.HasGone = true;
			End();
		}

		void Open()
		{
			if (m_IsOpen)
				return;

			m_IsOpen = true;
			JsGame.Behaviours.Add(this);
			Begin();
		}

		internal void Begin()
		{
			if (script == null && m_Class.IsNullish)
				return;

			IsOnTrial = JsGame.IsTrying;
			SetBeginning();

			try
			{
				if (script != null)
					m_Module = JsGame.Import(script);

				IsWaiting = true;
			}
			catch (JsException e)
			{
				JsGame.Report(e, this);
				return;
			}

			Make();
		}

		// The object, as soon as the file has run to its end.
		internal void Make()
		{
			try
			{
				JsValue type = m_Class, exports;

				if (script != null)
				{
					if (!m_Module.TryGetResult(out exports))
						return;

					type = exports.Get("default");
				}

				IsWaiting = false;
				SetBeginning();
				m_Instance = JsGame.Make(this, type, script != null ? script.Path : null);
				m_Class = type;
#if ENABLE_PROFILER
				string className = type.Get("name").ToString();
				Marker = new Unity.Profiling.ProfilerMarker(Unity.Profiling.ProfilerCategory.Scripts, className != "default" && className.Length > 0 || script == null ? className : script.name);
#endif
				StartOnce = m_Instance.To<Action>("start");
				Bind();
			}
			catch (Exception e)
			{
				IsWaiting = false;
				JsGame.Report(e, this);
				return;
			}

			if (StartOnce != null)
				JsGame.Starting.Add(this);

			if (IsOn)
				Call(m_Enable);
		}

		void SetBeginning()
		{
			m_Updates = JsGame.Updates;
			m_FixedUpdates = JsGame.FixedUpdates;
			m_LateUpdates = JsGame.LateUpdates;
		}

		void Bind()
		{
			UpdateEach = m_Instance.To<Action<float>>("update");
			FixedEach = m_Instance.To<Action<float>>("fixedUpdate");
			LateEach = m_Instance.To<Action<float>>("lateUpdate");
			m_Enable = m_Instance.To<Action>("onEnable");
			m_Disable = m_Instance.To<Action>("onDisable");
			m_Destroy = m_Instance.To<Action>("onDestroy");
			Paused = m_Instance.To<Action<bool>>("onApplicationPause");
			JsGame.FindMessages(this, m_Instance);
		}

#if UNITY_EDITOR
		// Its file or one that this imports has new code. Methods can be new or gone, and one that had a mistake can begin. False: its object is of another class now.
		internal bool TakeNewCode()
		{
			if (HasFailedToBegin)
			{
				Begin();
				return true;
			}

			if (IsWaiting || m_Instance.IsNullish)
				return true;

			JsValue exports;

			if (script != null && m_Module.TryGetResult(out exports) && !exports.Get("default").Equals(m_Class))
				return false;

			RemoveMessages();
			m_Failures = 0;
			Bind();
			return true;
		}
#endif

		void RemoveMessages()
		{
			for (; !ReferenceEquals(Messages, null); Messages = Messages.Next)
				Messages.Remove();
		}

		// The script's end: its last calls, and nothing of it stays.
		internal void End()
		{
			if (IsOn)
				Call(m_Disable);

			Call(m_Destroy);
			JsGame.EndWaits(this);
			Forget();
		}

		internal void Forget()
		{
			m_Module = m_Instance = m_Class = default(JsValue);
			StartOnce = m_Enable = m_Disable = m_Destroy = null;
			UpdateEach = FixedEach = LateEach = null;
			Paused = null;
			RemoveMessages();
			Controller = default(JsValue);
			IsWaiting = false;
			m_Failures = 0;
		}

		// update and the like failed.
		internal void Failed(JsException e, int frame, bool isFirst)
		{
			JsGame.Report(e, this, isFirst);
			m_Failures = frame - m_FailedIn <= 1 ? m_Failures + 1 : 1;
			m_FailedIn = frame;

			if (m_Failures < MostFailures)
				return;

			UpdateEach = FixedEach = LateEach = null;
			Debug.LogError((script != null ? script.Path : "a script") + ": update() of " + name + " failed " + MostFailures + " times in a row and is not called any more, until a script changes", this);
		}

		// For what comes once.
		internal void Call(Action method)
		{
			if (method == null)
				return;

			try
			{
				method();
			}
			catch (JsException e)
			{
				JsGame.Report(e, this);
			}
		}
	}
}
