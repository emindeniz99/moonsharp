using System;
using UnityEngine;

[assembly: JsEngine.JsExport(typeof(Action), typeof(Action<float>))]
[assembly: JsEngine.JsExport(typeof(Behaviour), Only = new[] { nameof(Behaviour.enabled), nameof(Behaviour.isActiveAndEnabled) })]

namespace JsEngine.Unity
{
	/// <summary>
	/// A component whose behaviour is a class of a script: <c>class Player extends JsBehaviour { update(deltaTime) { .. } }</c>. Write the name of the class into the
	/// Inspector, or give a class to <see cref="JsLoop.Add"/>. The constructor of the script runs in Awake, where <c>this.transform</c> and <c>this.gameObject</c>
	/// are there already. <see cref="JsLoop"/> calls start, update, fixedUpdate and lateUpdate. After an error in one of them the component is switched off.
	/// </summary>
	[JsExport
#if UNITY_EDITOR || JS_EXPORT_TYPES
	(TypeScript = "start?(): void;\nupdate?(deltaTime: number): void;\nfixedUpdate?(deltaTime: number): void;\nlateUpdate?(deltaTime: number): void;\nonEnable?(): void;\nonDisable?(): void;\nonDestroy?(): void;")
#endif
	]
	[AddComponentMenu("JavaScript/Behaviour")]
	public partial class JsBehaviour : MonoBehaviour
	{
		[SerializeField, Tooltip("The name of a class that extends JsBehaviour, at the top of a script")]
		string scriptClass = "";

		internal Action StartOnce, Enabled, Disabled, Destroyed;
		internal Action<float> UpdateEach, FixedEach, LateEach;
		internal bool IsListed, IsOn; // in the list of the loop; enabled, so that the loop does not ask Unity in each frame
		JsLoop m_Loop;

		/// <summary>The object of the script, undefined as long as there is none: for a call of its other methods, <c>Script.To&lt;Action&gt;("jump")</c>.</summary>
		[JsHidden] public JsValue Script { get; private set; }

		void Awake()
		{
			if (string.IsNullOrEmpty(scriptClass))
				return;

			if (JsLoop.Main == null)
				Debug.LogError("There is no JsLoop yet for the script class " + scriptClass + ": call JsLoop.Create before this object is there", this);
			else
				JsLoop.Main.Attach(this, scriptClass);
		}

		// Its constructor has run.
		internal void Begin(JsLoop loop, JsValue script)
		{
			m_Loop = loop;
			Script = script;
			StartOnce = script.To<Action>("start");
			UpdateEach = script.To<Action<float>>("update");
			FixedEach = script.To<Action<float>>("fixedUpdate");
			LateEach = script.To<Action<float>>("lateUpdate");
			Enabled = script.To<Action>("onEnable");
			Disabled = script.To<Action>("onDisable");
			Destroyed = script.To<Action>("onDestroy");
		}

		internal void OnEnable()
		{
			if (m_Loop == null)
				return;

			IsOn = true;
			m_Loop.List(this);
			m_Loop.Call(this, Enabled);
		}

		void OnDisable()
		{
			IsOn = false;

			if (m_Loop != null)
				m_Loop.Call(this, Disabled);
		}

		void OnDestroy()
		{
			if (m_Loop != null)
				m_Loop.Call(this, Destroyed);

			m_Loop = null;
		}
	}
}
