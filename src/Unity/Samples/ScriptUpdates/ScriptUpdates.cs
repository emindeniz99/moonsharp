using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Loaders;
using UnityEngine;
using UnityEngine.Networking;
using Debug = UnityEngine.Debug;

namespace MoonSharp.Samples
{
	/// <summary>
	/// Changes the scripts of a game that is in the store. Add this to any object and press Play: without a URL it runs the
	/// scripts of the app. docs/script-updates.md in the repository of MoonSharp says how to publish others, what the
	/// signature is for and what the stores write about it.
	///
	/// IL2CPP: the scripts get no C# types here, so this needs no bindings.
	/// </summary>
	public class ScriptUpdates : MonoBehaviour
	{
		[Tooltip("The folder that publish.sh wrote, such as https://example.com/scripts. Empty: no updates.")]
		public string url = "";
		[Tooltip("The same as the APP of publish.sh, which refuses my-game. Another name for a test app: it then takes no version of the real one, or the reverse.")]
		public string appName = "my-game";
		[Tooltip("What \"openssl rsa -in KEY.pem -noout -modulus\" prints after the =. Better two: the second key replaces a lost or stolen one.")]
		public string[] publicKeys = { };
		public TextAsset[] ownScripts;
		[Tooltip("Raise it when you put newer scripts into the app: a download with this version or a lower one is not used.")]
		public int ownVersion = 1;
		[Tooltip("The game starts after this time at the latest. What comes later is for the next start.")]
		public float waitSeconds = 3;

		// What C# offers to scripts. Raise it when scripts for the new app would not run in an old one, or the reverse.
		const int Api = 1;
		const int MaxBytes = 1024 * 1024;

		string folder, language, greeting = "", status = "";
		bool downloadEnded, ranOutOfTime, keysAreRight;

		/// <summary>One published version: a manifest with the right signature.</summary>
		class Release
		{
			public byte[] Manifest;
			public int Version;
			public readonly Dictionary<string, string> Hashes = new Dictionary<string, string>();
			public Dictionary<string, string> Texts;
			public override string ToString() { return Version.ToString(); }
		}

		IEnumerator Start()
		{
			folder = Path.Combine(Application.persistentDataPath, "moonsharp-script-updates"); // DeleteOldFiles empties it
			language = CreateScript(new Dictionary<string, string>(), true).Globals.Get("_MOONSHARP").Table.Get("luacompat").String;
			keysAreRight = CheckKeys();
#if UNITY_EDITOR
			if (url.Length > 0 && (appName == "my-game" || appName.Length == 0))
				Debug.LogWarning("Scripts: give the game a name of its own in appName, or versions of other games fit this one");
#endif
			float end = Time.realtimeSinceStartup + waitSeconds;
			StartCoroutine(Download());

			while (!downloadEnded && Time.realtimeSinceStartup < end)
				yield return null;

			Choose();
		}

		void OnGUI()
		{
			GUILayout.Label(greeting);
			GUILayout.Label(status);
		}

		// ---- running -------------------------------------------------------------------------------------------------

		// The newest version that works: the download, the last download that worked, the scripts of the app.
		void Choose()
		{
			Release fresh = Load("new"), good = Load("good");

			// The mark stays when the app ends here, so no version can end it twice. Without the mark it is not tried.
			string slow = fresh + " was slow", mark = ReadText("failed");

			if (fresh != null && fresh.Version > ownVersion && fresh.ToString() != mark && Write("failed", fresh.ToString()))
			{
				if (Run(fresh.Texts, false, fresh.Version + ", new"))
				{
					Delete("failed");
					if (Write("good", fresh.Manifest))
						Delete("new");
					return;
				}

				// The phone can have been busy, or the player away: once more at the next start.
				if (ranOutOfTime && mark != slow)
					Write("failed", slow);
			}

			if (good != null && good.Version > ownVersion && Run(good.Texts, false, good.Version + ", downloaded before"))
				return;

			Run(ownScripts.ToDictionary(s => s.name, s => s.text), true, ownVersion + ", from the app");
		}

		bool Run(Dictionary<string, string> texts, bool own, string version)
		{
			try
			{
				Script script = CreateScript(texts, own);

				// All of them, so that a mistake in a file that main.lua needs only later shows now.
				foreach (string name in texts.Keys)
					script.LoadFile(name + ".lua");

				script.DoFile("main.lua");

				// Every function that the game needs: when one is missing, this version does not work.
				DynValue function = script.Globals.Get("greeting");
				if (function.Type != DataType.Function)
					throw new ScriptRuntimeException("main.lua has no function greeting");

				greeting = function.Function.Call<string>();
				status = "Scripts: version " + version;
				return true;
			}
			catch (Exception e)
			{
				var error = e as InterpreterException;
				ranOutOfTime = e is ScriptInterruptedException;
				Debug.LogError("Scripts, version " + version + ": " + (error != null ? error.DecoratedMessage : e.Message), this);
				return false;
			}
		}

		/// <summary>
		/// A script with all that it can use, and limits: docs/safe-scripts.md. A game sets the time again before each call;
		/// here everything together has one second. Only the app's own scripts may be bytecode, as MoonSharp > Compile Scripts
		/// at Build makes them.
		/// </summary>
		public static Script CreateScript(Dictionary<string, string> texts, bool own)
		{
			var script = new Script(CoreModules.Preset_SoftSandbox | CoreModules.LoadMethods);
			script.Options.ScriptLoader = new UnityAssetsScriptLoader(texts); // require finds these and nothing else
			script.Options.BinaryChunks = own ? BinaryChunks.FromScriptLoader : BinaryChunks.Refused;
			script.MemoryLimit = 16 * 1024 * 1024;

			long end = Stopwatch.GetTimestamp() + Stopwatch.Frequency;
			script.Options.InterruptHandler = count => Stopwatch.GetTimestamp() >= end;
			return script;
		}

		// ---- downloading ---------------------------------------------------------------------------------------------

		IEnumerator Download()
		{
#if UNITY_WEBGL && !UNITY_EDITOR
			url = ""; // a page gets its new version from its own server
#endif
			if (url.Length > 0)
			{
				string address = url + "/" + Api + "/";
				byte[] manifest = null;
				yield return Get(address + "manifest.txt", data => manifest = data);

				Release release = manifest != null ? Read(manifest) : null;

				if (release != null && IsNew(release))
				{
					bool complete = true;

					foreach (string hash in release.Hashes.Values.Distinct())
						if (complete && ReadChecked(hash) == null)
							yield return Get(address + hash, data => complete = data != null && IsHash(hash, data) && Write(hash, data));

					// Only now is there a new version: never a part of one.
					if (complete && Write("new", manifest))
						DeleteOldFiles();
				}
			}

			downloadEnded = true;
		}

		// An old manifest has a right signature too, so the version may only go up.
		bool IsNew(Release release)
		{
			return release.Version > ownVersion && IsNewer(release, "new") && IsNewer(release, "good")
				&& release.ToString() != ReadText("failed");
		}

		// A stored manifest counts when one of its files is damaged too: the same version may come again, an older one not.
		bool IsNewer(Release release, string name)
		{
			byte[] stored = ReadFile(name);
			Release known = stored != null ? Read(stored) : null;
			return known == null || release.Version > known.Version || (release.Version == known.Version && Load(name) == null);
		}

		static IEnumerator Get(string address, Action<byte[]> result)
		{
			using (UnityWebRequest request = UnityWebRequest.Get(address))
			{
				request.timeout = 60;
				request.SetRequestHeader("Cache-Control", "no-cache");
				request.SendWebRequest();

				while (!request.isDone && request.downloadedBytes <= MaxBytes)
					yield return null;

				bool right = request.isDone && request.result == UnityWebRequest.Result.Success && request.downloadedBytes <= MaxBytes;
				if (!right)
					Debug.LogWarning("Scripts: no " + address + ": " + (request.isDone ? request.error : "too long"));
				result(right ? request.downloadHandler.data : null);
			}
		}

		// ---- checking ------------------------------------------------------------------------------------------------

		// "format 1", the signature of all other lines in base64, "app my-game", "lua 5.5", "api 1", "version 7", then "HASH main.lua"
		// for each script. Lines that begin with "x-" are for later: this app ignores them, and refuses all others that it does
		// not know. Null when the manifest is not from the owner of a key, or for another app.
		Release Read(byte[] manifest)
		{
			try
			{
				int first = Array.IndexOf(manifest, (byte)'\n') + 1, second = Array.IndexOf(manifest, (byte)'\n', first) + 1;
				string[] lines = Encoding.UTF8.GetString(manifest).Split('\n');
				Need(lines[0], "format 1");
				byte[] signature = Convert.FromBase64String(lines[1]);
				byte[] signed = manifest.Take(first).Concat(manifest.Skip(second)).ToArray();

				if (!keysAreRight)
					throw new FormatException("a public key is wrong");
				if (!publicKeys.Any(key => IsSigned(signed, signature, FromHex(key))))
					throw new FormatException("the signature is wrong");

				lines = lines.Skip(2).Where(line => line.Length > 0 && !line.StartsWith("x-", StringComparison.Ordinal)).ToArray();
				Need(lines[0], "app " + appName);
				Need(lines[1], "lua " + language);
				Need(lines[2], "api " + Api);

				var release = new Release { Manifest = manifest, Version = int.Parse(Part(lines[3], "^version ([0-9]{1,9})$", 1)) };
				foreach (string file in lines.Skip(4))
					release.Hashes.Add(Part(file, "^([0-9a-f]{64}) ([^/\\\\]+)\\.lua$", 2), file.Substring(0, 64));
				return release;
			}
			catch (Exception e)
			{
				Debug.LogWarning("Scripts: the manifest is not used: " + e.Message);
				return null;
			}
		}

		static void Need(string line, string own)
		{
			if (line != own)
				throw new FormatException("it says \"" + line.Substring(0, Math.Min(line.Length, 80)) + "\", this app needs \"" + own + "\"");
		}

		static string Part(string line, string pattern, int group)
		{
			Match match = Regex.Match(line, pattern);
			if (!match.Success)
				throw new FormatException("this app does not know the line \"" + line + "\"");
			return match.Groups[group].Value;
		}

		static bool IsSigned(byte[] data, byte[] signature, byte[] modulus)
		{
			using (var rsa = new RSACryptoServiceProvider())
			using (SHA256 sha = SHA256.Create())
			{
				rsa.ImportParameters(new RSAParameters { Modulus = modulus, Exponent = new byte[] { 1, 0, 1 } });
				return rsa.VerifyData(data, sha, signature);
			}
		}

		static bool IsHash(string hash, byte[] data)
		{
			using (SHA256 sha = SHA256.Create())
				if (ToHex(sha.ComputeHash(data)) == hash)
					return true;

			Debug.LogWarning("Scripts: a file is not what the manifest says: " + hash);
			return false;
		}

		static string ToHex(byte[] data)
		{
			return BitConverter.ToString(data).Replace("-", "").ToLowerInvariant();
		}

		// All of them, before any is used: a mistake in the second key would show on the day when it is needed.
		bool CheckKeys()
		{
			bool right = true;
			for (int i = 0; i < publicKeys.Length; i++)
			{
				if (Regex.IsMatch(publicKeys[i], "^([0-9A-Fa-f]{2}){255,}[0-9A-Fa-f][13579BDFbdf]\\z"))
					continue;
				right = false;
				Debug.LogError("Scripts: element " + i + " of publicKeys is no public key, so no update is used: 512 hex digits (2048 bits) or more, "
					+ "an even number of them, the last one odd. It has " + publicKeys[i].Length + " characters");
			}
			return right;
		}

		static byte[] FromHex(string hex)
		{
			var data = new byte[hex.Length / 2];
			for (int i = 0; i < data.Length; i++)
				data[i] = Convert.ToByte(hex.Substring(2 * i, 2), 16);
			return data;
		}

		// ---- files ---------------------------------------------------------------------------------------------------
		// The scripts by their hash, "new" and "good" (manifests), and "failed": a version, or "7 was slow".

		// A stored version, checked again as if it had just come: files can be cut off or changed. Null when one is missing.
		Release Load(string name)
		{
			byte[] manifest = ReadFile(name);
			Release release = manifest != null ? Read(manifest) : null;

			if (release != null)
			{
				release.Texts = new Dictionary<string, string>();

				foreach (KeyValuePair<string, string> file in release.Hashes)
				{
					byte[] data = ReadChecked(file.Value);
					if (data == null)
						return null;
					release.Texts.Add(file.Key, Encoding.UTF8.GetString(data));
				}
			}

			return release;
		}

		string ReadText(string name)
		{
			byte[] data = ReadFile(name);
			return data != null ? Encoding.UTF8.GetString(data) : "";
		}

		byte[] ReadChecked(string hash)
		{
			byte[] data = ReadFile(hash);
			return data != null && IsHash(hash, data) ? data : null;
		}

		byte[] ReadFile(string name)
		{
			try
			{
				string file = Path.Combine(folder, name);
				return File.Exists(file) ? File.ReadAllBytes(file) : null;
			}
			catch (Exception e)
			{
				Debug.LogWarning("Scripts: " + e.Message);
				return null;
			}
		}

		// False when the disk is full, for example. The game then goes on with what it has.
		bool Write(string name, string text)
		{
			return Write(name, Encoding.UTF8.GetBytes(text));
		}

		bool Write(string name, byte[] data)
		{
			try
			{
				Directory.CreateDirectory(folder);
#if UNITY_IOS && !UNITY_EDITOR
				UnityEngine.iOS.Device.SetNoBackupFlag(folder); // it can be downloaded again
#endif
				File.WriteAllBytes(Path.Combine(folder, name), data);
				return true;
			}
			catch (Exception e)
			{
				Debug.LogWarning("Scripts: " + e.Message);
				return false;
			}
		}

		void Delete(string name)
		{
			try
			{
				File.Delete(Path.Combine(folder, name));
			}
			catch (Exception e)
			{
				Debug.LogWarning("Scripts: " + e.Message);
			}
		}

		void DeleteOldFiles()
		{
			var used = new HashSet<string> { "new", "good", "failed" };
			foreach (Release release in new[] { Load("new"), Load("good") })
				if (release != null)
					used.UnionWith(release.Hashes.Values);

			foreach (string file in Directory.GetFiles(folder))
				if (!used.Contains(Path.GetFileName(file)))
					Delete(Path.GetFileName(file));
		}

#if UNITY_EDITOR
		// Unity calls this when you add the component.
		void Reset()
		{
			string path = UnityEditor.AssetDatabase.GetAssetPath(UnityEditor.MonoScript.FromMonoBehaviour(this));
			ownScripts = new[] { "main.lua", "text.lua" }
				.Select(file => UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(path.Replace("ScriptUpdates.cs", file))).ToArray();
		}
#endif
	}
}
