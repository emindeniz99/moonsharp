using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;
using MoonSharp.Interpreter.Loaders;
using MoonSharp.Interpreter.Serialization;
using MoonSharp.Interpreter.Serialization.Json;

namespace OldPlugin
{
	[MoonSharpUserData]
	public class Hero
	{
		public string Name { get; set; }
		public int Health = 100;
		public event Action<int> Hurt;
		public void Hit(int damage) { Health -= damage; if (Hurt != null) Hurt(damage); }
		public string Over(int n) { return "int"; }
		public string Over(string s) { return "string"; }
		public string Sum(params int[] values) { return "sum " + values.Sum(); }
	}

	public class Settings { public int Width { get; set; } public string Name { get; set; } }

	[MoonSharpModule(Namespace = "game")]
	public class GameModule
	{
		[MoonSharpModuleMethod]
		public static DynValue twice(ScriptExecutionContext context, CallbackArguments args)
		{
			return DynValue.NewNumber(args.AsType(0, "twice", DataType.Number).Number * 2);
		}
	}

	/// <summary>
	/// What a plugin written for MoonSharp 2.0.0 calls. Every line was compiled against 2.0.0 and must find its
	/// method in the library of today, above all those that got an optional parameter since.
	/// </summary>
	public static class Plugin
	{
		public static string Run()
		{
			StringBuilder o = new StringBuilder();
			UserData.RegisterAssembly(typeof(Plugin).Assembly);
			Script script = new Script(CoreModules.Preset_SoftSandbox | CoreModules.LoadMethods | CoreModules.Json);
			script.Options.DebugPrint = s => o.Append(s).Append('\n');
			script.Options.ScriptLoader = new UnityAssetsScriptLoader(new Dictionary<string, string> {
				{ "util", "return { twice = function(x) return x * 2 end }" }, { "three", "return 3" } });
			((ScriptLoaderBase)script.Options.ScriptLoader).ModulePaths = new string[] { "?" };
			script.Globals.RegisterModuleType<GameModule>();
			script.Globals["hero"] = new Hero { Name = "Ada" };
			script.Globals["add"] = (Func<int, int, int>)((a, b) => a + b);
			script.Globals["pack"] = DynValue.NewCallback((c, a) => DynValue.NewTuple(a[0], DynValue.NewString("n" + a.Count)));

			script.DoString("local hurt = 0 hero.Hurt.add(function(d) hurt = hurt + d end) hero:Hit(30)"
				+ " print(hero.Name, hero.Health, hurt, hero:Over(1), hero:Over('x'), hero:Sum(1, 2), add(2, 3), require('util').twice(4), game.twice(4), pack('a', 'b'))");

			// The five methods that have one more optional parameter than in 2.0.0.
			MemoryStream dump = new MemoryStream();
			script.Dump(script.LoadString("return 6 * 7"), dump);
			dump.Position = 0;
			o.Append("dump ").Append(script.Call(script.LoadStream(dump)).Number).Append('\n');
			DynValue settings = ObjectValueConverter.SerializeObjectToDynValue(script, new Settings { Width = 3, Name = null }, DynValue.NewString("none"));
			o.Append("serialize ").Append(settings.Table.Get("Width").Number).Append(' ').Append(settings.Table.Get("Name").String).Append('\n');
			o.Append("async ").Append(script.DoStringAsync("return 1").Result.Number).Append(' ')
				.Append(script.DoStreamAsync(new MemoryStream(Encoding.UTF8.GetBytes("return 2"))).Result.Number).Append(' ')
				.Append(script.DoFileAsync("three").Result.Number).Append(' ')
				.Append(script.DoStringAsync("return x", new Table(script) { ["x"] = 4 }, "named").Result.Number).Append('\n');

			script.DoString("function scale(x, k) return x * (k or 2) end");
			DynValue co = script.CreateCoroutine(script.DoString("return function(n) for i = 1, n do coroutine.yield(i * i) end return 'done' end"));
			o.Append("call ").Append(script.Call(script.Globals["scale"], 21).Number).Append(' ').Append(script.Globals.Get("scale").Function.Call(2, 5).Number)
				.Append(' ').Append(co.Coroutine.Resume(2).Number).Append(' ').Append(co.Coroutine.State).Append('\n');
			o.Append("json ").Append(JsonTableConverter.TableToJson(JsonTableConverter.JsonToTable("{\"a\":[1,2.5,null]}", script))).Append('\n');

			try { script.DoString("local t = nil return t.x", null, "broken"); }
			catch (ScriptRuntimeException e) { o.Append("error ").Append(e.DecoratedMessage).Append('\n'); }

			// Constants of 2.0.0, which the compiler copied into this DLL.
			o.Append("version ").Append(Script.VERSION).Append(' ').Append(Script.LUA_VERSION).Append('\n');
			return o.ToString();
		}
	}
}
