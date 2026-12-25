using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace JsEngine.Samples
{
	/// <summary>
	/// New scripts for a game that players have already. Add this to an empty object, press Play, and choose the two lines that it has in the menu of the component (the three
	/// points in the Inspector): they do what a server would. Got is where the bytes of your own download go.
	/// </summary>
	public class UpdateSample : MonoBehaviour
	{
		// With the version of the game in the name: the next build brings scripts that are newer than these.
		static string Kept { get { return Path.Combine(Application.persistentDataPath, "scripts-" + Application.version + ".bytes"); } }

		void Awake()
		{
			// Before the first script, so the game's own do not start first.
			if (File.Exists(Kept))
				Got(File.ReadAllBytes(Kept));
		}

		void Start() { gameObject.AddComponent<JsBehaviour>().Script = Resources.Load<JsFile>("Greeter"); }

		/// <summary>Runs scripts that came from outside, and keeps them once they have run for a frame.</summary>
		public void Got(byte[] bytes)
		{
			try
			{
				// A game gives a second argument, which checks a signature: README.md of the package.
				JsGame.Start(JsScripts.Read(bytes), error => Keep(error == null ? bytes : null));
			}
			catch (Exception e) when (e is InvalidDataException || e is JsException)
			{
				Debug.LogException(e);
				Keep(null);
			}
		}

		static void Keep(byte[] bytes)
		{
			if (bytes != null)
				File.WriteAllBytes(Kept, bytes);
			else
				File.Delete(Kept);
		}

		[ContextMenu("Get new scripts")]
		void GetNew() { Get("start() { console.log(`${this.name}: hello from new scripts`); }"); }

		[ContextMenu("Get scripts that fail")]
		void GetBroken() { Get("start() { this.nothing.here(); }"); }

		// In place of a server.
		void Get(string method)
		{
			string path = Resources.Load<JsFile>("Greeter").Path;
			var files = new Dictionary<string, string> { { path, "export default class Greeter extends JsBehaviour { " + method + " }" } };
			Got(new JsScripts("1.0.1", files).ToBytes());
		}
	}
}
