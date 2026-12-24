#if (UNITY_EDITOR || DEVELOPMENT_BUILD) && !MOONSHARP_NO_REFLECTION_WARNING
using System;
using MoonSharp.Interpreter.Compatibility;

namespace MoonSharp.Interpreter.Interop.UserDataRegistries
{
	/// <summary>
	/// Says once, in Unity's Console, that scripts reach a type through reflection where that is slow: in a
	/// development build with IL2CPP, and in play mode when the project builds with IL2CPP.
	/// </summary>
	internal static class ReflectionWarning
	{
#if UNITY_EDITOR
		private static bool s_Pending;

		// The Editor itself never has ENABLE_IL2CPP. PlayerSettings answers on the main thread only, so not in Registered.
		[UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void PlaySessionStarts()
		{
			s_Pending = UnityEditor.PlayerSettings.GetScriptingBackend(UnityEditor.Build.NamedBuildTarget.FromBuildTargetGroup(
				UnityEditor.EditorUserBuildSettings.selectedBuildTargetGroup)) == UnityEditor.ScriptingImplementation.IL2CPP;
		}
#elif ENABLE_IL2CPP
		private static bool s_Pending = true;
#else
		private static bool s_Pending = false;
#endif

		/// <summary>Called for each type that gets a descriptor by reflection.</summary>
		internal static void Registered(Type type, InteropAccessMode accessMode)
		{
			// The interpreter's own types by their namespace: its sources may be compiled into the game's assembly.
			// Generated code reaches an array in the same way.
			if (!s_Pending || type.IsArray || accessMode == InteropAccessMode.HideMembers || (type.Namespace ?? "").StartsWith("MoonSharp.Interpreter", StringComparison.Ordinal))
				return;

			s_Pending = false;
			bool marked = Framework.Do.GetCustomAttributes(type, typeof(MoonSharpUserDataAttribute), false).Length > 0;

			UnityEngine.Debug.LogWarning("MoonSharp: scripts reach " + type + " through reflection. Generated bindings are much faster on a device. "
				+ (marked ? "The type has [MoonSharpUserData], but" : "Mark it with [MoonSharpUserData], or list it in [assembly: MoonSharpUserDataTypes(typeof(...))] if it is not yours, and")
				+ " call MoonSharp.Generated.GeneratedUserData.RegisterAll() before anything else registers it. If C# does not know that name, the source generator did not run: the assembly"
				+ " must reference MoonSharp.Interpreter, and MoonSharp.SourceGenerator.dll in the package needs the label RoslynAnalyzer."
				+ " This is said once, for the first type; the scripting define MOONSHARP_NO_REFLECTION_WARNING turns it off.");
		}
	}
}
#endif
