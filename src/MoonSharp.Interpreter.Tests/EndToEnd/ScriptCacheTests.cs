using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	[TestFixture]
	public class ScriptCacheTests
	{
		// Longer than the texts that no cache takes, with an error at a known place, a name for each function and constants of each kind.
		static readonly string s_Text = @"
			local prices = { sword = 164, bow = 12.25, shield = -7, name = 'shop', open = true }
			local function sum(t) local s = 0 for k, v in pairs(t) do if type(v) == 'number' then s = s + v end end return s end
			function broken(t) return t.x.y end
			function where() return debug.getinfo(sum, 'S').short_src, debug.getinfo(sum, 'S').linedefined end
			function total() return sum(prices) end
			return total()
			" + new string('-', 5000);

		sealed class Memory
		{
			public readonly Dictionary<string, byte[]> Entries = new Dictionary<string, byte[]>();
			public int Writes;

			public ScriptCache Open(string version = "1")
			{
				return new ScriptCache(name => { lock (Entries) return Entries.ContainsKey(name) ? Entries[name] : null; },
					(name, bytes) => { lock (Entries) { Entries[name] = bytes; Writes++; } }, version);
			}
		}

		static Script New(ScriptCache cache, LuaVersion version = LuaVersion.Lua55)
		{
			var script = new Script(CoreModules.Preset_Complete, version);
			script.Options.ScriptCache = cache;
			return script;
		}

		static void AssertHits(ScriptCache cache, int hits, int misses)
		{
			Assert.AreEqual(hits + " and " + misses, cache.Hits + " and " + cache.Misses);
		}

		// What a script and an error in it show.
		static string Shown(ScriptCache cache, string name)
		{
			Script script = New(cache);
			DynValue total = script.DoString(s_Text, null, name);
			var error = Assert.Throws<ScriptRuntimeException>(() => script.Call(script.Globals["broken"], new Table(script)));
			return total.Number.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\n" + error.DecoratedMessage + "\n" + script.Call(script.Globals["where"])
				+ "\n" + string.Join("\n", error.CallStack.Select(f => f.ToString()).ToArray()) + "\n" + script.GetSourceCode(script.SourceCodeCount - 1).Code.Length;
		}

		[Test]
		public void ScriptCache_ALaterStartShowsTheSame()
		{
			var memory = new Memory();
			string without = Shown(null, "shop.lua");
			ScriptCache first = memory.Open();

			Assert.AreEqual(without, Shown(first, "shop.lua"));
			AssertHits(first, 0, 1);
			first.Save();
			Assert.AreEqual(1, memory.Entries.Count);

			ScriptCache later = memory.Open();
			Assert.AreEqual(without, Shown(later, "shop.lua"));
			AssertHits(later, 1, 0);

			// The name is not in the entry: the same text as another file gives errors with that name.
			Assert.AreEqual(without.Replace("shop.lua", "copy.lua"), Shown(later, "copy.lua"));
			AssertHits(later, 2, 0);
		}

		[Test]
		public void ScriptCache_WhatChangesTheCodeIsAnotherEntry()
		{
			var memory = new Memory();
			ScriptCache cache = memory.Open();
			Action<Script> load = script => { script.LoadString(s_Text); cache.Save(); };

			load(New(cache));
			load(New(cache, LuaVersion.Lua52));
			Script other = New(cache);
			other.Options.UseLuaErrorLocations = !other.Options.UseLuaErrorLocations;
			load(other);
			other = New(cache);
			other.Options.LuauFeatures = other.Options.LuauFeatures == LuauFeatures.None ? LuauFeatures.All : LuauFeatures.None;
			load(other);
			New(cache).LoadString(s_Text + " ");
			cache.Save();
			AssertHits(cache, 0, 5);
			Assert.AreEqual(5, memory.Entries.Count);

			cache = memory.Open("2");
			New(cache).LoadString(s_Text);
			AssertHits(cache, 0, 1);

			cache = memory.Open();
			New(cache).LoadString(s_Text);
			New(cache, LuaVersion.Lua52).LoadString(s_Text);
			AssertHits(cache, 2, 0);
		}

		[Test]
		public void ScriptCache_ADamagedEntryIsCompiledAndWrittenAgain()
		{
			var memory = new Memory();
			ScriptCache cache = memory.Open();
			New(cache).LoadString(s_Text);
			cache.Save();
			string name = memory.Entries.Keys.Single();
			byte[] right = memory.Entries[name];

			for (int k = 0; k < right.Length; k++)
			{
				byte[] damaged = (byte[])right.Clone();
				damaged[k] ^= (byte)(1 << (k & 7));
				AssertCompiled(memory, name, damaged, right);
			}

			for (int length = 0; length < right.Length; length += 13)
				AssertCompiled(memory, name, right.Take(length).ToArray(), right);

			AssertCompiled(memory, name, new byte[right.Length], right);
			AssertCompiled(memory, name, right.Concat(new byte[1]).ToArray(), right);

			// The entry of one text under the name of another.
			cache = memory.Open();
			New(cache).LoadString("return 1 " + s_Text.Substring(s_Text.IndexOf("--")));
			cache.Save();
			AssertCompiled(memory, name, memory.Entries.First(e => e.Key != name).Value, right);
		}

		static void AssertCompiled(Memory memory, string name, byte[] damaged, byte[] right)
		{
			memory.Entries[name] = damaged;
			ScriptCache cache = memory.Open();
			Assert.AreEqual(169.25, New(cache).DoString(s_Text).Number);
			AssertHits(cache, 0, 1);
			cache.Save();
			CollectionAssert.AreEqual(right, memory.Entries[name]);
		}

		[Test]
		public void ScriptCache_WhatDoesNotUseIt()
		{
			var memory = new Memory();
			ScriptCache cache = memory.Open();

			New(cache).DoString("return 1"); // too short
			New(cache).CheckString(s_Text);
			Assert.Throws<SyntaxErrorException>(() => New(cache).LoadString(s_Text + "\nreturn return"));

			Script script = New(cache);
			script.Globals["text"] = s_Text;
			Assert.AreEqual(169.25, script.DoString("return load(text)()").Number);

			script = New(cache);
			script.Options.BinaryChunks = BinaryChunks.Refused;
			script.LoadString(s_Text);

			script = New(cache);
			script.Options.HotReload = true;
			script.LoadString(s_Text, null, "shop.lua");

			// Two halves of surrogate pairs that would be the same bytes.
			foreach (int half in new[] { 0xd800, 0xd801 })
			{
				string text = ((char)half).ToString();
				Assert.AreEqual(text, New(cache).DoString("local s = '" + text + "' " + s_Text.Replace("return total()", "return s")).String);
			}

			int used = 0;
#if UNITY_5_3_OR_NEWER && !UNITY_EDITOR && !DEVELOPMENT_BUILD && !MOONSHARP_HOT_RELOAD
			used = 1; // no hot reload in a release build of Unity (NoReload.cs), so the option changes nothing there
#endif
			cache.Save();
			AssertHits(cache, 0, used);
			Assert.AreEqual(used, memory.Entries.Count);
		}

		// As one byte for each character, like that of a text which was compiled.
		[Test]
		public void ScriptCache_TheTextTakesNoMoreMemory()
		{
			string text = s_Text + "--" + new string('x', 100000);
			var memory = new Memory();
			var held = new long[2];

			for (int start = 0; start < 2; start++)
			{
				ScriptCache cache = memory.Open();
				Script script = New(cache);
				long before = script.MeasureMemory();
				DynValue function = script.LoadString(text);
				script.Globals["held"] = function; // a measurement counts what the script can reach
				held[start] = script.MeasureMemory() - before;
				Assert.AreEqual(169.25, script.Call(function).Number);
				AssertHits(cache, start, 1 - start);
				cache.Save();
			}

			foreach (long bytes in held)
				Assert.IsTrue(bytes > 100000 && bytes < 150000, held[0] + " and " + held[1]);
		}

		[Test]
		public void ScriptCache_AnEntryThatTheCheckRefusesIsNotWrittenAgain()
		{
			// So many loops in each other that the check of the dump gives up.
			var text = new System.Text.StringBuilder("local x = 3 ");
			for (int k = 0; k < 100; k++) text.Append("for i = 1, 1 do local y = i ");
			text.Append("x = x + 1 ").Append(string.Concat(Enumerable.Repeat("end ", 100).ToArray())).Append("return x").Append(' ', 5000);
			var memory = new Memory();

			for (int start = 0; start < 2; start++)
			{
				ScriptCache cache = memory.Open();
				Assert.AreEqual(4, New(cache).DoString(text.ToString()).Number);
				AssertHits(cache, 0, 1);
				cache.Save();
				Assert.AreEqual(1, memory.Writes);
			}
		}

		[Test]
		public void ScriptCache_AFileOfTheLoaderUsesIt()
		{
			var memory = new Memory();

			for (int start = 0; start < 2; start++)
			{
				ScriptCache cache = memory.Open();
				Script script = New(cache);
				script.Options.ScriptLoader = new MoonSharp.Interpreter.Loaders.UnityAssetsScriptLoader(new Dictionary<string, string>
				{
					{ "shop.lua", "#!/usr/bin/lua" + s_Text.Replace("return total()", "return { total = total() }") },
				});
				Assert.AreEqual(169.25, script.DoString("return require('shop').total").Number);
				cache.Save();
				AssertHits(cache, start, 1 - start);
			}
		}

		[Test]
		public void ScriptCache_AFailingPlaceDoesNoHarm()
		{
			var cache = new ScriptCache(name => { throw new IOException("read"); }, (name, bytes) => { throw new IOException("write"); }, null);
			Assert.AreEqual(169.25, New(cache).DoString(s_Text).Number);
			cache.Save();
			AssertHits(cache, 0, 1);
		}

		[Test]
		public void ScriptCache_AnInterruptedLoadStaysInterrupted()
		{
			var memory = new Memory();
			string text = "local t = {}\n" + string.Concat(Enumerable.Range(0, 60000).Select(k => "t[" + k + "] = " + k + " + #t\n").ToArray());
			ScriptCache cache = memory.Open();
			Script before = New(cache);
			before.Options.ScriptLoader = new MoonSharp.Interpreter.Loaders.UnityAssetsScriptLoader(new Dictionary<string, string> { { "long.lua", text } });
			before.LoadFile("long.lua");
			cache.Save();
			Assert.AreEqual(1, memory.Entries.Count);

			cache = memory.Open();
			Script script = New(cache);
			script.Options.ScriptLoader = new MoonSharp.Interpreter.Loaders.UnityAssetsScriptLoader(new Dictionary<string, string> { { "long.lua", text } });
			script.Options.InterruptHandler = n => true;
			Assert.Throws<ScriptInterruptedException>(() => script.DoString("return loadfile('long.lua')"));
			AssertHits(cache, 0, 0);
		}

		[Test]
		public void ScriptCache_WritesByItselfWhileTheScriptRuns()
		{
			var written = new ManualResetEvent(false);
			byte[] entry = null;
			var cache = new ScriptCache(name => null, (name, bytes) => { entry = bytes; written.Set(); }, "1");
			Script script = New(cache);
			script.DoString(s_Text);

			for (int k = 0; k < 2000 && !written.WaitOne(10); k++)
				Assert.AreEqual(169.25, script.Call(script.Globals["total"]).Number);

			Assert.IsNotNull(entry);
			var other = new ScriptCache(name => entry, (name, bytes) => { }, "1");
			Assert.AreEqual(169.25, New(other).DoString(s_Text).Number);
			AssertHits(other, 1, 0);
		}

		[Test]
		public void ScriptCache_AFolder()
		{
			string folder = Path.Combine(Path.GetTempPath(), "moonsharp-" + Guid.NewGuid().ToString("N"));

			try
			{
				ScriptCache cache = null;

				for (int start = 0; start < 2; start++)
				{
					cache = new ScriptCache(Path.Combine(folder, "lua"), "1");
					Assert.AreEqual(169.25, New(cache).DoString(s_Text).Number);
					cache.Save();
					AssertHits(cache, start, 1 - start);
				}

				folder = Path.Combine(folder, "lua");
				string oldest = Directory.GetFiles(folder).Single();
				StringAssert.EndsWith(".luacache", oldest);
				File.SetLastWriteTimeUtc(oldest, DateTime.UtcNow.AddDays(-3));
				string foreign = Path.Combine(folder, "save.dat"), half = Path.Combine(folder, "0.luacache.tmp");
				File.WriteAllText(foreign, "x");
				File.WriteAllText(half, "x");
				File.SetLastWriteTimeUtc(half, DateTime.UtcNow.AddDays(-4));

				// Room for two: the oldest and what a crash left go, and what is not of the cache stays.
				cache.MaxBytes = new FileInfo(oldest).Length * 2 + 100;
				New(cache).LoadString("local a = 1 " + s_Text);
				New(cache).LoadString("local b = 1 " + s_Text);
				cache.Save();
				Assert.IsFalse(File.Exists(oldest));
				Assert.IsFalse(File.Exists(half));
				Assert.IsTrue(File.Exists(foreign));
				Assert.AreEqual(3, Directory.GetFiles(folder).Length);

				// One that is used again is young again.
				foreach (string file in Directory.GetFiles(folder, "*.luacache"))
					File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-3));
				New(cache).LoadString("local a = 1 " + s_Text);
				cache.Save();
				Assert.AreEqual(1, Directory.GetFiles(folder, "*.luacache").Count(f => DateTime.UtcNow - File.GetLastWriteTimeUtc(f) < TimeSpan.FromHours(1)));
			}
			finally
			{
				string own = folder.EndsWith("lua") ? Path.GetDirectoryName(folder) : folder;

				if (Directory.Exists(own))
					Directory.Delete(own, true);
			}
		}
	}
}
