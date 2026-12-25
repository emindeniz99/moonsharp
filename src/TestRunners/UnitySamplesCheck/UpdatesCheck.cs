using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using MoonSharp.Interpreter;
using MoonSharp.Samples;
using UnityEngine;

/// <summary>
/// The sample ScriptUpdates with a server on this machine: what a player sees after each start of the app, whatever the
/// server or the disk does. No editor and no .NET that IL2CPP lacks, so il2cpp/Samples.cs runs it too.
/// </summary>
static class UpdatesCheck
{
	const string FromApp = "Scripts: version 1, from the app", Welcome = "Welcome! A sword costs 30 gold.";

	static Action<string, string, string> s_Check;
	static StringWriter s_Console;
	static string s_Sample, s_Main, s_Text;
	static int s_Port, s_OwnVersion;
	static long s_Sent;
	static bool s_Compiled;
	static string s_Url, s_Modulus, s_Lua, s_Name = "tower-game";
	static string[] s_Keys;
	static RSACryptoServiceProvider s_Key, s_SecondKey;

	// What the server has, and what it was asked for.
	static readonly Dictionary<string, byte[]> s_Files = new Dictionary<string, byte[]>();
	static readonly List<string> s_Asked = new List<string>();
	static volatile string s_Cut, s_Stalled, s_Endless;
	static ManualResetEvent s_GoOn = new ManualResetEvent(false);

	static string Folder { get { return Path.Combine(Application.persistentDataPath, "moonsharp-script-updates"); } }

	public static void Run(string sample, StringWriter console, Action<string, string, string> check, Action more = null)
	{
		s_Sample = sample;
		s_Console = console;
		s_Check = check;
		s_Main = File.ReadAllText(Path.Combine(sample, "main.lua"));
		s_Text = File.ReadAllText(Path.Combine(sample, "text.lua"));
		s_Key = new RSACryptoServiceProvider(2048);
		s_SecondKey = new RSACryptoServiceProvider(2048);
		s_Lua = Script.DefaultOptions.LanguageVersion == LuaVersion.Lua55 ? "5.5" : "5.2";

		var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		s_Port = ((IPEndPoint)listener.LocalEndpoint).Port;
		new Thread(() => Serve(listener)) { IsBackground = true }.Start();

		NoServer();
		Changed();
		Refused();
		Lines();
		Keys();
		CutAndSlow();
		BadScripts();
		OutOfTime();
		Disk();
		Versions();
		DamagedFolder();
		if (more != null)
			more();

		listener.Stop();
		Clean();
	}

	static void NoServer()
	{
		Clean();
		s_Url = "";
		Start("no URL", FromApp);
		Is("no URL: nothing on the disk", "False", Directory.Exists(Folder).ToString());

		// As a build makes them with MoonSharp > Compile Scripts at Build.
		s_Compiled = true;
		Start("the app's scripts as bytecode", FromApp);
		s_Compiled = false;

		// A port where nobody listens.
		s_Url = "http://127.0.0.1:1";
		Start("no network", FromApp, "warning: Scripts: no http://127.0.0.1:1/1/manifest.txt: ");
	}

	static void Changed()
	{
		Clean();
		Start("nothing published", FromApp, "warning: Scripts: no ");

		Publish(2, s_Main, s_Text.Replace("Welcome!", "Merry Christmas!"));
		Start("a changed file", "Scripts: version 2, new", null, "Merry Christmas! A sword costs 30 gold.");
		Asked("a changed file", "manifest.txt", Hash(s_Main), Hash(s_Text.Replace("Welcome!", "Merry Christmas!")));

		Start("the next start", "Scripts: version 2, downloaded before", null, "Merry Christmas! A sword costs 30 gold.");
		Asked("the next start", "manifest.txt");

		Publish(3, s_Main.Replace("10 * 3", "10 * 4"), s_Text);
		Start("version 3", "Scripts: version 3, new", null, "Welcome! A sword costs 40 gold.");
		Asked("version 3", "manifest.txt", Hash(s_Main.Replace("10 * 3", "10 * 4")), Hash(s_Text));

		// The files of version 2 are still there while version 3 is new.
		Publish(4, s_Main, s_Text);
		Start("version 4", "Scripts: version 4, new");
		Asked("version 4 has all files", "manifest.txt");

		s_Url = "http://127.0.0.1:1";
		Start("no network after a download", "Scripts: version 4, downloaded before", "warning: Scripts: no ");
	}

	/// <summary>What publish.sh wrote, with a key from openssl.</summary>
	public static void Published(string folder, string modulus, int version = 2)
	{
		Clean();
		foreach (string file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
			s_Files[file.Substring(folder.Length).Replace('\\', '/')] = File.ReadAllBytes(file);
		s_Modulus = modulus;
		Start("publish.sh", "Scripts: version " + version + ", new", null, "Hello! A sword costs 30 gold.");
		s_Modulus = null;
	}

	static void Refused()
	{
		Clean();
		Publish(2, s_Main, s_Text);
		byte[] right = s_Files["/1/manifest.txt"];

		s_Files["/1/" + Hash(s_Text)] = Bytes(s_Text.Replace("Welcome", "Hacked"));
		Start("a wrong hash", FromApp, "warning: Scripts: a file is not what the manifest says: ");
		Is("a wrong hash: no new version", "False", File.Exists(Path.Combine(Folder, "new")).ToString());

		s_Files["/1/manifest.txt"] = Bytes(Encoding.UTF8.GetString(right).Replace("version 2", "version 9"));
		Start("a changed manifest", FromApp, "warning: Scripts: the manifest is not used: the signature is wrong");

		var mine = s_Key;
		s_Key = new RSACryptoServiceProvider(2048);
		Publish(2, s_Main, s_Text);
		s_Key = mine;
		Start("another key", FromApp, "warning: Scripts: the manifest is not used: the signature is wrong");

		foreach (string page in new[] { "", "<html>Log in to this Wi-Fi</html>", "\n\n\n", "format 1\nAAAA\napp tower-game\n" })
		{
			s_Files["/1/manifest.txt"] = Bytes(page);
			Start("no manifest: " + page.Replace("\n", "|"), FromApp, "warning: Scripts: the manifest is not used: ");
		}

		s_Files["/1/manifest.txt"] = new byte[3000000];
		Start("a page that is too long", FromApp, "warning: Scripts: no ");
		s_Endless = "/1/manifest.txt";
		s_Sent = 0;
		Start("a page without end", FromApp, "warning: Scripts: no ");
		Is("a page without end: megabytes sent", "few", Interlocked.Read(ref s_Sent) < 200000000 ? "few" : (s_Sent / 1000000).ToString());
		s_Endless = null;

		// The right one still works after all that.
		Publish(2, s_Main, s_Text);
		Start("the right one", "Scripts: version 2, new");
	}

	static void CutAndSlow()
	{
		Clean();
		Publish(2, s_Main, s_Text);
		s_Cut = "/1/" + Hash(s_Text);
		Start("a cut download", FromApp, "warning: Scripts: no ");
		Is("a cut download: no new version", "False", File.Exists(Path.Combine(Folder, "new")).ToString());
		s_Cut = null;
		Start("after a cut download", "Scripts: version 2, new");
		Asked("the rest only", "manifest.txt", Hash(s_Text));

		// The server answers after the time limit: the game has started, and the next start has the version.
		Publish(3, s_Main.Replace("10 * 3", "5"), s_Text);
		s_Stalled = "/1/" + Hash(s_Main.Replace("10 * 3", "5"));
		s_GoOn.Reset();
		var watch = Stopwatch.StartNew();
		ScriptUpdates app = Launch(0.3f);
		Is("a slow server", "Scripts: version 2, downloaded before", Status(app));
		Is("a slow server: the start waits for the limit only", "True", (watch.Elapsed.TotalSeconds < 5).ToString());
		s_Stalled = null;
		s_GoOn.Set();
		while (MonoBehaviour.Frame())
			Thread.Sleep(1);
		Is("a slow server: the game goes on as it was", "Scripts: version 2, downloaded before", Status(app));
		s_Url = "http://127.0.0.1:1";
		Start("the start after a slow one", "Scripts: version 3, new", "warning: Scripts: no ", "Welcome! A sword costs 5 gold.");

		// The app ends while it downloads.
		s_Url = null;
		Publish(4, s_Main, s_Text.Replace("!", "?"));
		s_Stalled = "/1/" + Hash(s_Text.Replace("!", "?"));
		s_GoOn.Reset();
		Launch(0.3f);
		MonoBehaviour.Quit();
		s_Stalled = null;
		s_GoOn.Set();
		s_Console.GetStringBuilder().Clear();
		Start("after an end in the download", "Scripts: version 4, new", null, "Welcome? A sword costs 30 gold.");
	}

	static void BadScripts()
	{
		var bad = new[]
		{
			new[] { "a syntax error", s_Main, "return {{ welcome = 1", "text.lua:(1," },
			new[] { "an error when it loads", s_Main.Replace("require \"text\"", "nothing.here"), s_Text, "main.lua:(3," },
			new[] { "no such module", s_Main.Replace("\"text\"", "\"texts\""), s_Text, "main.lua:(3," },
			new[] { "a missing function", s_Main.Replace("greeting", "greet"), s_Text, "main.lua has no function greeting" },
			new[] { "an error in the function", s_Main.Replace("text.welcome", "text.welcom"), s_Text, "main.lua:(8," },
			new[] { "too much memory", "local t = {} while true do t[#t + 1] = {} end", s_Text, "main.lua:(1," },
			new[] { "bytecode", Dump(s_Main), s_Text, "attempt to load a binary chunk" },
		};

		Clean();
		Publish(2, s_Main, s_Text.Replace("!", "."));
		Start("a good version", "Scripts: version 2, new");
		int version = 2;

		foreach (string[] b in bad)
		{
			Publish(++version, b[1], b[2]);
			string error = "error: Scripts, version " + version + ", new: ";
			Start(b[0], "Scripts: version 2, downloaded before", error + (b[3].StartsWith("main") || b[3].StartsWith("text") ? b[3] : ""), "Welcome. A sword costs 30 gold.");
			Start(b[0] + ": not again", "Scripts: version 2, downloaded before");
			Asked(b[0] + ": not again", "manifest.txt");
		}

		// The first version that ever came is bad: the app's own scripts.
		Clean();
		Publish(2, "x =", s_Text);
		Start("a bad first version", FromApp, "error: Scripts, version 2, new: main.lua:(1,");
		Publish(3, s_Main, s_Text);
		Start("the mended version", "Scripts: version 3, new");
	}

	static void Disk()
	{
		Clean();
		Publish(2, s_Main, s_Text);
		Start("disk: a version", "Scripts: version 2, new");
		s_Url = "http://127.0.0.1:1";
		File.WriteAllText(Path.Combine(Folder, Hash(s_Text)), "return {}");
		Start("disk: a changed file", FromApp, "warning: Scripts: no ");

		s_Url = null;
		Start("disk: loaded again", "Scripts: version 2, new", "warning: Scripts: a file is not what the manifest says: ");

		// The app ended while it tried version 3, so it does not try it again.
		Publish(3, s_Main.Replace("10 * 3", "6"), s_Text);
		File.WriteAllText(Path.Combine(Folder, "failed"), "3");
		Start("a version that ended the app", "Scripts: version 2, downloaded before");

		// Files that no version uses go away.
		Publish(4, s_Main.Replace("10 * 3", "7"), s_Text);
		Start("version 4", "Scripts: version 4, new");
		Publish(5, s_Main.Replace("10 * 3", "8"), s_Text);
		Start("version 5", "Scripts: version 5, new");
		Is("files of version 2 are gone", "False", File.Exists(Path.Combine(Folder, Hash(s_Main))).ToString());

		// A file where the folder should be: nothing can be written.
		Clean();
		Directory.CreateDirectory(Application.persistentDataPath);
		File.WriteAllText(Folder, "");
		Publish(2, s_Main, s_Text);
		Start("a disk that takes nothing", FromApp, "warning: Scripts: ");
		File.Delete(Folder);
	}

	static void DamagedFolder()
	{
		// The last good version lost a file on the disk. An old manifest, with its right signature, is still old.
		Clean();
		Publish(5, s_Main, s_Text);
		byte[] old = s_Files["/1/manifest.txt"];
		Start("version 5", "Scripts: version 5, new");
		Publish(6, s_Main.Replace("10 * 3", "9"), s_Text);
		Start("version 6", "Scripts: version 6, new");
		File.WriteAllText(Path.Combine(Folder, Hash(s_Text)), "return {}");
		s_Files["/1/manifest.txt"] = old;
		Start("a damaged file, and an old manifest", FromApp, "warning: Scripts: a file is not what the manifest says: ");
		Start("the old manifest is not taken at the next start", FromApp, "warning: Scripts: a file is not what the manifest says: ");

		// The same version again repairs the file.
		Publish(6, s_Main.Replace("10 * 3", "9"), s_Text);
		Start("version 6 comes again", "Scripts: version 6, new", "warning: Scripts: a file is not what the manifest says: ");

		// The mark "it is being tried" cannot be written: a version that ends the app would end it at every start.
		Clean();
		Publish(2, s_Main, s_Text);
		Start("version 2", "Scripts: version 2, new");
		Publish(3, s_Main.Replace("10 * 3", "6"), s_Text);
		Directory.CreateDirectory(Path.Combine(Folder, "failed"));
		Start("no mark, so version 3 is not tried", "Scripts: version 2, downloaded before", "warning: Scripts: ");
		Directory.Delete(Path.Combine(Folder, "failed"));
		Start("with the mark it is", "Scripts: version 3, new");
	}

	static void Versions()
	{
		Clean();
		Publish(5, s_Main, s_Text);
		byte[] old = s_Files["/1/manifest.txt"];
		Start("version 5", "Scripts: version 5, new");
		Publish(6, s_Main.Replace("10 * 3", "9"), s_Text);
		Start("version 6", "Scripts: version 6, new");
		s_Files["/1/manifest.txt"] = old;
		Start("an old manifest", "Scripts: version 6, downloaded before");

		// The next app from the store has newer scripts than the last download.
		s_OwnVersion = 7;
		Start("a new app", "Scripts: version 7, from the app");
		s_OwnVersion = 1;

		// The scripts are for the next app. This one asks for api 1 only, and does not take another by mistake.
		Clean();
		Publish(8, s_Main, s_Text, 2);
		Start("an old app", FromApp, "warning: Scripts: no ");
		Asked("an old app", "manifest.txt");
		s_Files["/1/manifest.txt"] = s_Files["/2/manifest.txt"];
		Start("scripts for another app", FromApp, "warning: Scripts: the manifest is not used: it says \"api 2\", this app needs \"api 1\"");
	}

	// The manifest line by line, each with a right signature.
	static void Lines()
	{
		Clean();
		string right = Body(2, s_Main, s_Text), files = right.Substring(right.IndexOf("version"));
		Publish(2, s_Main, s_Text);

		foreach (string[] c in new[]
		{
			new[] { "format 2\n" + right.Substring(9), "it says \"format 2\", this app needs \"format 1\"" },
			new[] { right.Replace("app tower-game", "app tower-game-test"), "it says \"app tower-game-test\", this app needs \"app tower-game\"" },
			new[] { right.Replace("app tower-game\n", ""), "it says \"lua " },
			new[] { right.Replace("lua " + s_Lua, "lua 5.4"), "it says \"lua 5.4\", this app needs \"lua " + s_Lua + "\"" },
			new[] { right.Replace("lua " + s_Lua + "\n", ""), "it says \"api 1\", this app needs \"lua " + s_Lua + "\"" },
			new[] { right.Replace("version 2", "version two"), "this app does not know the line \"version two\"" },
			new[] { right.Replace("version 2", "version -2"), "this app does not know the line \"version -2\"" },
			new[] { right + "min-app 3\n", "this app does not know the line \"min-app 3\"" },
			new[] { right + "X-NOTE a\n", "this app does not know the line \"X-NOTE a\"" },
			new[] { right.Replace("main.lua", "../main.lua"), "this app does not know the line \"" },
			new[] { right.Replace("main.lua", "main.dll"), "this app does not know the line \"" },
			new[] { right.Replace("\n", "\r\n"), "it says \"format 1" },
		})
		{
			PublishBody(c[0], s_Key);
			Start("a line: " + c[1], FromApp, "warning: Scripts: the manifest is not used: " + c[1]);
		}

		// A tool that changes the ends of the lines, after publish.sh.
		PublishBody(right, s_Key);
		s_Files["/1/manifest.txt"] = Bytes(Encoding.UTF8.GetString(s_Files["/1/manifest.txt"]).Replace("\n", "\r\n"));
		Start("other ends of the lines", FromApp, "warning: Scripts: the manifest is not used: it says \"format 1");

		// Every line is signed, the first and those for later too.
		PublishBody(right + "x-note one\n", s_Key);
		s_Files["/1/manifest.txt"] = Bytes(Encoding.UTF8.GetString(s_Files["/1/manifest.txt"]).Replace("x-note one", "x-note two"));
		Start("a changed x- line", FromApp, "warning: Scripts: the manifest is not used: the signature is wrong");

		PublishBody(right.Substring(0, 9) + "x-from-later 1\n" + right.Substring(9) + "x-note a new line, with version 9\n", s_Key);
		Start("lines for later", "Scripts: version 2, new");
	}

	static void Keys()
	{
		Clean();
		Publish(2, s_Main, s_Text);
		Start("the first key", "Scripts: version 2, new");
		var first = s_Key;
		PublishBody(Body(3, s_Main, s_Text), s_SecondKey);
		Start("the second key", "Scripts: version 3, new");

		// The first key was stolen. The next app knows the second and a new one: nothing that the first signed counts, also not on the disk.
		PublishBody(Body(999999999, s_Main, s_Text), s_Key);
		Start("what the thief signed", "Scripts: version 999999999, new");
		s_Key = new RSACryptoServiceProvider(2048);
		PublishBody(Body(4, s_Main, s_Text), s_SecondKey);
		Start("the app after the theft", "Scripts: version 4, new", "warning: Scripts: the manifest is not used: the signature is wrong");

		// The signature is right, the key is one that others can work out.
		Clean();
		s_Key = new RSACryptoServiceProvider(1024);
		Publish(2, s_Main, s_Text);
		Start("a short key", FromApp, "error: Scripts: element 0 of publicKeys is no public key");
		s_Key = first;

		// A mistake in a key, before the good one and after it, with something to download and without.
		string good = Modulus(s_Key), other = Modulus(s_SecondKey);
		foreach (string[] c in new[]
		{
			new[] { "no hex digit", "x" + other.Substring(1) },
			new[] { "a digit too few", other.Substring(1) },
			new[] { "two digits too few", other.Substring(2) },
			new[] { "a digit too many", other + "1" },
			new[] { "the start is there twice", "Modulus=" + other },
			new[] { "a space after it", other + " " },
			new[] { "a new line after it", other + "\n" },
			new[] { "two spaces before it", "  " + other },
			new[] { "an even number", other.Substring(0, other.Length - 1) + "0" },
			new[] { "empty", "" },
		})
		{
			for (int at = 0; at < 2; at++)
			{
				Clean();
				Publish(2, s_Main, s_Text);
				s_Keys = at == 0 ? new[] { c[1], good } : new[] { good, c[1] };
				string error = "error: Scripts: element " + at + " of publicKeys is no public key, so no update is used: ";
				Start("a key, " + c[0] + ", at " + at, FromApp, error);
				s_Url = "";
				Start("a key, " + c[0] + ", at " + at + ", no URL", FromApp, error);
			}
		}

		Clean();
		Publish(2, s_Main, s_Text);
		s_Keys = new[] { other.ToLowerInvariant(), good.ToLowerInvariant() };
		Start("keys in small letters", "Scripts: version 2, new");
		s_Keys = null;

		// The name that every project starts with.
		foreach (string name in new[] { "my-game", "" })
		{
			Clean();
			s_Name = name;
			PublishBody(Body(2, s_Main, s_Text).Replace("app tower-game", "app " + name), s_Key);
			s_Files["/1/" + Hash(s_Main)] = Bytes(s_Main);
			s_Files["/1/" + Hash(s_Text)] = Bytes(s_Text);
#if UNITY_EDITOR
			Start("the name '" + name + "'", "Scripts: version 2, new", "warning: Scripts: give the game a name of its own");
#else
			Start("the name '" + name + "'", "Scripts: version 2, new");
#endif
			s_Url = "";
			Start("the name '" + name + "', no URL", "Scripts: version 2, downloaded before");
		}
		s_Name = "tower-game";
	}

	// One second is the time of the phone, which can have been busy.
	static void OutOfTime()
	{
		Clean();
		Publish(2, s_Main, s_Text);
		Start("a version", "Scripts: version 2, new");
		Publish(3, "while true do end", s_Text);
		Start("out of time", "Scripts: version 2, downloaded before", "error: Scripts, version 3, new: ");

		Start("out of time: once more", "Scripts: version 2, downloaded before", "error: Scripts, version 3, new: ");
		Start("out of time twice: not again", "Scripts: version 2, downloaded before");
		Start("out of time twice: never", "Scripts: version 2, downloaded before");

		// A version that was slow only once, as the start before left it.
		Clean();
		Publish(2, s_Main, s_Text);
		s_Url = "http://127.0.0.1:1";
		Directory.CreateDirectory(Folder);
		foreach (KeyValuePair<string, byte[]> file in s_Files)
			File.WriteAllBytes(Path.Combine(Folder, Path.GetFileName(file.Key).Replace("manifest.txt", "new")), file.Value);
		File.WriteAllText(Path.Combine(Folder, "failed"), "2 was slow");
		Start("slow once, then it works", "Scripts: version 2, new", "warning: Scripts: no ");
		Start("it stays", "Scripts: version 2, downloaded before", "warning: Scripts: no ");

		// The second try ended the app.
		File.WriteAllText(Path.Combine(Folder, "failed"), "3");
		s_Url = null;
		Publish(3, s_Main, s_Text);
		Start("slow, then it ended the app", "Scripts: version 2, downloaded before");
	}

	/// <summary>One start of the app: what it shows, and the first message in the Console (null: none).</summary>
	static void Start(string what, string status, string message = null, string greeting = null)
	{
		s_Asked.Clear();
		ScriptUpdates app = Launch(30);
		while (MonoBehaviour.Frame())
			Thread.Sleep(1);

		Is(what, status, Status(app));
		if (greeting != null || status == FromApp)
			Is(what + ": greeting", greeting ?? Welcome, Draw(app)[0]);
		string console = s_Console.ToString();
		s_Console.GetStringBuilder().Clear();
		Is(what + ": Console", message ?? "", message == null ? console : console.Substring(0, Math.Min(console.Length, message.Length)));
	}

	static ScriptUpdates Launch(float seconds)
	{
		var app = new GameObject().AddComponent<ScriptUpdates>();
		app.ownScripts = new[] { new TextAsset(s_Compiled ? Dump(s_Main) : s_Main) { name = "main" }, new TextAsset(s_Compiled ? Dump(s_Text) : s_Text) { name = "text" } };
		app.ownVersion = s_OwnVersion;
		app.waitSeconds = seconds;
		app.appName = s_Name;
		app.url = s_Url ?? "http://127.0.0.1:" + s_Port;
		app.publicKeys = s_Keys ?? new[] { s_Modulus ?? Modulus(s_Key), Modulus(s_SecondKey) };
		var start = typeof(ScriptUpdates).GetMethod("Start", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
		app.StartCoroutine((System.Collections.IEnumerator)start.Invoke(app, null));
		while (Status(app).Length == 0 && MonoBehaviour.Frame())
			Thread.Sleep(1);
		return app;
	}

	static string[] Draw(ScriptUpdates app)
	{
		GUILayout.Drawn.Clear();
		typeof(ScriptUpdates).GetMethod("OnGUI", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(app, null);
		return GUILayout.Drawn.ToArray();
	}

	static string Status(ScriptUpdates app)
	{
		return Draw(app)[1];
	}

	static void Is(string what, string expected, string actual)
	{
		s_Check("updates: " + what, expected, actual);
	}

	static void Asked(string what, params string[] files)
	{
		lock (s_Files)
			Is(what + ": asked for", string.Join(" ", files.OrderBy(f => f, StringComparer.Ordinal).ToArray()),
				string.Join(" ", s_Asked.Select(a => a.Substring(a.LastIndexOf('/') + 1)).OrderBy(f => f, StringComparer.Ordinal).ToArray()));
	}

	static void Clean()
	{
		s_Url = null;
		s_OwnVersion = 1;
		lock (s_Files)
			s_Files.Clear();
		if (Directory.Exists(Application.persistentDataPath))
			Directory.Delete(Application.persistentDataPath, true);
	}

	// ---- the other side ----------------------------------------------------------------------------------------------

	static string Modulus(RSACryptoServiceProvider key)
	{
		return BitConverter.ToString(key.ExportParameters(false).Modulus).Replace("-", "");
	}

	// What publish.sh does.
	static void Publish(int version, string main, string text, int api = 1)
	{
		lock (s_Files)
		{
			s_Files["/" + api + "/" + Hash(main)] = Bytes(main);
			s_Files["/" + api + "/" + Hash(text)] = Bytes(text);
		}

		PublishBody(Body(version, main, text, api), s_Key, api);
	}

	static string Body(int version, string main, string text, int api = 1)
	{
		return "format 1\napp tower-game\nlua " + s_Lua + "\napi " + api + "\nversion " + version + "\n" + Hash(main) + " main.lua\n" + Hash(text) + " text.lua\n";
	}

	static void PublishBody(string body, RSACryptoServiceProvider key, int api = 1)
	{
		string signature;
		using (SHA256 sha = SHA256.Create())
			signature = Convert.ToBase64String(key.SignData(Bytes(body), sha));

		int first = body.IndexOf('\n') + 1;
		lock (s_Files)
			s_Files["/" + api + "/manifest.txt"] = Bytes(body.Substring(0, first) + signature + "\n" + body.Substring(first));
	}

	static byte[] Bytes(string text)
	{
		return Encoding.UTF8.GetBytes(text);
	}

	static string Hash(string text)
	{
		using (SHA256 sha = SHA256.Create())
			return BitConverter.ToString(sha.ComputeHash(Bytes(text))).Replace("-", "").ToLowerInvariant();
	}

	static string Dump(string code)
	{
		var script = new Script();
		var dump = new MemoryStream();
		script.Dump(script.LoadString(code), dump);
		return "MoonSharp_dump_b64::" + Convert.ToBase64String(dump.ToArray());
	}

	static void Serve(TcpListener listener)
	{
		try
		{
			while (true)
			{
				TcpClient client = listener.AcceptTcpClient();
				new Thread(() => Answer(client)) { IsBackground = true }.Start();
			}
		}
		catch (Exception)
		{
			// The listener has stopped.
		}
	}

	static void Answer(TcpClient client)
	{
		try
		{
			using (client)
			{
				Stream stream = client.GetStream();
				string ask = "";
				for (int c; !ask.EndsWith("\r\n\r\n") && (c = stream.ReadByte()) >= 0; )
					ask += (char)c;

				string path = ask.Split(' ')[1];
				byte[] data;
				bool found;

				lock (s_Files)
				{
					s_Asked.Add(path);
					found = s_Files.TryGetValue(path, out data);
				}

				if (path == s_Stalled)
					s_GoOn.WaitOne();

				data = found ? data : Bytes("not found");
				byte[] head = Bytes("HTTP/1.0 " + (found ? "200 OK" : "404 Not Found") + "\r\nContent-Length: " + data.Length + "\r\n\r\n");
				stream.Write(head, 0, head.Length);
				stream.Write(data, 0, path == s_Cut ? data.Length / 2 : data.Length);
				for (; path == s_Endless; Interlocked.Add(ref s_Sent, data.Length))
					stream.Write(data, 0, data.Length); // until the app closes the connection
			}
		}
		catch (Exception)
		{
			// The app has closed the connection.
		}
	}
}
