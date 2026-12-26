using UnityEngine;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
#endif

namespace JsEngine
{
	/// <summary>
	/// A console in the running game: a line of JavaScript or TypeScript runs in the engine of the game, and its result is shown, with what Unity logs. A button in the corner opens it, or the key left of 1; Escape closes it.
	/// It is there with the tick <c>Console in the running game</c> in Project Settings > JavaScript Engine, in the editor and in development builds. In a finished game this class does nothing.
	/// </summary>
	[AddComponentMenu("")]
	public sealed class JsConsole : MonoBehaviour
	{
		/// <summary>Whether it can be seen.</summary>
		public static bool IsOpen { get; set; }

		/// <summary>Whether the button in the corner is there. Without it a game opens the console itself: <see cref="IsOpen"/>.</summary>
		public static bool ShowsButton { get; set; } = true;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
		const int MostEntries = 200, MostText = 4000, MostHistory = 50, MostNames = 6;
		const string Field = "JsConsole.Line", Kept = "JsEngine.Console.History";

		sealed class Entry
		{
			public string Text;
			public Color Color;
		}

		static readonly Color s_Typed = new Color(0.6f, 0.8f, 1), s_Error = new Color(1, 0.5f, 0.45f), s_Warning = new Color(1, 0.85f, 0.4f), s_Log = new Color(0.8f, 0.8f, 0.8f);
		static readonly Regex s_Tags = new Regex("</?a[^>]*>");

		readonly List<Entry> m_Entries = new List<Entry>();
		readonly List<string> m_History = new List<string>();
		List<string> m_Names = new List<string>();
		string m_Line = "", m_Asked = "", m_LastError = "";
		int m_At, m_From; // m_At: in m_History; m_From: where the names begin in the line
		bool m_WasOpen, m_WasKey; // m_WasKey: its character is still to come
		Vector2 m_Scroll;
		GUIStyle m_Label, m_Input;

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
		static void Begin()
		{
			IsOpen = false;
			var o = new GameObject("JavaScript Console");
			DontDestroyOnLoad(o);
			o.AddComponent<JsConsole>();
		}

		void OnEnable()
		{
			m_History.Clear();
			m_History.AddRange(PlayerPrefs.GetString(Kept, "").Split(new[] { '\v' }, StringSplitOptions.RemoveEmptyEntries));
			m_At = m_History.Count;
			Application.logMessageReceived += Heard;
		}

		void OnDisable() { Application.logMessageReceived -= Heard; }

		void Heard(string message, string stack, LogType type)
		{
			bool isError = type != LogType.Log && type != LogType.Warning;
			string text = s_Tags.Replace(message, "");

			if (isError)
				m_LastError = text + "\n" + s_Tags.Replace(stack ?? "", "").TrimEnd();

			Add(text, isError ? s_Error : type == LogType.Warning ? s_Warning : s_Log);
		}

		void Add(string text, Color color)
		{
			// More than about 16,000 characters are too many for one label of Unity.
			m_Entries.Add(new Entry { Text = text.Length > MostText ? text.Substring(0, MostText) + " .." : text, Color = color });

			if (m_Entries.Count > MostEntries)
				m_Entries.RemoveAt(0);

			m_Scroll.y = float.MaxValue;
		}

		void Enter()
		{
			string line = m_Line.Trim();
			SetLine("");

			if (line.Length == 0)
				return;

			Add("> " + line, s_Typed);
			m_History.Remove(line);
			m_History.Add(line);

			if (m_History.Count > MostHistory)
				m_History.RemoveAt(0);

			m_At = m_History.Count;
			PlayerPrefs.SetString(Kept, string.Join("\v", m_History));
			JsGame.Engine.Console.Run(line, (text, isError) => Add(text, isError ? s_Error : Color.white));
		}

		void GoThroughHistory(int step)
		{
			m_At = Mathf.Clamp(m_At + step, 0, m_History.Count);
			SetLine(m_At < m_History.Count ? m_History[m_At] : "");
		}

		void SetLine(string line)
		{
			m_Line = m_Asked = line;
			m_Names.Clear();
		}

		void Take(string name) { SetLine(m_Line.Substring(0, Math.Min(m_From, m_Line.Length)) + name); }

		void OnGUI()
		{
			// Fingers and small screens: a line is about 4 mm high.
			float scale = Mathf.Max(1, Screen.dpi / 110);
			GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
			float width = Screen.width / scale, height = Screen.height / scale;
			GUI.depth = -1000;
			Event e = Event.current;

			if (e.type == EventType.KeyDown && e.keyCode == KeyCode.BackQuote && !IsOpen)
			{
				IsOpen = m_WasKey = true;
				e.Use();
			}

			if (!IsOpen)
			{
				m_WasOpen = false;

				if (ShowsButton && GUI.Button(new Rect(width - 34, 2, 32, 22), "JS"))
					IsOpen = true;

				return;
			}

			if (m_Label == null)
			{
				m_Label = new GUIStyle(GUI.skin.label) { wordWrap = true, richText = false };
				m_Input = new GUIStyle(GUI.skin.textField) { wordWrap = false };
			}

			// Before the field takes them.
			if (e.type == EventType.KeyDown && GUI.GetNameOfFocusedControl() == Field && TakeKey(e.keyCode, e.character))
				e.Use();

			// The upper half, since the keyboard of a phone has the lower one.
			var area = new Rect(0, 0, width, height / 2);
			GUI.Box(area, GUIContent.none);
			GUI.Box(area, GUIContent.none); // one is too pale over a bright game
			GUILayout.BeginArea(area);
			m_Scroll = GUILayout.BeginScrollView(m_Scroll);

			// The number of controls has to be the same in both passes of a frame: a line can log more.
			for (int k = 0, count = m_Entries.Count; k < count && k < m_Entries.Count; k++)
			{
				GUI.contentColor = m_Entries[k].Color;
				GUILayout.Label(m_Entries[k].Text, m_Label);
			}

			GUI.contentColor = Color.white;
			GUILayout.EndScrollView();
			GUILayout.BeginHorizontal();
			string taken = null;

			foreach (string name in m_Names)
				if (GUILayout.Button(name, GUILayout.ExpandWidth(false)))
					taken = name;

			GUILayout.EndHorizontal();
			GUILayout.BeginHorizontal();
			GUI.SetNextControlName(Field);
			m_Line = GUILayout.TextField(m_Line, m_Input, GUILayout.ExpandWidth(true));
			bool runs = GUILayout.Button("Run", GUILayout.ExpandWidth(false)), back = GUILayout.Button("<", GUILayout.ExpandWidth(false)), on = GUILayout.Button(">", GUILayout.ExpandWidth(false));
			bool error = GUILayout.Button("Last error", GUILayout.ExpandWidth(false)), clear = GUILayout.Button("Clear", GUILayout.ExpandWidth(false)), close = GUILayout.Button("X", GUILayout.ExpandWidth(false));
			GUILayout.EndHorizontal();
			GUILayout.EndArea();

			if (!m_WasOpen)
				GUI.FocusControl(Field);

			m_WasOpen = true;

			// Afterwards, since these change what is shown.
			if (taken != null)
				Take(taken);
			else if (runs)
				Enter();
			else if (back || on)
				GoThroughHistory(back ? -1 : 1);
			else if (error)
				Add(m_LastError.Length > 0 ? m_LastError : "no error yet", s_Error);
			else if (clear)
				m_Entries.Clear();
			else if (close)
				IsOpen = false;
			else if (m_Line != m_Asked && e.type != EventType.Layout)
			{
				m_Asked = m_Line;
				m_Names = m_Line.Length == 0 ? new List<string>() : JsGame.Engine.Console.Complete(m_Line, out m_From);

				if (m_Names.Count > MostNames)
					m_Names.RemoveRange(MostNames, m_Names.Count - MostNames);
			}
		}

		// Return, the arrows and Tab. Unity sends the character of a key as an event of its own.
		bool TakeKey(KeyCode key, char character)
		{
			switch (key)
			{
				case KeyCode.Return: case KeyCode.KeypadEnter: Enter(); return true;
				case KeyCode.UpArrow: GoThroughHistory(-1); return true;
				case KeyCode.DownArrow: GoThroughHistory(1); return true;
				case KeyCode.Escape: IsOpen = false; return true;
				case KeyCode.Tab:
					if (m_Names.Count > 0)
						Take(m_Names[0]);

					return true;
				default:
					bool isOurs = character == '\n' || character == '\t' || character == '`' && m_WasKey;
					m_WasKey &= character == 0;
					return isOurs;
			}
		}
#endif
	}
}
