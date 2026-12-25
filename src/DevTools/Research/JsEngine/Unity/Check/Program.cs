// Plays the sample of the package on stubs of Unity: imports its .ts files, runs five seconds of frames, and compares the Console and the turned cube.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using JsEngine.Samples;
using UnityEditor.AssetImporters;
using UnityEngine;

static class SampleCheck
{
	static int Main(string[] args)
	{
		string folder = Path.Combine(args[0], "Samples~", "FirstScript");
		TextWriter console = Console.Out;
		var output = new StringWriter();
		Console.SetOut(output);
		var sample = new GameObject("cube").AddComponent<FirstScript>();
		sample.game = Import(Path.Combine(folder, "game.ts"));
		sample.modules = new[] { Import(Path.Combine(folder, "turner.ts")) };
		Send(sample, "Start");
		Time.deltaTime = 0.25f;

		for (int frame = 0; frame < 20; frame++)
			Send(sample, "Update");

		Send(sample, "OnDestroy");
		float turned = sample.transform.Turned;

		// A module that is not there: one line in the Console, and no exception out of Unity's methods.
		TextAsset game = sample.game;
		sample = new GameObject("another").AddComponent<FirstScript>();
		sample.game = game;
		sample.modules = new TextAsset[0];
		Send(sample, "Start");
		Send(sample, "Update");
		Send(sample, "OnDestroy");
		Console.SetOut(console);

		string got = output.ToString().Replace("\r", ""), expected = "Hello from TypeScript\nOne second\nOnce around\nerror: Error: Cannot find module './turner.js' imported from game.ts\n";
		string[] claimed = typeof(JsEngine.Editor.ScriptImporter).GetCustomAttribute<ScriptedImporterAttribute>().fileExtensions;
		bool good = got == expected && turned == 450 && claimed.SequenceEqual(new[] { "ts", "mts", "mjs", "cjs" });
		Console.WriteLine(good ? "UNITY_PACKAGE_PASS" : "UNITY_PACKAGE_FAIL: turned " + turned + ", claimed " + string.Join(" ", claimed) + "\n" + got);
		return good ? 0 : 1;
	}

	static TextAsset Import(string path)
	{
		var context = new AssetImportContext(path);
		new JsEngine.Editor.ScriptImporter().OnImportAsset(context);
		return (TextAsset)context.mainObject;
	}

	static void Send(MonoBehaviour to, string message) { to.GetType().GetMethod(message, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(to, null); }
}
