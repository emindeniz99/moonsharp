#if JSENGINE_PACKAGE // Project Settings > JavaScript Engine, the tick Package
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;
using UnityEngine.Networking;

namespace JsEngine.Samples
{
	/// <summary>
	/// A game that gets a level after it was opened. Add this to an empty object and press Play: the Console says what the level says, and that it came from the server only the first time. The menu of the
	/// component (the three points in the Inspector) publishes a newer version. Without an address a server in memory answers.
	/// </summary>
	public class PartsSample : MonoBehaviour
	{
		[SerializeField] string url = ""; // https://example.com/tower-game/1/

		static JsParts s_Parts; // one for the game, also when this scene is loaded again

		static string Folder { get { return Path.Combine(Application.persistentDataPath, "parts"); } }

		void Awake()
		{
			Directory.CreateDirectory(Folder);
#if UNITY_IOS && !UNITY_EDITOR
			UnityEngine.iOS.Device.SetNoBackupFlag(Folder); // it can be downloaded again, so it does not belong in the player's backup
#endif
			if (s_Parts != null)
				return;

			DontDestroyOnLoad(gameObject); // its coroutines are the network, for all scenes
			Publish();
			s_Parts = new JsParts("tower-game 1", IsSigned, Fetch, Read, Write);
			JsGame.Options.Libraries.Add(s_Parts.Library);
		}

		void Start() { Play(); }

		void Play() { JsGame.Engine.Run("import('level-2').then(level => level.start(), error => console.log('no level: ' + error.message))"); }

		// ---- the network and the disk: copy these three ----

		void Fetch(string file, Action<byte[]> done)
		{
			Debug.Log("parts: asks for " + file);

			if (url.Length > 0)
				StartCoroutine(Get(url + file, done));
			else
				done(s_Server.TryGetValue(file, out byte[] bytes) ? bytes : null);
		}

		static IEnumerator Get(string address, Action<byte[]> done)
		{
			using (UnityWebRequest request = UnityWebRequest.Get(address))
			{
				request.timeout = 30;
				yield return request.SendWebRequest();
				done(request.result == UnityWebRequest.Result.Success ? request.downloadHandler.data : null);
			}
		}

		static byte[] Read(string file)
		{
			string path = Path.Combine(Folder, file);
			return File.Exists(path) ? File.ReadAllBytes(path) : null;
		}

		static void Write(string file, byte[] bytes)
		{
			string path = Path.Combine(Folder, file);

			if (bytes != null)
				File.WriteAllBytes(path, bytes);
			else
				File.Delete(path);
		}

		// ---- in a game this is a program on your machine, and only the public key is in the game ----

		static readonly Dictionary<string, byte[]> s_Server = new Dictionary<string, byte[]>();
		static readonly RSA s_Key = MakeKey();
		static int s_Number;

		// A new key would refuse what is on the device already.
		static RSA MakeKey()
		{
			RSA key = RSA.Create();
			string kept = PlayerPrefs.GetString("parts-sample-key", "");

			if (kept.Length > 0)
				key.FromXmlString(kept);
			else
				PlayerPrefs.SetString("parts-sample-key", key.ToXmlString(true));

			return key;
		}

		static byte[] Sign(byte[] data) { return s_Key.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1); }

		static bool IsSigned(byte[] data, byte[] signature) { return s_Key.VerifyData(data, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1); }

		static void Publish()
		{
			s_Number = PlayerPrefs.GetInt("parts-sample-number", 0) + 1;
			PlayerPrefs.SetInt("parts-sample-number", s_Number);
			var list = new JsPartList("tower-game 1", s_Number);
			list.Add("names", new JsScripts("1.0", new Dictionary<string, string> { { "main.js", "export const boss = 'Gorm';" } }));
			list.Add("level-2", new JsScripts("1." + s_Number, new Dictionary<string, string>
			{
				{ "main.ts", "import { boss } from 'names'; export function start(): void { console.log(`level 2, version " + s_Number + ": ${boss} is waiting`); }" }
			}), needs: new[] { "names" });

			foreach (KeyValuePair<string, byte[]> file in list.ToFiles(Sign))
				s_Server[file.Key] = file.Value;
		}

		[ContextMenu("Publish a newer level, and get it")]
		void GetNewer()
		{
			Publish();
			s_Parts.Update(error => Debug.Log(error == null ? "list " + s_Parts.Number + " is there, for the next start of the game" : "no update: " + error.Message));
		}

		[ContextMenu("Go back")]
		void GoBack() { Debug.Log(s_Parts.Back() ? "back at list " + s_Parts.Number + ", at the next start of the game" : "there is nothing before this"); }
	}
}
#endif
