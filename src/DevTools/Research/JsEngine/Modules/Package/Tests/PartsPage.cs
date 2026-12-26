// The code of ../parts.md, with a folder in place of the server. check.sh looks whether the page has any line that is not here.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using JsEngine;

static class PartsPage
{
	sealed class FolderServer : HttpMessageHandler
	{
		public string Folder;

		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
		{
			string path = Path.Combine(Folder, Path.GetFileName(request.RequestUri.AbsolutePath));
			return Task.FromResult(File.Exists(path) ? new HttpResponseMessage { Content = new ByteArrayContent(File.ReadAllBytes(path)) } : new HttpResponseMessage(HttpStatusCode.NotFound));
		}
	}

	static HttpClient s_Http;
	static string s_Folder;
	static readonly RSA s_Key = RSA.Create(2048);

	static byte[] Sign(byte[] data) { return s_Key.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1); }
	static bool IsSigned(byte[] data, byte[] signature) { return s_Key.VerifyData(data, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1); }

	static void Fetch(string file, Action<byte[]> done)
	{
		byte[] bytes = null;
		try { bytes = s_Http.GetByteArrayAsync(file).Result; }
		catch (AggregateException) { } // no network
		done(bytes);
	}

	static byte[] Read(string file) { string path = Path.Combine(s_Folder, file); return File.Exists(path) ? File.ReadAllBytes(path) : null; }

	static void Write(string file, byte[] bytes)
	{
		string path = Path.Combine(s_Folder, file);
		if (bytes != null) File.WriteAllBytes(path, bytes); else File.Delete(path);
	}

	static void Publish(string folder)
	{
		var mathFiles = new Dictionary<string, string> { { "main.js", "export const two = 2;" } };
		var levelFiles = new Dictionary<string, string> { { "main.ts", "import { two } from 'math'; export function start(): void { console.log('level ' + two); }" } };

		var list = new JsPartList("tower-game 1", 7);                       // the app, and a number that goes up each time
		list.Add("math", new JsScripts("1.0", mathFiles));                  // files: the path in the part, and the text
		list.Add("level-2", new JsScripts("1.3", levelFiles), needs: new[] { "math" });

		foreach (KeyValuePair<string, byte[]> file in list.ToFiles(Sign))
			File.WriteAllBytes(Path.Combine(folder, file.Key), file.Value);
	}

	// What the console said, first with the server and then without it.
	public static string Run()
	{
		string all = Path.Combine(Path.GetTempPath(), "parts-page-" + Guid.NewGuid().ToString("N")), server = Path.Combine(all, "server"), said = "";
		s_Folder = Path.Combine(all, "device");
		Directory.CreateDirectory(server);
		Directory.CreateDirectory(s_Folder);

		try
		{
			Publish(server);

			foreach (string folder in new[] { server, Path.Combine(all, "nothing") })
			{
				s_Http = new HttpClient(new FolderServer { Folder = folder }) { BaseAddress = new Uri("https://example.com/tower-game/1/") };
				var parts = new JsParts("tower-game 1", IsSigned, Fetch, Read, Write);
				parts.Update();
				using var engine = new Engine(new EngineOptions { Libraries = { parts.Library } , Console = (level, text) => said += text + "; " });
				engine.Run("import('level-2').then(level => level.start())");
				engine.Tick(0);
			}

			return said + Directory.GetFiles(s_Folder).Length + " files";
		}
		finally
		{
			Directory.Delete(all, true);
		}
	}
}
