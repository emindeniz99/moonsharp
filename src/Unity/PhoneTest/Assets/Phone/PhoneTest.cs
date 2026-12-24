// The phone test app (src/Unity/PhoneTest/PHONE.md): runs every PhoneCheck and the
// bench by itself, shows PASS or FAIL per check in large type, and writes the same
// lines to moonsharp-phone-result.txt and to the log. phone.py reads the file.
//
// Each check is written as RUNNING before it starts. When one ends the process,
// the next start of the app counts it as failed, leaves it out and runs the
// rest; the start after that runs all of them again.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace MoonSharp.PhoneTest
{
	public class PhoneTest : MonoBehaviour
	{
		const string FileName = "moonsharp-phone-result.txt";

		sealed class Row { public string Text; public Color Color; }

		static readonly Color Green = new Color(0.45f, 0.95f, 0.45f), Red = new Color(1f, 0.4f, 0.35f),
			White = Color.white;

		readonly List<Row> rows = new List<Row>();
		readonly List<string> lines = new List<string>();
		string title = "MoonSharp: running...";
		Color titleColor = Color.white;
		bool done, measuring;
		Vector2 scroll;
		GUIStyle big, small, button;

		static string ResultPath { get { return Path.Combine(Application.persistentDataPath, FileName); } }

		IEnumerator Start()
		{
			Screen.sleepTimeout = SleepTimeout.NeverSleep;
			Application.targetFrameRate = 60;
			float began = Time.realtimeSinceStartup;
			var view = gameObject.AddComponent<Camera>();   // clears the screen
			view.clearFlags = CameraClearFlags.SolidColor;
			view.backgroundColor = Color.black;

			string crashed = PreviousCrash();
			try { File.Delete(ResultPath); } catch (Exception) { }
			Line("MOONSHARP_PHONE_BUILD " + PhoneBuildInfo.Id);
			Line("MOONSHARP_PHONE_DEVICE " + Device());

			var checks = PhoneChecks.All();
			int passed = 0, failed = 0;
			for (int i = 0; i < checks.Count; i++)
			{
				if (checks[i].Name == crashed)
				{
					failed++;
					Show("FAIL " + crashed + ": the app ended during this check the last time (start it again to retry)", Red);
					continue;
				}
				title = "Running " + (i + 1) + " of " + checks.Count + "\n" + checks[i].Name;
				Line("RUNNING " + checks[i].Name);
				yield return null;
				yield return null;   // the title is on the screen before the check starts
				try
				{
					string detail = checks[i].Run();
					passed++;
					Show("PASS " + checks[i].Name + (detail == null ? "" : " (" + detail + ")"), Green);
				}
				catch (Exception e)
				{
					failed++;
					Show("FAIL " + checks[i].Name + ": " + OneLine(e.Message), Red);
					Debug.LogException(e);
				}
			}

			string before = PhoneDevice.Thermal();
			foreach (KeyValuePair<string, Func<IPhoneMeasure>> part in Measures())
			{
				IPhoneMeasure measure = null;
				string error = null;
				if (crashed == part.Key) error = "the app ended during it the last time (start it again to retry)";
				else
				{
					title = part.Key;
					Line("RUNNING " + part.Key);
					yield return null;
					try { measure = part.Value(); }
					catch (Exception e) { error = OneLine(e.Message); }
				}
				measuring = true; // OnGUI draws no more than the title
				while (measure != null && error == null)
				{
					title = measure.Progress;
					yield return null;
					try { if (!measure.Step()) break; }
					catch (Exception e) { error = OneLine(e.Message); }
				}
				measuring = false;
				if (error == null)
					foreach (string line in measure.Results()) Show(line, White);
				else
				{
					failed++;
					Show("FAIL " + part.Key + ": " + error, Red);
				}
			}
			Show("The app took " + Mathf.RoundToInt(Time.realtimeSinceStartup - began) + " seconds", White);
			Show("Thermal state before " + before + ", after " + PhoneDevice.Thermal() + "; " + PhoneDevice.Power(), White);

			string verdict = failed > 0 ? "FAIL" : "PASS";
			string counts = passed + " passed, " + failed + " failed";
			title = verdict + "\n" + counts + "\nstripping " + PhoneBuildInfo.Stripping + ", " + PhoneBuildInfo.Collector + "\n" + SystemInfo.deviceModel;
			titleColor = failed > 0 ? Red : Green;
			Line("MOONSHARP_PHONE_RESULT " + verdict + " " + counts + ", stripping " + PhoneBuildInfo.Stripping + ", " + PhoneBuildInfo.Collector + ", " + SystemInfo.deviceModel + ", build " + PhoneBuildInfo.Id);
			done = true;
		}

		// The speed and the frames of each engine; the first one also plays the game that is written with care.
		static List<KeyValuePair<string, Func<IPhoneMeasure>>> Measures()
		{
			var all = new List<KeyValuePair<string, Func<IPhoneMeasure>>>();
			foreach (PhoneEngine engine in PhoneEngine.All)
			{
				PhoneEngine e = engine;
				bool first = e == PhoneEngine.All[0];
				all.Add(new KeyValuePair<string, Func<IPhoneMeasure>>("Speed, " + e.Name, () => new PhoneBench(e)));
				all.Add(new KeyValuePair<string, Func<IPhoneMeasure>>("Frames, " + e.Name, () => new PhoneFrames(e, "normal", "as usual", first ? 600 : 300)));
				if (first)
					all.Add(new KeyValuePair<string, Func<IPhoneMeasure>>("Frames with care, " + e.Name, () => new PhoneFrames(e, "careful", "with care", 300)));
			}
			return all;
		}

		// The check the last run ended in without a result, or null.
		static string PreviousCrash()
		{
			try
			{
				if (!File.Exists(ResultPath)) return null;
				string running = null;
				foreach (var line in File.ReadAllLines(ResultPath))
				{
					if (line.StartsWith("RUNNING ", StringComparison.Ordinal)) running = line.Substring(8);
					if (line.StartsWith("MOONSHARP_PHONE_RESULT ", StringComparison.Ordinal)) running = null;
				}
				return running;
			}
			catch (Exception) { return null; }
		}

		string Device()
		{
			string pages;
			try { pages = (Environment.SystemPageSize / 1024) + " KB pages"; }
			catch (Exception) { pages = "page size unknown"; }
#if ENABLE_IL2CPP
			const string backend = "IL2CPP";
#else
			const string backend = "Mono";
#endif
			return SystemInfo.deviceModel + " | " + SystemInfo.operatingSystem + " | " + pages + " | Unity " + Application.unityVersion + " "
				+ backend + (Debug.isDebugBuild ? " Development" : " release") + " | stripping " + PhoneBuildInfo.Stripping + " | " + PhoneBuildInfo.Collector + " | MoonSharp " + MoonSharp.Interpreter.Script.VERSION
				+ " " + PhoneBuildInfo.Commit + " | screen " + Screen.width + "x" + Screen.height + ", " + SystemInfo.processorCount + " cores";
		}

		static string OneLine(string text)
		{
			text = (text ?? "").Replace('\r', ' ').Replace('\n', ' ');
			return text.Length > 300 ? text.Substring(0, 300) + "..." : text;
		}

		void Show(string text, Color color)
		{
			rows.Add(new Row { Text = text, Color = color });
			Line(text);
		}

		void Line(string text)
		{
			lines.Add(text);
			Debug.Log(text.StartsWith("MOONSHARP_PHONE", StringComparison.Ordinal) ? text : "MOONSHARP_PHONE_LINE " + text);
			try { File.AppendAllText(ResultPath, text + "\n"); }
			catch (Exception e) { Debug.LogError("cannot write " + ResultPath + ": " + e.Message); }
		}

		void OnGUI()
		{
			if (big == null)
			{
				int size = Mathf.Max(18, Mathf.Min(Screen.width, Screen.height) / 30);
				small = new GUIStyle(GUI.skin.label) { fontSize = size, wordWrap = true };
				big = new GUIStyle(small) { fontSize = size * 2, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperCenter };
				button = new GUIStyle(GUI.skin.button) { fontSize = size * 3 / 2 };
			}
			// GUI counts from the top, the safe area from the bottom.
			Rect safe = Screen.safeArea;
			GUILayout.BeginArea(new Rect(safe.x + 16, Screen.height - safe.yMax + 16, safe.width - 32, safe.height - 32));
			big.normal.textColor = titleColor;
			GUILayout.Label(title, big);
			if (measuring)
			{
				GUILayout.EndArea();
				return;
			}
			if (done && GUILayout.Button("Copy the result", button, GUILayout.Height(button.fontSize * 2)))
				GUIUtility.systemCopyBuffer = string.Join("\n", lines.ToArray());
			if (done) GUILayout.Label("Photograph this screen, or paste the copied text into a message.", small);
			if (Event.current.type == EventType.MouseDrag) scroll.y += Event.current.delta.y;
			scroll = GUILayout.BeginScrollView(scroll);
			// What failed comes first.
			for (int pass = 0; pass < 2; pass++)
			{
				foreach (var row in rows)
				{
					if ((row.Color == Red) != (pass == 0)) continue;
					small.normal.textColor = row.Color;
					GUILayout.Label(row.Text, small);
				}
			}
			small.normal.textColor = White;
			GUILayout.EndScrollView();
			GUILayout.EndArea();
		}
	}

	// What the operating system says about heat and power, which change the bench.
	public static class PhoneDevice
	{
		static readonly string[] Ios = { "nominal", "fair", "serious", "critical" };
		static readonly string[] Android = { "none", "light", "moderate", "severe", "critical", "emergency", "shutdown" };

#if UNITY_IOS && !UNITY_EDITOR
		[System.Runtime.InteropServices.DllImport("__Internal")] static extern int moonsharpPhoneThermal();
		[System.Runtime.InteropServices.DllImport("__Internal")] static extern int moonsharpPhoneLowPower();
#endif

		static string Name(string[] names, int value)
		{
			return value >= 0 && value < names.Length ? names[value] : value.ToString();
		}

		public static string Thermal()
		{
#if UNITY_IOS && !UNITY_EDITOR
			return Name(Ios, moonsharpPhoneThermal());
#elif UNITY_ANDROID && !UNITY_EDITOR
			try { using (var power = PowerManager()) return Name(Android, power.Call<int>("getCurrentThermalStatus")); }
			catch (Exception) { return "unknown (Android 10 and later report it)"; }
#else
			return "unknown";
#endif
		}

		public static string Power()
		{
			string saver = "";
#if UNITY_IOS && !UNITY_EDITOR
			if (moonsharpPhoneLowPower() != 0) saver = ", LOW POWER MODE ON: the times are too long";
#elif UNITY_ANDROID && !UNITY_EDITOR
			try { using (var power = PowerManager()) if (power.Call<bool>("isPowerSaveMode")) saver = ", BATTERY SAVER ON: the times are too long"; }
			catch (Exception) { }
#endif
			return "battery " + Mathf.RoundToInt(SystemInfo.batteryLevel * 100) + "% " + SystemInfo.batteryStatus + saver;
		}

#if UNITY_ANDROID && !UNITY_EDITOR
		static AndroidJavaObject PowerManager()
		{
			using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
			using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
				return activity.Call<AndroidJavaObject>("getSystemService", "power");
		}
#endif
	}
}
