using System;
using System.Collections.Generic;
using MoonSharp.Interpreter;
using UnityEngine;

// IL2CPP: the source generator of the package writes the bindings of the types named here and of those marked with
// [MoonSharpUserData] while Unity compiles. Nothing is generated while the game runs, so this works in every player.
[assembly: MoonSharpUserDataTypes(typeof(Action<float>))]

namespace MoonSharp.Samples
{
	/// <summary>
	/// Functions of a script that run over many frames: lamps.lua waits for seconds and for a condition, several
	/// of its functions run side by side, and the ones of a lamp end when the lamp is destroyed. Add this to any
	/// object and press Play. routines.lua does the waiting, in Lua; this class calls it once in each frame, and
	/// that call makes no garbage however many functions wait.
	/// </summary>
	public class Routines : MonoBehaviour
	{
		public TextAsset scheduler, luaFile;

		readonly Board board = new Board();
		readonly List<LampObject> lamps = new List<LampObject>();
		Script script;
		Action<float> update;
		DynValue start, stop;

		void Start()
		{
			MoonSharp.Generated.GeneratedUserData.RegisterAll();

			// The script and what it waits for live as long as this object: through a change of the scene too.
			DontDestroyOnLoad(gameObject);

			script = CreateScript(board);

			try
			{
				// routines.lua makes the table 'routines' and the functions wait and wait_until.
				script.DoString(scheduler.text, null, "routines.lua");
				Table routines = script.Globals.Get("routines").Table;
				routines["on_error"] = (Action<string>)(message => Debug.LogError(message, this));
				start = routines.Get("start");
				stop = routines.Get("stop");

				// As a delegate, so that the call of each frame makes no garbage.
				update = routines.Get("update").Function.ToDelegate<Action<float>>();

				script.DoString(luaFile.text, null, luaFile.name + ".lua");
			}
			catch (InterpreterException e)
			{
				update = null;
				Debug.LogError(e.DecoratedMessage ?? e.Message, this);
			}
		}

		/// <summary>A script with all that it can use. The definitions for lua-language-server are made from it too.</summary>
		public static Script CreateScript(Board board)
		{
			var script = new Script();
			script.Globals["board"] = board;
			return script;
		}

		// All functions that wait get their turn here, and only those whose time has come run.
		void Update()
		{
			if (update != null)
				update(Time.deltaTime);
		}

		/// <summary>Starts the function of the script with that name for an owner. It runs to its first wait.</summary>
		public void Run(string function, DynValue owner)
		{
			script.Call(start, script.Globals.Get(function), owner);
		}

		/// <summary>Ends the functions of an owner where they wait. They never run again.</summary>
		public void Stop(DynValue owner)
		{
			if (script != null)
				script.Call(stop, owner);
		}

		void OnGUI()
		{
			GUILayout.Label(board.Seconds + " s, " + board.Lamps + " lamps" + (board.Message.Length > 0 ? ": " + board.Message : ""));

			foreach (LampObject lamp in lamps)
				GUILayout.Label(lamp.Lamp.Name + (lamp.Lamp.On ? " is on" : " is off"));

			if (update == null)
				return;

			if (GUILayout.Button("Add a lamp"))
			{
				// An object of the scene: it goes with the scene, and its functions with it.
				LampObject lamp = new GameObject("Lamp").AddComponent<LampObject>();
				lamp.Begin(this, "Lamp " + (++board.Made), 0.5f * board.Made);
				lamps.Add(lamp);
				board.Lamps = lamps.Count;
				board.Newest = lamp.Lamp;
			}

			if (lamps.Count > 0 && GUILayout.Button("Remove a lamp"))
			{
				Destroy(lamps[0].gameObject);
				lamps.RemoveAt(0);
				board.Lamps = lamps.Count;
			}
		}

#if UNITY_EDITOR
		// Unity calls this when you add the component.
		void Reset()
		{
			string path = UnityEditor.AssetDatabase.GetAssetPath(UnityEditor.MonoScript.FromMonoBehaviour(this));
			scheduler = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(path.Replace("Routines.cs", "routines.lua"));
			luaFile = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(path.Replace("Routines.cs", "lamps.lua"));
		}
#endif
	}

	/// <summary>An object of the game with functions of the script that run for it, and end with it.</summary>
	public class LampObject : MonoBehaviour
	{
		public readonly Lamp Lamp = new Lamp();

		Routines routines;
		DynValue self;

		public void Begin(Routines runner, string name, float seconds)
		{
			routines = runner;
			Lamp.Name = name;
			Lamp.Seconds = seconds;

			// One value for the script, kept: it is the owner that Stop names again.
			self = UserData.Create(Lamp);
			routines.Run("blink", self);
		}

		// Destroyed by the game or with its scene: the script must not touch it again.
		void OnDestroy()
		{
			if (routines != null)
				routines.Stop(self);
		}
	}

	/// <summary>What the script sees of a lamp.</summary>
	[MoonSharpUserData]
	public class Lamp
	{
		public string Name { get; set; }
		public float Seconds { get; set; }
		public bool On { get; set; }
	}

	/// <summary>What the script sees of the game.</summary>
	[MoonSharpUserData]
	public class Board
	{
		public int Seconds { get; set; }
		public int Lamps { get; set; }
		public string Message { get; set; } = "";
		public Lamp Newest { get; set; }

		[MoonSharpHidden]
		public int Made;
	}
}
