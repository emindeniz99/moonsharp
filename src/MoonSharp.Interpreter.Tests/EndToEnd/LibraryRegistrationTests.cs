using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// The functions of the standard library are listed in ModuleRegister_Library.cs, so that the first Script needs no
	/// reflection. A module of a host is still read by reflection.
	/// </summary>
	[TestFixture]
	public class LibraryRegistrationTests
	{
		[Test]
		public void Library_TheListIsWhatTheAttributesSay()
		{
			const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
			int modules = 0, functions = 0;

			foreach (Type module in typeof(Script).Assembly.GetTypes())
			{
				var attribute = (MoonSharpModuleAttribute)module.GetCustomAttributes(typeof(MoonSharpModuleAttribute), false).FirstOrDefault();

				if (attribute == null)
					continue;

				modules++;
				Script script = new Script(CoreModules.None, LuaVersion.Lua52);
				Table globals = new Table(script);
				globals.RegisterModuleType(module);
				Table table = string.IsNullOrEmpty(attribute.Namespace) ? globals : globals.Get(attribute.Namespace).Table;
				var expected = new List<string>();

				foreach (MethodInfo method in module.GetMethods(all))
				{
					var member = (MoonSharpModuleMethodAttribute)method.GetCustomAttributes(typeof(MoonSharpModuleMethodAttribute), false).FirstOrDefault();

					if (member == null)
						continue;

					string name = string.IsNullOrEmpty(member.Name) ? method.Name : member.Name;
					expected.Add(name);
					functions++;
					DynValue value = table.Get(name);
					Assert.AreEqual(DataType.ClrFunction, value.Type, module.Name + "." + name);
					Assert.AreEqual(name, value.Callback.Name);
					Assert.AreEqual(method, value.Callback.ClrCallback.Method, module.Name + "." + name);
				}

				foreach (FieldInfo field in module.GetFields(all))
				{
					if (field.GetCustomAttributes(typeof(MoonSharpModuleMethodAttribute), false).Length > 0)
						expected.Add(field.Name);

					if (field.GetCustomAttributes(typeof(MoonSharpModuleConstantAttribute), false).Length > 0)
					{
						expected.Add(field.Name);
						Assert.AreEqual(field.GetValue(null), table.Get(field.Name).Number, module.Name + "." + field.Name);
					}
				}

				// pairs gives them in this order.
				var found = table.Pairs.Where(p => p.Key.Type == DataType.String && expected.Contains(p.Key.String)).Select(p => p.Key.String);
				Assert.AreEqual(string.Join(" ", expected.ToArray()), string.Join(" ", found.ToArray()), module.Name);

				// And nothing that has no attribute, but for what the modules set up themselves.
				var others = table.Pairs.Where(p => p.Value.Type == DataType.ClrFunction && !expected.Contains(p.Key.String)).Select(p => p.Key.String);
				Assert.AreEqual("", string.Join(" ", others.ToArray()), module.Name);
			}

			Assert.AreEqual(19, modules);
			Assert.Greater(functions, 150);
		}

		[MoonSharpModule(Namespace = "host")]
		public class HostModule
		{
			[MoonSharpModuleConstant]
			public static string version = "1";
			[MoonSharpModuleMethod]
			public const string twice = "function(x) return x * 2 end";
			public static int Inits;

			public static void MoonSharpInit(Table globals, Table table)
			{
				Inits++;
				table["ready"] = true;
			}

			[MoonSharpModuleMethod(Name = "add")]
			public static DynValue Add(ScriptExecutionContext context, CallbackArguments args)
			{
				return DynValue.NewNumber(args[0].Number + args[1].Number);
			}
		}

		[Test]
		public void Library_AModuleOfTheHostIsReadByReflection()
		{
			HostModule.Inits = 0;

			for (int k = 1; k <= 2; k++)
			{
				HostModule.version = k.ToString();
				Script script = new Script();
				script.Globals.RegisterModuleType<HostModule>();
				Assert.AreEqual("3|14|true|" + k, script.DoString("return host.add(1, 2) .. '|' .. host.twice(7) .. '|' .. tostring(host.ready) .. '|' .. host.version").String.Replace(".0", ""));
				Assert.AreEqual(k, HostModule.Inits);
			}
		}

		// The standard files are made on first use. Streams that the options name when the Script is made are taken then.
		[Test]
		public void Library_StandardFilesOnFirstUse()
		{
			// Unity's platform has no io module.
			if ((Script.GlobalOptions.Platform.FilterSupportedCoreModules(CoreModules.Preset_Complete) & CoreModules.IO) == 0)
				return;

			var early = new MemoryStream();
			var late = new MemoryStream();
			Stream before = Script.DefaultOptions.Stdout;
			Script script;

			try
			{
				Script.DefaultOptions.Stdout = early;
				script = new Script(CoreModules.Preset_Complete);
			}
			finally
			{
				Script.DefaultOptions.Stdout = before;
			}

			script.DoString("io.write('a') io.stdout:write('b') io.stdout:flush()");
			script.Options.Stdout = null;
			script.DoString("io.write('c') io.stdout:flush()");
			Assert.AreEqual("abc", Encoding.UTF8.GetString(early.ToArray()));

			script.Options.Stdout = late;
			script.DoString("io.stdout:write('d') io.stdout:flush()");
			Assert.AreEqual("d", Encoding.UTF8.GetString(late.ToArray()));

			Script second = new Script(CoreModules.Preset_Complete);
			Assert.AreEqual("file|file|file|true|false", second.DoString(
				"return io.type(io.stdin) .. '|' .. io.type(io.stdout) .. '|' .. io.type(io.stderr) .. '|' .. tostring(io.stdout == io.stdout) .. '|' .. tostring(io.stdout == io.stderr)").String);
		}
	}
}
