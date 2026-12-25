using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace JsEngine.Editor
{
	/// <summary>Fetches the compiler of TypeScript from npm into the folder of the project, after a click only, and takes no other file than the one that was tried.</summary>
	static class CompilerDownload
	{
		public const string Url = "https://registry.npmjs.org/typescript/-/typescript-6.0.3.tgz";
		internal const string Hash = "y2TvuxSZPDyQakkFRPZHKFm+KKVqIisdg9/CZwm9ftvKXLP8NRWj38/ODjNbr43SsoXqNuAisEf1GdCxqWcdBw=="; // as npm has it, SHA-512
		internal static Func<byte[]> Fetch = () => { using (var client = new WebClient()) return client.DownloadData(Url); };
		static Task<byte[]> s_Task;
		static Action s_Then;

		public static bool IsRunning { get { return s_Task != null; } }

		public static void Start(Action then)
		{
			s_Then = then;
			s_Task = Task.Run(Fetch);
			EditorApplication.update += Look;
		}

		static void Look()
		{
			if (!s_Task.IsCompleted)
				return;

			Task<byte[]> task = s_Task;
			s_Task = null;
			EditorApplication.update -= Look;

			if (task.IsFaulted)
			{
				Debug.LogError("TypeScript: " + Url + " did not come: " + task.Exception.GetBaseException().Message + ". You can put the file beside the folder Assets yourself");
				return;
			}

			using (SHA512 sha = SHA512.Create())
				if (Convert.ToBase64String(sha.ComputeHash(task.Result)) != Hash)
				{
					Debug.LogError("TypeScript: what came from " + Url + " is not the file that npm has, so it was thrown away");
					return;
				}

			File.WriteAllBytes("typescript-6.0.3.tgz", task.Result);
			Debug.Log("TypeScript: the compiler is in typescript-6.0.3.tgz, beside the folder Assets");
			s_Then();
		}
	}
}
