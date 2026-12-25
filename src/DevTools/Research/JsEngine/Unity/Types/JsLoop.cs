using System;
using System.Collections.Generic;
using UnityEngine;

namespace JsEngine.Unity
{
	/// <summary>
	/// Calls the scripts of all <see cref="JsBehaviour"/> once per frame, and then <see cref="Engine.Tick"/>. One loop costs less than an Update of each object, which
	/// Unity would have to call one by one. It owns the engine: when it is destroyed, the engine is disposed.
	/// </summary>
	[DisallowMultipleComponent]
	public sealed class JsLoop : MonoBehaviour
	{
		readonly List<JsBehaviour> m_All = new List<JsBehaviour>();
		readonly Dictionary<string, JsValue> m_Classes = new Dictionary<string, JsValue>();

		/// <summary>The loop for components that have the name of their class from the Inspector: the first one that was created and is still there.</summary>
		public static JsLoop Main { get; private set; }

		/// <summary>The engine of the scripts.</summary>
		public Engine Engine { get; private set; }

		/// <summary>
		/// Finds a class by the name in the Inspector. Without it, it is a class at the top of a script. With modules: <c>loop.FindClass = name => main.Get(name)</c>.
		/// </summary>
		public Func<string, JsValue> FindClass { get; set; }

		/// <summary>Makes an object with the loop, which stays when another scene is loaded. Call it after <see cref="UnityTypes.AddTo"/>.</summary>
		public static JsLoop Create(Engine engine)
		{
			if (engine == null)
				throw new ArgumentNullException(nameof(engine));

			var loop = new GameObject("JsLoop").AddComponent<JsLoop>();
			DontDestroyOnLoad(loop.gameObject);
			loop.Engine = engine;

			if (Main == null)
				Main = loop;

			return loop;
		}

		/// <summary>Adds a component whose behaviour is this class of a script.</summary>
		public JsBehaviour Add(GameObject to, JsValue type)
		{
			var b = to.AddComponent<JsBehaviour>();
			Attach(b, type);

			if (b.isActiveAndEnabled)
				b.OnEnable();

			return b;
		}

		internal void Attach(JsBehaviour b, string name)
		{
			try
			{
				JsValue type;

				if (!m_Classes.TryGetValue(name, out type))
					m_Classes[name] = type = FindClass != null ? FindClass(name) : Engine.Run(name);

				Attach(b, type);
			}
			catch (JsException e)
			{
				Debug.LogError("The script class " + name + ": " + e.Message, b);
			}
			catch (ArgumentException e)
			{
				Debug.LogError("The script class " + name + ": " + e.Message, b);
			}
		}

		void Attach(JsBehaviour b, JsValue type) { b.Begin(this, Engine.Attach(b, type)); }

		internal void List(JsBehaviour b)
		{
			if (!b.IsListed)
				m_All.Add(b);

			b.IsListed = true;
		}

		// For what comes once.
		internal void Call(JsBehaviour b, Action method)
		{
			if (method == null || Engine == null)
				return;

			try
			{
				method();
			}
			catch (JsException e)
			{
				Report(b, e);
			}
		}

		void Report(JsBehaviour b, JsException e) { Debug.LogError(e.Message + "\n" + e.ScriptStack, b); }

		void Update()
		{
			// One that a script makes now has its turn in the next frame.
			for (int k = 0, count = m_All.Count; k < count; k++)
				if (m_All[k].IsOn && m_All[k].StartOnce != null)
				{
					JsBehaviour b = m_All[k];
					Action start = b.StartOnce;
					b.StartOnce = null;
					Call(b, start);
				}

			CallAll(Phase.Update, Time.deltaTime);
			m_All.RemoveAll(s_IsOff);

			try
			{
				Engine.Tick(Time.deltaTime);
			}
			catch (JsException e)
			{
				Debug.LogError(e.Message + "\n" + e.ScriptStack, this);
			}
		}

		void FixedUpdate() { CallAll(Phase.Fixed, Time.fixedDeltaTime); }
		void LateUpdate() { CallAll(Phase.Late, Time.deltaTime); }

		// OnEnable brings it back.
		static readonly Predicate<JsBehaviour> s_IsOff = b =>
		{
			b.IsListed = b.IsOn;
			return !b.IsOn;
		};

		enum Phase { Update, Fixed, Late }

		void CallAll(Phase phase, float seconds)
		{
			int k = 0, count = m_All.Count;

			// The try stands around the loop, so that it is not entered for each object.
			while (k < count)
			{
				try
				{
					for (; k < count; k++)
					{
						JsBehaviour b = m_All[k];

						if (!b.IsOn)
							continue;

						Action<float> method = phase == Phase.Update ? b.UpdateEach : phase == Phase.Fixed ? b.FixedEach : b.LateEach;

						if (method != null)
							method(seconds);
					}
				}
				catch (JsException e)
				{
					JsBehaviour b = m_All[k++];
					Report(b, e);

					// Once is enough, and not in every frame.
					if (b != null) // not destroyed
						b.enabled = false;
				}
			}
		}

		void OnDestroy()
		{
			if (Main == this)
				Main = null;

			if (Engine != null)
				Engine.Dispose();

			Engine = null;
			m_All.Clear();
		}
	}
}
