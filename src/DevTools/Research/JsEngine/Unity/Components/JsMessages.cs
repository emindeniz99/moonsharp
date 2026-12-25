using System;
using UnityEngine;

#if JSENGINE_PHYSICS
[assembly: JsEngine.JsExport(typeof(Action<Collision>), typeof(Action<Collider>))]
[assembly: JsEngine.JsExport(typeof(Collision), Only = new[] { nameof(Collision.gameObject), nameof(Collision.transform), nameof(Collision.collider), nameof(Collision.relativeVelocity) })]
[assembly: JsEngine.JsExport(typeof(Collider), Only = new[] { nameof(Collider.enabled), nameof(Collider.isTrigger) })]
#endif
#if JSENGINE_PHYSICS2D
[assembly: JsEngine.JsExport(typeof(Action<Collision2D>), typeof(Action<Collider2D>))]
[assembly: JsEngine.JsExport(typeof(Collision2D), Only = new[] { nameof(Collision2D.gameObject), nameof(Collision2D.transform), nameof(Collision2D.collider), nameof(Collision2D.relativeVelocity) })]
[assembly: JsEngine.JsExport(typeof(Collider2D), Only = new[] { nameof(Collider2D.isTrigger) })]
#endif

namespace JsEngine
{
	/// <summary>
	/// Unity makes and sends a collision for each component that has a method for it. So JsBehaviour has none of these methods, and a script's class that has one gets a
	/// component like this beside it. Physics is a module that a project can leave out: JsEngine.Unity.asmdef defines the symbols.
	/// </summary>
	abstract class JsMessages : MonoBehaviour
	{
		internal JsBehaviour Owner;
		internal JsMessages Next; // of the same JsBehaviour

		protected void Send<T>(Action<T> method, T argument) where T : class
		{
			if (Owner == null)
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
				JsGame.Report(e, Owner);
			}
		}

		/// <summary>Adds the components for the methods that the script has.</summary>
		internal static void Add(JsBehaviour to, JsValue script)
		{
#if JSENGINE_PHYSICS
			var hit = script.To<Action<Collision>>("onCollisionEnter");
			var parted = script.To<Action<Collision>>("onCollisionExit");
			var entered = script.To<Action<Collider>>("onTriggerEnter");
			var left = script.To<Action<Collider>>("onTriggerExit");

			if (hit != null || parted != null)
			{
				var m = Add<JsCollisions>(to);
				m.Enter = hit;
				m.Exit = parted;
			}

			if (entered != null || left != null)
			{
				var m = Add<JsTriggers>(to);
				m.Enter = entered;
				m.Exit = left;
			}
#endif
#if JSENGINE_PHYSICS2D
			var hit2D = script.To<Action<Collision2D>>("onCollisionEnter2D");
			var parted2D = script.To<Action<Collision2D>>("onCollisionExit2D");
			var entered2D = script.To<Action<Collider2D>>("onTriggerEnter2D");
			var left2D = script.To<Action<Collider2D>>("onTriggerExit2D");

			if (hit2D != null || parted2D != null)
			{
				var m = Add<JsCollisions2D>(to);
				m.Enter = hit2D;
				m.Exit = parted2D;
			}

			if (entered2D != null || left2D != null)
			{
				var m = Add<JsTriggers2D>(to);
				m.Enter = entered2D;
				m.Exit = left2D;
			}
#endif
		}

		static T Add<T>(JsBehaviour to) where T : JsMessages
		{
			var m = to.gameObject.AddComponent<T>();
			m.hideFlags = HideFlags.HideInInspector;
			m.Owner = to;
			m.Next = to.Messages;
			return (T)(to.Messages = m);
		}

#if UNITY_EDITOR || JS_EXPORT_TYPES
		internal const string TypeScript = ""
#if JSENGINE_PHYSICS
			+ "\nonCollisionEnter?(collision: Collision): void;\nonCollisionExit?(collision: Collision): void;\nonTriggerEnter?(other: Collider): void;\nonTriggerExit?(other: Collider): void;"
#endif
#if JSENGINE_PHYSICS2D
			+ "\nonCollisionEnter2D?(collision: Collision2D): void;\nonCollisionExit2D?(collision: Collision2D): void;\nonTriggerEnter2D?(other: Collider2D): void;\nonTriggerExit2D?(other: Collider2D): void;"
#endif
			;
#endif
	}

#if JSENGINE_PHYSICS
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
#endif

#if JSENGINE_PHYSICS2D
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
#endif
}
