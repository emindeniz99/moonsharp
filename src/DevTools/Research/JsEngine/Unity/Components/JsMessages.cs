using System;
using UnityEngine;

namespace JsEngine
{
	/// <summary>
	/// A component beside a <see cref="JsBehaviour"/> that passes messages of Unity on to its script. Unity makes and sends a collision for each component that has a method
	/// for it, so JsBehaviour has none, and only a script that has the method gets a component for it. JsPhysics and JsPhysics2D are made with it, in assemblies of their own:
	/// a game that does not add them keeps nothing of Unity's physics for scripts.
	/// </summary>
	public abstract class JsMessages : MonoBehaviour
	{
		JsBehaviour m_Owner;
		internal JsMessages Next; // of the same JsBehaviour

		/// <summary>Adds a component of this kind for the script of a component. It goes when the script ends.</summary>
		public static T Add<T>(JsBehaviour to) where T : JsMessages
		{
			var m = to.gameObject.AddComponent<T>();
			m.hideFlags = HideFlags.HideInInspector;
			m.m_Owner = to;
			m.Next = to.Messages;
			to.Messages = m;
			return m;
		}

		internal void Remove()
		{
			m_Owner = null;
			Destroy(this);
		}

		/// <summary>Calls the method, if there is one. An error of the script is in the Console, and does not reach Unity.</summary>
		protected void Send<T>(Action<T> method, T argument) where T : class
		{
			if (m_Owner == null)
			{
				Destroy(this); // Instantiate copied it with the object; the copy of JsBehaviour adds its own
				return;
			}

			try
			{
				if (method != null)
					method(argument);
			}
			catch (JsException e)
			{
				JsGame.Report(e, m_Owner);
			}
		}
	}
}
