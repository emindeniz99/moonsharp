using System;
using System.Collections.Generic;
using MoonSharp.Interpreter.Loaders;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// require and the package table as Lua 5.2 defines them (manual §6.3), where hosts depend on it:
	/// package.preload, package.path, package.searchers, package.loaded and the "not found" message.
	/// </summary>
	[TestFixture]
	public class RequireTests
	{
		/// <summary>Serves module sources from a dictionary, through ScriptLoaderBase's path templates.</summary>
		sealed class FilesLoader : ScriptLoaderBase
		{
			readonly Dictionary<string, string> m_Files;

			public FilesLoader(Dictionary<string, string> files, params string[] paths)
			{
				m_Files = files;
				ModulePaths = paths.Length > 0 ? paths : null;
			}

			public override object LoadFile(string file, Table globalContext) { return m_Files[file]; }
			public override bool ScriptFileExists(string name) { return m_Files.ContainsKey(name); }
		}

		static Script NewScript(IScriptLoader loader)
		{
			var s = new Script();
			s.Options.ScriptLoader = loader;
			return s;
		}

		static Table Package(Script s)
		{
			return s.Globals.Get("package").Table;
		}

		[Test]
		public void AModuleThatDoesNotCompileGivesItsOwnChunkAndLine()
		{
			Script s = NewScript(new FilesLoader(new Dictionary<string, string> { ["broken"] = "x = 1\ny = = 2" }, "?"));
			var ex = Assert.Catch<InterpreterException>(() => s.DoString("return require('broken')", null, "main.lua"));
			Assert.AreEqual("broken", ex.ChunkName);
			Assert.AreEqual(2, ex.Line);
		}

		// lua skips the first line of a file when it starts with '#', not only "#!": a note of a generator, a line for a
		// tool. Text that load is given is no file, and neither is an expression that starts with the length operator.
		[Test]
		public void AFileMayStartWithALineThatStartsWithAHash()
		{
			var files = new Dictionary<string, string>
			{
				["note"] = "# made by a tool\nreturn 7", ["bang"] = "#!/usr/bin/lua\nreturn 8", ["only"] = "# nothing else",
				["bom"] = "\uFEFF# with a mark\nreturn 9", ["second"] = "return 1\n# no comment here",
			};

			foreach (LuaVersion version in new[] { LuaVersion.Lua55, LuaVersion.Lua52 })
			{
				var s = new Script(CoreModules.Preset_Complete, version);
				s.Options.ScriptLoader = new FilesLoader(files, "?");

				Assert.AreEqual("7 8 0 9 7 7", s.DoString(@"
					local t = { loadfile('note')(), loadfile('bang')(), select('#', loadfile('only')()), dofile('bom'), require('note'), dofile('note') }
					return table.concat(t, ' ')").String);
				Assert.AreEqual(2, s.DoFile("note").Number + s.DoString("local t = {1, 2, 3, 4, 5} return #t - 10").Number);
				Assert.IsTrue(s.DoString("return loadfile('second') == nil and load('# made by a tool\\nreturn 7') == nil").Boolean);
				s.Globals["t"] = new Table(s, DynValue.NewNumber(1), DynValue.NewNumber(2), DynValue.NewNumber(3));
				Assert.AreEqual(3, s.CreateDynamicExpression("#t").Evaluate(null).Number, "an expression");
			}
		}

		// Hosts register modules written in C# in package.preload, and they are found before any file.
		[Test]
		public void Preload_HostFunctionIsTheLoader()
		{
			Script s = NewScript(new FilesLoader(new Dictionary<string, string> { { "config", "return 'file'" } }, "?"));
			int calls = 0;

			Package(s).Get("preload").Table["config"] = DynValue.NewCallback((c, a) =>
			{
				calls++;
				return DynValue.NewString("host " + a[0].String);
			});

			DynValue r = s.DoString("return require('config'), require('config'), package.loaded.config");

			Assert.AreEqual("host config", r.Tuple[0].String);
			Assert.AreEqual("host config", r.Tuple[1].String);
			Assert.AreEqual("host config", r.Tuple[2].String);
			Assert.AreEqual(1, calls, "a loaded module is not loaded again");
		}

		// The message names everything require tried, so a wrong path is visible, and the position is
		// the caller's, not a line inside require.
		[Test]
		public void NotFound_ListsWhatWasTriedAtTheCallersPosition()
		{
			Script s = NewScript(new FilesLoader(new Dictionary<string, string>(), "lib/?.lua", "?"));

			DynValue r = s.DoString(@"
				local ok, e = pcall(function()
					return require('a.b')
				end)
				local ok2, e2 = pcall(require, 'c')
				return e, e2", null, "main");

			StringAssert.StartsWith("main:(3,", r.Tuple[0].String);
			StringAssert.EndsWith("): module 'a.b' not found:\n\tno field package.preload['a.b']\n\tno file 'lib/a/b.lua'\n\tno file 'a/b'", r.Tuple[0].String);
			Assert.AreEqual("module 'c' not found:\n\tno field package.preload['c']\n\tno file 'lib/c.lua'\n\tno file 'c'", r.Tuple[1].String);
		}

		/// <summary>Resolves module names without paths, as hosts that keep modules in memory do.</summary>
		sealed class NamesLoader : IScriptLoader
		{
			public object LoadFile(string file, Table globalContext) { return "return 'named'"; }
			public string ResolveFileName(string filename, Table globalContext) { return filename; }
			public string ResolveModuleName(string modname, Table globalContext) { return modname == "known" ? modname : null; }
		}

		// A loader that does not resolve names through paths still says which loader was asked.
		[Test]
		public void NotFound_NamesALoaderWithoutPaths()
		{
			Script s = NewScript(new NamesLoader());

			DynValue r = s.DoString("local ok, e = pcall(require, 'x') return require('known'), e");

			Assert.AreEqual("named", r.Tuple[0].String);
			Assert.AreEqual("module 'x' not found:\n\tno field package.preload['x']\n\tno module 'x' in NamesLoader", r.Tuple[1].String);
		}

		// Lua 5.2: when the module stores its value in package.loaded itself and returns nothing, require
		// returns that value; only when there is none does it store true.
		private class BrokenLoader : ScriptLoaderBase
		{
			public BrokenLoader()
			{
				ModulePaths = new[] { "?.lua" };
			}

			public override bool ScriptFileExists(string name)
			{
				return name == "locked.lua" ? true : throw new InvalidOperationException("no connection");
			}

			public override object LoadFile(string file, Table globalContext)
			{
				throw new UnauthorizedAccessException();
			}
		}

		// The loader's own exception went through pcall and ended the host. dofile and loadfile made a Lua error of it.
		[Test]
		public void LoaderThatFails_IsALuaError()
		{
			var script = new Script();
			script.Options.ScriptLoader = new BrokenLoader();
			DynValue r = script.DoString(@"
				local _, a = pcall(require, 'locked')
				local _, b = pcall(require, 'other')
				return a, b");

			Assert.AreEqual("error loading module 'locked' from file 'locked.lua':\n\tPermission denied", r.Tuple[0].String);
			Assert.AreEqual("error loading module 'other':\n\tno connection", r.Tuple[1].String);
		}

		// Lua 5.2 and 5.5 put the module and its file before the message of a module that does not compile. A library
		// with a file that Lua 5.5 refuses (vstruct 2.1.1 assigns to a loop variable) showed the difference.
		[EveryLuaVersion]
		[Test]
		public void ModuleWithASyntaxError_NamesTheModuleAndItsFile()
		{
			Script s = NewScript(new FilesLoader(new Dictionary<string, string> { { "bad", "local x = = 1" } }, "?"));
			s.Options.UseLuaErrorLocations = true;

			Assert.AreEqual("error loading module 'bad' from file 'bad':\n\tbad:1: unexpected symbol near '='",
				s.DoString("return select(2, pcall(require, 'bad'))").String);
			Assert.AreEqual("error loading module 'bad' from file 'bad':\n\tbad:1: unexpected symbol near '='",
				Assert.Throws<SyntaxErrorException>(() => s.DoString("require 'bad'")).DecoratedMessage);
		}

		[Test]
		public void Loaded_ModuleThatFillsPackageLoadedItself()
		{
			Script s = NewScript(new FilesLoader(new Dictionary<string, string>
			{
				{ "self", "package.loaded[...] = { tag = 'self' }" },
				{ "none", "local x = 1" },
			}, "?"));

			DynValue r = s.DoString("return require('self').tag, require('self') == package.loaded.self, require('none')");

			Assert.AreEqual("self", r.Tuple[0].String);
			Assert.AreEqual(true, r.Tuple[1].Boolean);
			Assert.AreEqual(true, r.Tuple[2].Boolean);
		}

		// A module that fails is not cached, so a later require runs it again (Lua 5.2), and false in
		// package.loaded does not count as loaded.
		[Test]
		public void Loaded_FailedAndFalseModulesLoadAgain()
		{
			Script s = NewScript(new FilesLoader(new Dictionary<string, string>
			{
				{ "flaky", "tries = (tries or 0) + 1 if tries == 1 then error('first') end return tries" },
			}, "?"));

			DynValue r = s.DoString(@"
				local ok = pcall(require, 'flaky')
				local second = require('flaky')
				package.loaded.flaky = false
				return ok, second, require('flaky')");

			Assert.AreEqual(false, r.Tuple[0].Boolean);
			Assert.AreEqual(2.0, r.Tuple[1].Number);
			Assert.AreEqual(3.0, r.Tuple[2].Number);
		}

		// A module may require other modules while it loads. A cycle ends in an error, as in Lua 5.2,
		// instead of hanging or crashing the host.
		[Test]
		public void Loaded_NestedAndCyclicRequires()
		{
			Script s = NewScript(new FilesLoader(new Dictionary<string, string>
			{
				{ "outer", "return { inner = require('inner'), name = 'outer' }" },
				{ "inner", "return { name = 'inner', outerLoaded = package.loaded.outer ~= nil }" },
				{ "a", "return require('b')" },
				{ "b", "return require('a')" },
			}, "?"));

			DynValue r = s.DoString(@"
				local o = require('outer')
				local ok, e = pcall(require, 'a')
				return o.name, o.inner.name, o.inner.outerLoaded, ok, e");

			Assert.AreEqual("outer", r.Tuple[0].String);
			Assert.AreEqual("inner", r.Tuple[1].String);
			Assert.AreEqual(false, r.Tuple[2].Boolean);
			Assert.AreEqual(false, r.Tuple[3].Boolean);
			StringAssert.EndsWith("stack overflow", r.Tuple[4].String);
		}

		// Searchers written in Lua extend require (module bundlers, other languages compiled to Lua);
		// package.loaders is the Lua 5.1 name that Lua 5.2 still provides.
		[Lua52] // package.loaders
		[Test]
		public void Searchers_LuaSearcherFindsModules()
		{
			Script s = NewScript(new FilesLoader(new Dictionary<string, string>(), "?"));

			DynValue r = s.DoString(@"
				table.insert(package.searchers, function(name)
					if name == 'virtual' then
						return function(n, extra) return n .. extra end, '!'
					end
					return '\n\tno virtual module ' .. name
				end)
				local ok, e = pcall(require, 'missing')
				return require('virtual'), e, rawequal(package.loaders, package.searchers), #package.searchers");

			Assert.AreEqual("virtual!", r.Tuple[0].String);
			Assert.AreEqual("module 'missing' not found:\n\tno field package.preload['missing']\n\tno file 'missing'\n\tno virtual module missing", r.Tuple[1].String);
			Assert.AreEqual(true, r.Tuple[2].Boolean);
			Assert.AreEqual(3.0, r.Tuple[3].Number);
		}

		[Test]
		public void Searchers_MustBeATable()
		{
			Script s = NewScript(new FilesLoader(new Dictionary<string, string>(), "?"));

			DynValue r = s.DoString("package.searchers = nil local ok, e = pcall(require, 'x') return e");

			Assert.AreEqual("'package.searchers' must be a table", r.String);
		}

		// The results of Lua 5.2.4. A loader that does not read package.path does not mind.
		[Test]
		public void Path_MustBeAString()
		{
			var files = new Dictionary<string, string> { { "5", "return 'five'" }, { "x", "return 'x'" } };
			const string code = "package.path = {0} local ok, e = pcall(require, 'x') return e";
			const string error = "'package.path' must be a string";

			Assert.AreEqual(error, NewScript(new FilesLoader(files, "?")).DoString(code.Replace("{0}", "nil")).String);
			Assert.AreEqual(error, NewScript(new FilesLoader(files, "?")).DoString(code.Replace("{0}", "{ }")).String);
			Assert.AreEqual("five", NewScript(new FilesLoader(files, "?")).DoString(code.Replace("{0}", "5")).String);

			var ownPaths = new FilesLoader(files, "?") { IgnoreLuaPathGlobal = true };
			Assert.AreEqual("x", NewScript(ownPaths).DoString(code.Replace("{0}", "nil")).String);
		}

		// A module can yield while it loads, wherever it comes from.
		[Test]
		public void Preload_LoaderCanYield()
		{
			Script s = new Script();

			DynValue r = s.DoString(@"
				package.preload.slow = function() return coroutine.yield(1) * 2 end
				local co = coroutine.wrap(function() return require('slow') end)
				local first = co()
				local second = co(21)
				return first, second, package.loaded.slow");

			Assert.AreEqual(1.0, r.Tuple[0].Number);
			Assert.AreEqual(42.0, r.Tuple[1].Number);
			Assert.AreEqual(42.0, r.Tuple[2].Number);
		}

		// Hosts often set ModulePaths, or a new loader, after creating the Script. Those paths stay in use
		// when a script adds its own to package.path, after the ones in package.path.
		[Test]
		public void Path_ScriptPathsAddToPathsSetLaterByTheHost()
		{
			Script s = NewScript(new FilesLoader(new Dictionary<string, string>
			{
				{ "host/h.lua", "return 'h'" },
				{ "extra/e.lua", "return 'e'" },
			}, "host/?.lua"));

			DynValue r = s.DoString("package.path = package.path .. ';extra/?.lua' return require('h'), require('e'), package.path");

			Assert.AreEqual("h", r.Tuple[0].String);
			Assert.AreEqual("e", r.Tuple[1].String);
			Assert.AreEqual(";extra/?.lua", r.Tuple[2].String);
		}

		// package.path is searched in its own order, and the LUA_PATH global keeps replacing ModulePaths.
		[Test]
		public void Path_OrderAndTheLuaPathGlobal()
		{
			Script s = NewScript(new FilesLoader(new Dictionary<string, string>
			{
				{ "host/m.lua", "return 'host'" },
				{ "mine/m.lua", "return 'mine'" },
				{ "old/o.lua", "return 'old'" },
			}, "host/?.lua"));

			DynValue r = s.DoString(@"
				package.path = 'mine/?.lua'
				LUA_PATH = 'old/?.lua'
				local ok, e = pcall(require, 'none')
				return require('m'), require('o'), e");

			Assert.AreEqual("mine", r.Tuple[0].String);
			Assert.AreEqual("old", r.Tuple[1].String);
			Assert.AreEqual("module 'none' not found:\n\tno field package.preload['none']\n\tno file 'mine/none.lua'\n\tno file 'old/none.lua'", r.Tuple[2].String);
		}

		// IgnoreLuaPathGlobal keeps the search to the host's ModulePaths, against package.path as well.
		[Test]
		public void Path_IgnoredWithTheLuaPathGlobal()
		{
			var loader = new FilesLoader(new Dictionary<string, string> { { "extra/e.lua", "return 'e'" } }, "host/?.lua");
			loader.IgnoreLuaPathGlobal = true;
			Script s = NewScript(loader);

			DynValue r = s.DoString("package.path = 'extra/?.lua' local ok, e = pcall(require, 'e') return ok, e");

			Assert.AreEqual(false, r.Tuple[0].Boolean);
			Assert.AreEqual("module 'e' not found:\n\tno field package.preload['e']\n\tno file 'host/e.lua'", r.Tuple[1].String);
		}

		// A script in Resources requires another one without any setup by the host. The loader keeps
		// only the file name of a path, so "game.data" is the script "data".
		[Test]
		public void UnityAssetsLoader_RequireWithoutSetup()
		{
			var scripts = new Dictionary<string, string>
			{
				{ "util", "return 'util.lua'" }, { "data.lua", "return 'data.lua.txt'" }, { "main", "return require 'util', require 'game.data'" }
			};
			Script s = NewScript(new UnityAssetsScriptLoader(scripts));

			DynValue r = s.DoFile("main.lua");

			Assert.AreEqual("util.lua", r.Tuple[0].String);
			Assert.AreEqual("data.lua.txt", r.Tuple[1].String);

			string error = Assert.Throws<ScriptRuntimeException>(() => s.DoString("require 'other'")).Message;
			StringAssert.Contains("no file 'other'", error);
			StringAssert.Contains("no file 'other.lua'", error);
		}

		// The script gets the name of its file, util.lua: a debugger finds the file by it, and errors show it.
		[Test]
		public void UnityAssetsLoader_RequireNamesTheScriptAfterItsFile()
		{
			var scripts = new Dictionary<string, string> { { "util", "return function() error('here') end" } };
			Script s = NewScript(new UnityAssetsScriptLoader(scripts));

			string error = Assert.Throws<ScriptRuntimeException>(() => s.DoString("require 'util' ()")).DecoratedMessage;
			StringAssert.StartsWith("util.lua:", error);
		}

		// The paths that a host sets replace the default ones, so nothing changes for it.
		[Test]
		public void UnityAssetsLoader_PathAndPreload()
		{
			var scripts = new Dictionary<string, string> { { "util", "return 'util'" } };
			Script s = NewScript(new UnityAssetsScriptLoader(scripts) { ModulePaths = new[] { "lib_?" } });

			DynValue r = s.DoString(@"
				package.preload.game = function() return 'game' end
				local ok = pcall(require, 'util')
				package.path = '?'
				return ok, require('util'), require('game')");

			Assert.AreEqual(false, r.Tuple[0].Boolean, "the host's paths do not name this script");
			Assert.AreEqual("util", r.Tuple[1].String);
			Assert.AreEqual("game", r.Tuple[2].String);
		}

		// Unity names an asset after its file without the last extension: "util" is util.lua as the Unity
		// package imports it, "main.lua" is main.lua.txt.
		[Test]
		public void UnityAssetsLoader_LuaExtension()
		{
			var scripts = new Dictionary<string, string>
			{
				{ "util", "return 'util.lua'" }, { "main.lua", "return 'main.lua.txt'" }, { "main", "return 'main.lua'" }
			};
			var loader = new UnityAssetsScriptLoader(scripts) { ModulePaths = new[] { "scripts/?.lua" } };
			Script s = NewScript(loader);

			Assert.AreEqual("util.lua", s.DoString("return require('game.util')").String);
			Assert.AreEqual("util.lua", s.DoFile("scripts/util.lua").String);
			Assert.AreEqual("main.lua.txt", s.DoFile("main.lua").String, "the exact name comes first");
			Assert.IsFalse(loader.ScriptFileExists("other.lua"));
			StringAssert.Contains("'other.lua'", Assert.Throws<Exception>(() => s.DoFile("other.lua")).Message);
		}

		// Lua 5.4 and later: package.preload gives the loader ':preload:'. require returns the module alone in both versions.
		[Test]
		public void Require_GivesALoaderItsExtraValue()
		{
			const string code = @"
				package.preload.pre = function(name, extra) return name .. tostring(extra) end
				package.preload.none = function() end
				local function all(...) local t = { select('#', ...), ... } for i = 1, #t do t[i] = tostring(t[i]) end return table.concat(t, ' ') end
				return table.concat({ all(require('pre')), all(require('pre')), all(require('none')), tostring(package.loaders == nil) }, '|')";
			Assert.AreEqual("1 pre:preload:|1 pre:preload:|1 true|true", new Script(CoreModules.Preset_Complete, LuaVersion.Lua55).DoString(code).String);
			Assert.AreEqual("1 prenil|1 prenil|1 true|false", new Script(CoreModules.Preset_Complete, LuaVersion.Lua52).DoString(code).String);
		}
	}
}
