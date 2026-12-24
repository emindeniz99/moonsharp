using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading;
using UnityEngine;

namespace MoonSharp.PhoneCheck
{
	/// <summary>
	/// Runs the phone test app on the stubs: its Start coroutine frame by frame with OnGUI in between, as Unity
	/// does, three times. The second and the third find the file of an app that ended inside a check, and in the frames. check.py copies the
	/// scripts next to this program first.
	/// </summary>
	static class Program
	{
		static int Main()
		{
			// Decimal commas and the dotless i, as on a phone set to Turkish.
			CultureInfo.DefaultThreadCurrentCulture = Thread.CurrentThread.CurrentCulture = new CultureInfo("tr-TR");
			string file = Path.Combine(Application.persistentDataPath, "moonsharp-phone-result.txt");
			Directory.CreateDirectory(Application.persistentDataPath);
			File.Delete(file);
			int checks = MoonSharp.PhoneTest.PhoneChecks.All().Count;
			bool ok = Start(file, "PASS", checks + " passed, 0 failed");
			File.WriteAllText(file, "MOONSHARP_PHONE_BUILD x\nRUNNING Scripts run\nPASS Scripts run\nRUNNING Deep recursion\n");
			ok &= Start(file, "FAIL", (checks - 1) + " passed, 1 failed");
			ok &= Array.IndexOf(File.ReadAllLines(file), "FAIL Deep recursion: the app ended during this check the last time (start it again to retry)") > 0;
			string frames = "Frames, " + MoonSharp.PhoneTest.PhoneEngine.All[0].Name;
			File.WriteAllText(file, "MOONSHARP_PHONE_BUILD x\nRUNNING " + frames + "\n");
			ok &= Start(file, "FAIL", checks + " passed, 1 failed");
			ok &= Array.IndexOf(File.ReadAllLines(file), "FAIL " + frames + ": the app ended during it the last time (start it again to retry)") > 0;
			Console.WriteLine(ok ? "MOONSHARP_PHONE_CHECK_PASS: " + checks + " checks" : "MOONSHARP_PHONE_CHECK_FAIL");
			return ok ? 0 : 1;
		}

		static bool Start(string file, string verdict, string counts)
		{
			GUILayout.Pressed = false;
			var app = new GameObject().AddComponent<MoonSharp.PhoneTest.PhoneTest>();
			const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic;
			MethodInfo draw = typeof(MoonSharp.PhoneTest.PhoneTest).GetMethod("OnGUI", any);
			var frames = (IEnumerator)typeof(MoonSharp.PhoneTest.PhoneTest).GetMethod("Start", any).Invoke(app, null);
			while (frames.MoveNext())
				draw.Invoke(app, null);
			GUILayout.Drawn.Clear();
			GUILayout.Pressed = true;
			draw.Invoke(app, null);

			string text = File.ReadAllText(file).TrimEnd('\n');
			string summary = "MOONSHARP_PHONE_RESULT " + verdict + " " + counts + ", ";
			return Check(GUILayout.Drawn[0].StartsWith(verdict + "\n" + counts + "\n", StringComparison.Ordinal), "the screen shows " + GUILayout.Drawn[0])
				& Check(GUILayout.Drawn[3].StartsWith(verdict + " ", StringComparison.Ordinal), "what failed is not first: " + GUILayout.Drawn[3])
				& Check(GUIUtility.systemCopyBuffer == text, "the copied text is not the file")
				& Check(text.Substring(text.LastIndexOf('\n') + 1).StartsWith(summary, StringComparison.Ordinal), "the last line is not " + summary);
		}

		static bool Check(bool ok, string problem)
		{
			if (!ok)
				Console.WriteLine("WRONG: " + problem);
			return ok;
		}
	}
}
