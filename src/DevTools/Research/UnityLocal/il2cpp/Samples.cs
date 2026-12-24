// The samples of the Unity package as a player plays them, on ../../../../TestRunners/PhoneCheck/UnityStub.cs. The same
// checks as src/TestRunners/UnitySamplesCheck, without those that need the editor. README.md says how to build it.
// app FOLDER_OF_THE_SAMPLES
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using MoonSharp.Interpreter;
using MoonSharp.Samples;
using UnityEngine;

static class Program
{
	static readonly StringWriter s_Console = new StringWriter();
	static readonly TextWriter s_Out = Console.Out;
	static int s_Checks, s_Failed;

	static int Main(string[] args)
	{
		CultureInfo.DefaultThreadCurrentCulture = Thread.CurrentThread.CurrentCulture = new CultureInfo("tr-TR");
		Console.SetOut(s_Console);

		var first = Add<FirstScript>();
		first.luaFile = Asset(args[0], "FirstScript/first-script.lua");
		Send(first, "Start");
		Shown("first: start", "Hello from Lua\n");
		Time.deltaTime = 0.5f;
		for (int i = 0; i < 16; i++)
			Send(first, "Update");
		Shown("first: two rounds", "Once around\nOnce around\n");
		Check("first: turned", "720", first.transform.Turned.ToString());

		first = Add<FirstScript>();
		first.luaFile = new TextAsset("function update()\n  local a = nothing.here\nend") { name = "broken" };
		Send(first, "Start");
		Send(first, "Update");
		Send(first, "Update");
		Begins("first: error in update, once", "error: broken.lua:(2,");

		var rules = Add<GameRules>();
		rules.rules = Asset(args[0], "GameRules/game-rules.lua");
		Send(rules, "Start");
		Check("rules: start", "Wave 1, 0 gold\nSlime: 10 HP", Draw(rules, "Hit"));
		Draw(rules, "Hit");
		Check("rules: next wave", "Wave 2, 2 gold\nKnight: 30 HP", Draw(rules, null));
		Shown("rules: the event", "Slime is gone, 2 gold\n");

		rules = Add<GameRules>();
		rules.rules = new TextAsset("x = = 1");
		Send(rules, "Start");
		Begins("rules: syntax error", "error: game-rules.lua:(1,");

		UpdatesCheck.Run(Path.Combine(args[0], "ScriptUpdates"), s_Console, Check);

		var players = Add<PlayerScripts>();
		players.example = Asset(args[0], "PlayerScripts/player-script.lua");
		players.milliseconds = 60000;
		Send(players, "Start");
		Answer("players: the example", players, null, "fib(4) = 3\nfib(8) = 21\nfib(12) = 144\nfib(16) = 987\nfib(20) = 6765\nFinished.");
		Answer("players: instructions", players, "Endless loop", "Stopped: it ran more than 5000000 instructions.");
		players.milliseconds = 1;
		Answer("players: time", players, "Endless loop", "Stopped: it ran longer than 1 ms.");
		players.milliseconds = 60000;
		players.instructions = int.MaxValue;
		Answer("players: memory", players, "Too much memory", "Error: script:(2,", "not enough memory");
		Answer("players: a mistake", players, "Mistake", "one\nError: script:(2,", "(a nil value)");
		Answer("players: no files", players, "Files", "nil\tnil\tnil\tnil\nFinished.");
		Shown("players: the console", "");

		Console.SetOut(s_Out);
		Console.WriteLine((s_Failed == 0 ? "SAMPLES_PASS: " : "SAMPLES_FAIL: " + s_Failed + " of ") + s_Checks + " checks");
		return s_Failed == 0 ? 0 : 1;
	}

	static T Add<T>() where T : MonoBehaviour, new()
	{
		return new GameObject().AddComponent<T>();
	}

	static TextAsset Asset(string folder, string file)
	{
		return new TextAsset(File.ReadAllText(Path.Combine(folder, file))) { name = Path.GetFileNameWithoutExtension(file) };
	}

	static void Send(MonoBehaviour sample, string message)
	{
		sample.GetType().GetMethod(message, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(sample, null);
	}

	// The labels before a click has its effect.
	static string Draw(MonoBehaviour sample, string pressed)
	{
		GUILayout.PressedButton = pressed;
		GUILayout.Drawn.Clear();
		Send(sample, "OnGUI");
		GUILayout.PressedButton = null;
		return string.Join("\n", GUILayout.Drawn.ToArray());
	}

	static void Answer(string what, PlayerScripts sample, string example, string begins, string contains = "")
	{
		if (example != null)
			Draw(sample, example);

		Draw(sample, "Run");
		string answer = Draw(sample, null);
		Check(what, begins, answer.Substring(0, Math.Min(answer.Length, begins.Length)));
		Check(what + ": " + contains, "True", answer.Contains(contains).ToString());
	}

	static void Shown(string what, string expected)
	{
		Check(what, expected, s_Console.ToString());
		s_Console.GetStringBuilder().Clear();
	}

	// One message in the Console that begins with this.
	static void Begins(string what, string expected)
	{
		string text = s_Console.ToString().TrimEnd();
		Check(what, expected, text.Contains('\n') ? text : text.Substring(0, Math.Min(text.Length, expected.Length)));
		s_Console.GetStringBuilder().Clear();
	}

	static void Check(string what, string expected, string actual)
	{
		s_Checks++;

		if (expected == actual)
			return;

		s_Failed++;
		s_Out.WriteLine("WRONG " + what + ": expected\n  " + expected + "\ngot\n  " + actual);
	}
}
