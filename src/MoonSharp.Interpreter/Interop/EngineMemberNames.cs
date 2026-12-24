using System;

namespace MoonSharp.Interpreter.Interop
{
	/// <summary>
	/// Which inherited members of the classes of a game engine scripts do not see. Only names, because the source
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
		/// <param name="firstParameter">The full name of the type of its first parameter, or null to ask by name only.</param>
		internal static bool ReachesByName(string declaring, string method, string firstParameter)
		{
			if (firstParameter != null && firstParameter != "System.String" && firstParameter != "Godot.StringName" && firstParameter != "Godot.NodePath")
				return false;

			switch (declaring)
			{
				case "UnityEngine.Component":
					return method == "SendMessage" || method == "SendMessageUpwards" || method == "BroadcastMessage";
				case "UnityEngine.MonoBehaviour":
					return method == "Invoke" || method == "InvokeRepeating" || method == "StartCoroutine";
				case "Godot.GodotObject":
					return method == "Call" || method == "Callv" || method == "CallDeferred" || method == "Get" || method == "GetIndexed"
						|| method == "Set" || method == "SetIndexed" || method == "SetDeferred" || method == "EmitSignal";
				case "Godot.Node":
					return method == "CallDeferredThreadGroup" || method == "CallThreadSafe" || method == "SetDeferredThreadGroup"
						|| method == "SetThreadSafe" || method == "PropagateCall" || method == "Rpc" || method == "RpcId";
				default:
					return false;
			}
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
