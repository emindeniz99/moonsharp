using System;
using UnityEngine;

[assembly: JsEngine.JsExport(typeof(Action<Collision>), typeof(Action<Collider>))]
[assembly: JsEngine.JsExport(typeof(Collision), Only = new[] { nameof(Collision.gameObject), nameof(Collision.transform), nameof(Collision.collider), nameof(Collision.relativeVelocity) })]
[assembly: JsEngine.JsExport(typeof(Collider), Only = new[] { nameof(Collider.enabled), nameof(Collider.isTrigger) })]

namespace JsEngine
{
	/// <summary>
	/// Sends Unity's collisions to scripts: a class can have onCollisionEnter(collision), onCollisionExit(collision), onTriggerEnter(other) and onTriggerExit(other).
	/// <c>JsGame.Add(JsPhysics.AddTo)</c> once, before the first script runs.
	/// </summary>
	public static class JsPhysics
	{
		/// <summary>For JsGame.Add.</summary>
		public static void AddTo(Engine engine)
		{
			JsExports.AddTo(engine);
			JsGame.AddMessages(Find);
		}

		// Adds the components for the methods that the script has.
		static void Find(JsBehaviour to, JsValue script)
		{
			var hit = script.To<Action<Collision>>("onCollisionEnter");
			var parted = script.To<Action<Collision>>("onCollisionExit");
			var entered = script.To<Action<Collider>>("onTriggerEnter");
			var left = script.To<Action<Collider>>("onTriggerExit");

			if (hit != null || parted != null)
			{
				var m = JsMessages.Add<JsCollisions>(to);
				m.Enter = hit;
				m.Exit = parted;
			}

			if (entered != null || left != null)
			{
				var m = JsMessages.Add<JsTriggers>(to);
				m.Enter = entered;
				m.Exit = left;
			}
		}
	}

	[AddComponentMenu("")]
	sealed class JsCollisions : JsMessages
	{
		internal Action<Collision> Enter, Exit;
		void OnCollisionEnter(Collision collision) { Send(Enter, collision); }
		void OnCollisionExit(Collision collision) { Send(Exit, collision); }
	}

	[AddComponentMenu("")]
	sealed class JsTriggers : JsMessages
	{
		internal Action<Collider> Enter, Exit;
		void OnTriggerEnter(Collider other) { Send(Enter, other); }
		void OnTriggerExit(Collider other) { Send(Exit, other); }
	}
}
