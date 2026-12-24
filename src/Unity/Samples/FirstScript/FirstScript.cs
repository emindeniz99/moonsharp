using System;
using MoonSharp.Interpreter;
using UnityEngine;

// IL2CPP: the source generator of the package writes the bindings of the types named here and of those marked with
// [MoonSharpUserData] while Unity compiles. Nothing is generated while the game runs, so this works in every player.
[assembly: MoonSharpUserDataTypes(typeof(Action<float>))]

namespace MoonSharp.Samples
{
	/// <summary>
	/// Runs first-script.lua. Add this to a cube and press Play: the cube turns, and the Console shows what the
	/// script prints.
	/// </summary>
	public class FirstScript : MonoBehaviour
	{
		public TextAsset luaFile;

		Action<float> update;

		void Start()
		{
			MoonSharp.Generated.GeneratedUserData.RegisterAll();

			Script script = CreateScript(new Turner(transform));

			try
			{
				script.DoString(luaFile.text, null, luaFile.name + ".lua");

				// As a delegate, so that a call makes no garbage.
				DynValue function = script.Globals.Get("update");
				if (function.Type == DataType.Function)
					update = function.Function.ToDelegate<Action<float>>();
			}
			catch (InterpreterException e)
			{
				Debug.LogError(e.DecoratedMessage, this);
			}
		}

		/// <summary>A script with all that it can use. The definitions for lua-language-server are made from it too.</summary>
		public static Script CreateScript(Turner turner)
		{
			var script = new Script();
			script.Globals["turner"] = turner;
			return script;
		}

		void Update()
		{
			if (update == null)
				return;

			try
			{
				update(Time.deltaTime);
			}
			catch (InterpreterException e)
			{
				Debug.LogError(e.DecoratedMessage, this);
				update = null; // once is enough, not in every frame
			}
		}

#if UNITY_EDITOR
		// Unity calls this when you add the component.
		void Reset()
		{
			string path = UnityEditor.AssetDatabase.GetAssetPath(UnityEditor.MonoScript.FromMonoBehaviour(this));
			luaFile = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(path.Replace("FirstScript.cs", "first-script.lua"));
		}
#endif
	}

	/// <summary>What the script can do: the public members of this class and nothing else of the game.</summary>
	[MoonSharpUserData]
	public class Turner
	{
		readonly Transform transform;

		[MoonSharpHidden]
		public Turner(Transform transform)
		{
			this.transform = transform;
		}

		public void Turn(float degrees)
		{
			transform.Rotate(0, degrees, 0);
		}
	}
}
