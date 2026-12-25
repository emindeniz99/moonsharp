using System;
using System.IO;
using System.Linq;
using System.Reflection;
using MoonSharp.Interpreter;
using UnityEditor;
using UnityEngine;

namespace MoonSharp.LuaCats
{
	/// <summary>
	/// Marks the method that makes the game's script, for MoonSharp > Generate LuaCATS Definitions and MoonSharp > List What Scripts Reach: static, without
	/// parameters, returning a <see cref="Script"/> with its types registered and its globals set. One in the project, in
	/// code of the editor (a folder called Editor), so that nothing of it is in the game.
	/// </summary>
	[AttributeUsage(AttributeTargets.Method)]
	public sealed class LuaCatsScriptAttribute : Attribute
	{
	}

	/// <summary>
	/// The menu item. It writes LuaTypes/ and, when there is none, .luarc.json, both beside Assets.
	/// </summary>
	public static class UnityMenu
	{
		const string Folder = "LuaTypes", Settings = ".luarc.json";

		/// <summary>
		/// Also for a build machine: <c>-batchmode -quit -executeMethod MoonSharp.LuaCats.UnityMenu.Generate</c>. An
		/// exception ends that with exit code 1.
		/// </summary>
		[MenuItem("MoonSharp/Generate LuaCATS Definitions")]
		public static void Generate()
		{
			LuaCatsResult result = LuaCatsGenerator.Generate(CreateScript());

			// The current folder of the editor is the project.
			result.WriteTo(Folder);

			foreach (string warning in result.Warnings)
				Debug.LogWarning("LuaCATS: " + warning);

			string settings = result.CreateLuarc(Folder);

			if (!File.Exists(Settings))
				File.WriteAllText(Settings, settings);
			else if (File.ReadAllText(Settings).Replace("\r\n", "\n") != settings)
				Debug.LogWarning(Settings + " is not changed, since it may have settings of yours. The definitions need these in it:\n" + settings);

			Debug.Log("Wrote " + result.Files.Count + " files to " + Path.GetFullPath(Folder));
		}

		/// <summary>
		/// Writes <see cref="ReachReport"/> to <c>LuaReach.txt</c> beside Assets, to keep in version control.
		/// </summary>
		[MenuItem("MoonSharp/List What Scripts Reach")]
		public static void Reach()
		{
			File.WriteAllText("LuaReach.txt", ReachReport.Create(CreateScript()));
			Debug.Log("Wrote " + Path.GetFullPath("LuaReach.txt") + ". Keep it in version control: a new line in it is something new that a script can call.");
		}

		static Script CreateScript()
		{
			MethodInfo[] methods = TypeCache.GetMethodsWithAttribute<LuaCatsScriptAttribute>().ToArray();
			string found = string.Join(", ", methods.Select(m => m.DeclaringType + "." + m.Name).ToArray());

			if (methods.Length != 1)
				throw new InvalidOperationException(methods.Length == 0
					? "Which script? Put [LuaCatsScript] on a static method without parameters that returns the Script of your game, in a folder called Editor."
					: "[LuaCatsScript] is for one method, and there are " + methods.Length + ": " + found);

			MethodInfo method = methods[0];

			if (!method.IsStatic || method.GetParameters().Length > 0 || !typeof(Script).IsAssignableFrom(method.ReturnType))
				throw new InvalidOperationException(found + " must be static, without parameters, and return a Script");

			try
			{
				return (Script)method.Invoke(null, null);
			}
			catch (TargetInvocationException ex)
			{
				throw new InvalidOperationException(found + " failed: " + ex.InnerException.Message, ex.InnerException);
			}
		}
	}
}
