using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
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
		[Tooltip("What \"openssl rsa -in KEY.pem -noout -modulus\" prints after the =.")]
		public string publicKey = "";
		public TextAsset[] ownScripts;
		[Tooltip("Raise it when you put newer scripts into the app: a download with this version or a lower one is not used.")]
		public int ownVersion = 1;
		[Tooltip("The game starts after this time at the latest. What comes later is for the next start.")]
		public float waitSeconds = 3;

		// What C# offers to scripts. Raise it when scripts for the new app would not run in an old one, or the reverse.
		const int Api = 1;
		const int MaxBytes = 1024 * 1024;

		string folder, greeting = "", status = "";
		bool downloadEnded;

		/// <summary>One published version: a manifest with the right signature.</summary>
		class Release
		{
			public byte[] Manifest;
			public int Version;
			public readonly Dictionary<string, string> Hashes = new Dictionary<string, string>();
			public Dictionary<string, string> Texts;
		}

		IEnumerator Start()
		{
			folder = Path.Combine(Application.persistentDataPath, "scripts");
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
			if (fresh != null && fresh.Version > ownVersion && fresh.Version != FailedVersion()
				&& Write("failed", Encoding.UTF8.GetBytes(fresh.Version.ToString())))
			{
				if (Run(fresh.Texts, false, fresh.Version + ", new"))
				{
					Delete("failed");
					if (Write("good", fresh.Manifest))
						Delete("new");
					return;
				}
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
				&& release.Version != FailedVersion();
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

		// The first line is the signature, in base64, of the bytes after it: "api 1", "version 7", then "HASH main.lua" for
		// each script. Null when it is not from the owner of the key, or for another app.
		Release Read(byte[] manifest)
		{
			try
			{
				int line = Array.IndexOf(manifest, (byte)'\n');
				byte[] signature = Convert.FromBase64String(Encoding.ASCII.GetString(manifest, 0, line));
				byte[] body = manifest.Skip(line + 1).ToArray();

				using (var rsa = new RSACryptoServiceProvider())
				using (SHA256 sha = SHA256.Create())
				{
					rsa.ImportParameters(new RSAParameters { Modulus = FromHex(publicKey), Exponent = new byte[] { 1, 0, 1 } });
					if (!rsa.VerifyData(body, sha, signature))
						throw new FormatException("the signature is wrong");
				}

				string[] lines = Encoding.UTF8.GetString(body).Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
				if (lines[0] != "api " + Api)
					throw new FormatException("it is for " + lines[0] + ", this app has " + Api);

				var release = new Release { Manifest = manifest, Version = int.Parse(lines[1].Substring("version ".Length)) };
				foreach (string file in lines.Skip(2))
					release.Hashes.Add(Path.GetFileNameWithoutExtension(file.Substring(65)), ToHex(FromHex(file.Substring(0, 64))));
				return release;
			}
			catch (Exception e)
			{
				Debug.LogWarning("Scripts: the manifest is not used: " + e.Message);
				return null;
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

		static byte[] FromHex(string hex)
		{
			var data = new byte[hex.Length / 2];
			for (int i = 0; i < data.Length; i++)
				data[i] = Convert.ToByte(hex.Substring(2 * i, 2), 16);
			return data;
		}

		// ---- files ---------------------------------------------------------------------------------------------------
		// persistentDataPath/scripts: the scripts by their hash, "new" and "good" (manifests), "failed" (a version).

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

		int FailedVersion()
		{
			int version;
			byte[] data = ReadFile("failed");
			return data != null && int.TryParse(Encoding.UTF8.GetString(data), out version) ? version : 0;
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
