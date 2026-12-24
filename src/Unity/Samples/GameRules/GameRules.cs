using System;
using MoonSharp.Interpreter;
using UnityEngine;

// IL2CPP: the source generator of the package writes the bindings of the types named here and of those marked with
// [MoonSharpUserData] while Unity compiles. Nothing is generated while the game runs, so this works in every player.
[assembly: MoonSharpUserDataTypes(typeof(Action), typeof(Action<string>))]

namespace MoonSharp.Samples
{
	/// <summary>
	/// A game whose rules are in game-rules.lua. Add this to any object and press Play. In the Editor, save the file
	/// while the game plays to change the rules. A mistake in it shows with its line, and the game goes on.
	/// </summary>
	public class GameRules : MonoBehaviour
	{
		public TextAsset rules;

		event Action<string> Killed;

		readonly Game game = new Game { Wave = 1 };
		Action spawn, hit;
		Action<string> onKilled;
		string error = "";

		void Start()
		{
			MoonSharp.Generated.GeneratedUserData.RegisterAll();
			Load(rules.text);
			Try(spawn);
		}

		// The new rules replace the old ones only when all of them load. The state of the game is in C#, so it stays.
		void Load(string code)
		{
			Script script = CreateScript(game);

			try
			{
				script.DoString(code, null, "game-rules.lua");
				Action newSpawn = Find<Action>(script, "spawn"), newHit = Find<Action>(script, "hit");
				Action<string> newOnKilled = Find<Action<string>>(script, "on_killed");

				Killed -= onKilled;
				Killed += newOnKilled;
				spawn = newSpawn;
				hit = newHit;
				onKilled = newOnKilled;
				error = "";
			}
			catch (InterpreterException e)
			{
				Show(e);
			}
		}

		/// <summary>A script with all that it can use. The definitions for lua-language-server are made from it too.</summary>
		public static Script CreateScript(Game game)
		{
			var script = new Script();
			script.Globals["game"] = game;
			return script;
		}

		static T Find<T>(Script script, string name) where T : Delegate
		{
			DynValue function = script.Globals.Get(name);
			if (function.Type != DataType.Function)
				throw new ScriptRuntimeException("game-rules.lua has no function " + name);
			return function.Function.ToDelegate<T>();
		}

		// An error in the rules ends this call, not the game.
		void Try(Action action)
		{
			if (action == null)
				return;

			try
			{
				action();
			}
			catch (InterpreterException e)
			{
				Show(e);
			}
		}

		void Show(InterpreterException e)
		{
			// With the line, "game-rules.lua:(12,4-9): ...", unless the error is from C#, as in Find.
			error = e.DecoratedMessage ?? e.Message;
			Debug.LogError(error, this);
		}

		void Hit()
		{
			hit();

			if (game.EnemyHp > 0)
				return;

			if (Killed != null)
				Killed(game.EnemyName);
			game.Wave++;
			spawn();
		}

		void OnGUI()
		{
			GUILayout.Label("Wave " + game.Wave + ", " + game.Gold + " gold");
			GUILayout.Label(game.EnemyName + ": " + game.EnemyHp + " HP");

			if (hit != null && GUILayout.Button("Hit"))
				Try(Hit);

			if (error.Length > 0)
				GUILayout.Label("The rules have a mistake. " + error);
		}

#if UNITY_EDITOR
		DateTime loaded;

		// Reads the file itself, so that a change counts at once and not when Unity imports it.
		void Update()
		{
			string path = UnityEditor.AssetDatabase.GetAssetPath(rules);
			DateTime written = System.IO.File.GetLastWriteTimeUtc(path);

			if (loaded == default(DateTime))
				loaded = written;
			if (loaded == written)
				return;

			try
			{
				string code = System.IO.File.ReadAllText(path);
				loaded = written;
				Load(code);
			}
			catch (System.IO.IOException)
			{
				// The text editor still writes it: the next frame tries again.
			}
		}

		// Unity calls this when you add the component.
		void Reset()
		{
			string path = UnityEditor.AssetDatabase.GetAssetPath(UnityEditor.MonoScript.FromMonoBehaviour(this));
			rules = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(path.Replace("GameRules.cs", "game-rules.lua"));
		}
#endif
	}

	/// <summary>The state of the game, which the rules read and change.</summary>
	[MoonSharpUserData]
	public class Game
	{
		public int Wave { get; set; }
		public int Gold { get; set; }
		public string EnemyName { get; set; }
		public int EnemyHp { get; set; }
	}
}
