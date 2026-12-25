using System;
using System.Collections.Generic;
using MoonSharp.Interpreter;

namespace MoonSharp.PhoneTest
{
	/// <summary>
	/// The ways this library can run a script. The game programs, the speed table and the frames go through each of them.
	/// phone.py defines PHONE_LUA55 and PHONE_REGISTER_VM when the library it packs has ScriptOptions.LanguageVersion and
	/// ScriptOptions.RegisterVm, so a new switch of the library needs a line in phone.py (SWITCHES) and one here.
	/// </summary>
	public sealed class PhoneEngine
	{
		public readonly string Name;
		readonly Func<Script> m_New;

		PhoneEngine(string name, Func<Script> create) { Name = name; m_New = create; }

		public Script New() { return m_New(); }

		/// <summary>The first one is what the checks use.</summary>
		public static readonly List<PhoneEngine> All = Find();

		static List<PhoneEngine> Find()
		{
			var all = new List<PhoneEngine>();
#if PHONE_LUA55
			Add(all, "Lua 5.5", () => new Script(CoreModules.Preset_Default, LuaVersion.Lua55));
			Add(all, "Lua 5.2", () => new Script(CoreModules.Preset_Default, LuaVersion.Lua52));
#else
			Add(all, "Lua 5.2", () => new Script());
#endif
			return all;
		}

		static void Add(List<PhoneEngine> all, string name, Func<Script> create)
		{
#if PHONE_REGISTER_VM
			// the default first, then the other
			foreach (bool registers in new[] { Script.DefaultOptions.RegisterVm, !Script.DefaultOptions.RegisterVm })
				all.Add(new PhoneEngine(registers ? name + " registers" : name, () => { Script s = create(); s.Options.RegisterVm = registers; return s; }));
#else
			all.Add(new PhoneEngine(name, create));
#endif
		}
	}

	/// <summary>What phone.py wrote into the build: its id, the stripping level, the collector ("on" is incremental), the commit,
	/// and "bytecode" when the project compiles its .lua files at a build.</summary>
	public static class PhoneBuildInfo
	{
		public static readonly string Id, Stripping, Incremental, Commit;
		public static readonly bool Compiled;

		static PhoneBuildInfo()
		{
			var asset = UnityEngine.Resources.Load<UnityEngine.TextAsset>("phone-build");
			string[] parts = asset != null ? asset.text.Split('\n') : new string[0];
			Id = parts.Length > 0 ? parts[0].Trim() : "no build id";
			Stripping = parts.Length > 1 ? parts[1].Trim() : "unknown";
			Incremental = parts.Length > 2 ? parts[2].Trim() : "";
			Commit = parts.Length > 3 ? parts[3].Trim() : "unknown";
			Compiled = parts.Length > 4 && parts[4].Trim() == "bytecode";
		}

		public static string Collector { get { return UnityEngine.Scripting.GarbageCollector.isIncremental ? "incremental GC on" : "incremental GC off"; } }
	}
}
