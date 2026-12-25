using System;

namespace MoonSharp.Interpreter.Interop
{
	/// <summary>
	/// Which members of the classes of a game engine scripts do not see. Only names, because the source
	/// generator compiles this file too: it has symbols where the descriptors have reflection.
	/// </summary>
	internal static class EngineMemberNames
	{
		/// <summary>
		/// Whether classes of the namespace belong to an engine.
		/// </summary>
		internal static bool IsEngine(string ns)
		{
			return ns != null && (IsIn(ns, "UnityEngine") || IsIn(ns, "Godot"));
		}

		private static bool IsIn(string ns, string engine)
		{
			return ns.StartsWith(engine, StringComparison.Ordinal) && (ns.Length == engine.Length || ns[engine.Length] == '.');
		}

		/// <summary>
		/// Whether a method reaches a member of C# by a name that the caller passes as text, also a private one. Through it
		/// a script would reach what nobody registered. CancelInvoke(string) and StopCoroutine(string) only stop what
		/// CancelInvoke() and StopAllCoroutines() stop too, and GetComponent(string) gives an object that needs a
		/// registered type like any other: these stay.
		/// </summary>
		/// <param name="declaring">The full name of the class that declares the method.</param>
		/// <param name="method">The name of the method.</param>
		internal static bool ReachesByName(string declaring, string method)
		{
			switch (declaring)
			{
				case "UnityEngine.GameObject":
				case "UnityEngine.Component":
					return method == "SendMessage" || method == "SendMessageUpwards" || method == "BroadcastMessage";
				case "UnityEngine.MonoBehaviour":
					return method == "Invoke" || method == "InvokeRepeating" || method == "StartCoroutine";
				case "Godot.GodotObject":
				case "Godot.Object": // Godot 3
					return method == "Call" || method == "Callv" || method == "CallDeferred" || method == "Get" || method == "GetIndexed"
						|| method == "Set" || method == "SetIndexed" || method == "SetDeferred" || method == "EmitSignal" || method == "Connect";
				case "Godot.Node":
					return method == "CallDeferredThreadGroup" || method == "CallThreadSafe" || method == "SetDeferredThreadGroup"
						|| method == "SetThreadSafe" || method == "PropagateCall" || method.StartsWith("Rpc", StringComparison.Ordinal)
						|| method.StartsWith("Rset", StringComparison.Ordinal);
				case "Godot.SceneTree":
					return method == "CallGroup" || method == "CallGroupFlags" || method == "SetGroup" || method == "SetGroupFlags";
				case "Godot.Tween": // Node.CreateTween
					return method == "TweenProperty";
				case "Godot.MultiplayerApi": // Node.Multiplayer
					return method == "Rpc";
				case "Godot.TreeItem":
					return method == "CallRecursive";
				case "Godot.UndoRedo":
					return method == "AddDoProperty" || method == "AddUndoProperty";
				case "Godot.ClassDB":
				case "Godot.ClassDBInstance":
					return method == "ClassCallStatic" || method == "ClassGetProperty" || method == "ClassSetProperty";
				default:
					return false;
			}
		}

		/// <summary>
		/// Whether a parameter can hold the name: StartCoroutine(IEnumerator) has none.
		/// </summary>
		/// <param name="type">The full name of its type.</param>
		internal static bool IsName(string type)
		{
			return type == "System.String" || type == "Godot.StringName" || type == "Godot.NodePath";
		}

		/// <summary>
		/// Whether a static method is an operator, which belongs to the objects.
		/// </summary>
		internal static bool IsOperator(string method)
		{
			return method.StartsWith("op_", StringComparison.Ordinal);
		}
	}
}
