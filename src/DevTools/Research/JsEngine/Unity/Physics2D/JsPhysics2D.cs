using System;
using UnityEngine;

[assembly: JsEngine.JsExport(typeof(Action<Collision2D>), typeof(Action<Collider2D>))]
[assembly: JsEngine.JsExport(typeof(Collision2D), Only = new[] { nameof(Collision2D.gameObject), nameof(Collision2D.transform), nameof(Collision2D.collider), nameof(Collision2D.relativeVelocity) })]
[assembly: JsEngine.JsExport(typeof(Collider2D), Only = new[] { nameof(Collider2D.isTrigger) })]

namespace JsEngine
{
	/// <summary>
	/// Sends Unity's collisions in 2D to scripts: a class can have onCollisionEnter2D(collision), onCollisionExit2D(collision), onTriggerEnter2D(other) and onTriggerExit2D(other).
	/// <c>JsGame.Add(JsPhysics2D.AddTo)</c> once, before the first script runs.
	/// </summary>
	public static class JsPhysics2D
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
			var hit = script.To<Action<Collision2D>>("onCollisionEnter2D");
			var parted = script.To<Action<Collision2D>>("onCollisionExit2D");
			var entered = script.To<Action<Collider2D>>("onTriggerEnter2D");
			var left = script.To<Action<Collider2D>>("onTriggerExit2D");

			if (hit != null || parted != null)
			{
				var m = JsMessages.Add<JsCollisions2D>(to);
				m.Enter = hit;
				m.Exit = parted;
			}

			if (entered != null || left != null)
			{
				var m = JsMessages.Add<JsTriggers2D>(to);
				m.Enter = entered;
				m.Exit = left;
			}
		}
	}

	[AddComponentMenu("")]
	sealed class JsCollisions2D : JsMessages
	{
		internal Action<Collision2D> Enter, Exit;
		void OnCollisionEnter2D(Collision2D collision) { Send(Enter, collision); }
		void OnCollisionExit2D(Collision2D collision) { Send(Exit, collision); }
	}

	[AddComponentMenu("")]
	sealed class JsTriggers2D : JsMessages
	{
		internal Action<Collider2D> Enter, Exit;
		void OnTriggerEnter2D(Collider2D other) { Send(Enter, other); }
		void OnTriggerExit2D(Collider2D other) { Send(Exit, other); }
	}
}
