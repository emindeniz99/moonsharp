using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using MoonSharp.Interpreter.Interop;
using MoonSharp.Interpreter.Interop.RegistrationPolicies;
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

		sealed class RecordingPolicy : IRegistrationPolicy
		{
			public readonly List<string> Seen = new List<string>();

			public IUserDataDescriptor HandleRegistration(IUserDataDescriptor newDescriptor, IUserDataDescriptor oldDescriptor)
			{
				if (newDescriptor != null)
					Seen.Add(newDescriptor.Name);

				return newDescriptor == null ? null : oldDescriptor ?? newDescriptor;
			}

			public bool AllowTypeAutoRegistration(Type type)
			{
				return false;
			}
		}

		// The registry remembers that a class has no descriptor. A Script that brings the type of files back must end that
		// memory: io.stdout was nil in every later Script, and io.write an error, until some other type was registered.
		[Test]
		public void Library_AFileWithoutDescriptorDoesNotHideTheTypeFromTheNextScript()
		{
			if ((Script.GlobalOptions.Platform.FilterSupportedCoreModules(CoreModules.Preset_Complete) & CoreModules.IO) == 0)
				return;

			IRegistrationPolicy policy = UserData.RegistrationPolicy;

			try
			{
				UserData.RegistrationPolicy = InteropRegistrationPolicy.Default;
				Script first = new Script(CoreModules.Preset_Complete);
				UserData.UnregisterType(FileType().Type);

				// No descriptor now, and the registry remembers that for the class of the standard files.
				MoonSharp.Interpreter.CoreLib.IoModule.SetDefaultFile(first, MoonSharp.Interpreter.Platforms.StandardFileType.StdOut, new MemoryStream());

				Script second = new Script(CoreModules.Preset_Complete);
				second.Options.Stdout = new MemoryStream();
				Assert.AreEqual("file", second.DoString("return io.type(io.stdout)").String);
				second.DoString("io.write('x')");
			}
			finally
			{
				UserData.RegistrationPolicy = policy;
			}
		}

		private static StandardUserDataDescriptor FileType()
		{
			Type type = UserData.GetRegisteredTypes().Single(t => t.Name == "FileUserDataBase");
			return (StandardUserDataDescriptor)UserData.GetDescriptorForType(type, false);
		}

		// The types of files and prepared expressions are registered when they are needed. A host sees them as if every
		// new Script did it: in the list, with the access mode of that time, and at a policy of its own.
		[Test]
		public void Library_AHostSeesTheTypesAsRegisteredWithTheScript()
		{
			if ((Script.GlobalOptions.Platform.FilterSupportedCoreModules(CoreModules.Preset_Complete) & CoreModules.IO) == 0)
				return;

			IRegistrationPolicy policy = UserData.RegistrationPolicy;
			InteropAccessMode mode = UserData.DefaultAccessMode;

			try
			{
				UserData.RegistrationPolicy = InteropRegistrationPolicy.Default;
				new Script(CoreModules.Preset_Complete);
				UserData.UnregisterType(FileType().Type);
				Assert.IsFalse(UserData.GetRegisteredTypes().Any(t => t.Name == "FileUserDataBase"));

				UserData.DefaultAccessMode = InteropAccessMode.Preoptimized;
				Script script = new Script(CoreModules.Preset_Complete);
				UserData.DefaultAccessMode = InteropAccessMode.Reflection;
				StandardUserDataDescriptor file = FileType();
				Assert.AreEqual(Script.GlobalOptions.Platform.IsRunningOnAOT() ? InteropAccessMode.Reflection : InteropAccessMode.Preoptimized, file.AccessMode);
				Assert.AreEqual("file", file.FriendlyName);

				UserData.UnregisterType(file.Type);
				new Script(CoreModules.Preset_Complete);
				var recording = new RecordingPolicy();
				UserData.RegistrationPolicy = recording;
				Assert.AreEqual("file", script.DoString("return io.type(io.stdout)").String);
				Assert.AreEqual("", string.Join(" ", recording.Seen.ToArray()));

				new Script(CoreModules.Preset_Complete);
				Assert.AreEqual("DynamicExprWrapper FileUserDataBase", string.Join(" ", recording.Seen.Select(n => n.Substring(n.LastIndexOfAny(new[] { '.', '+' }) + 1)).ToArray()));
			}
			finally
			{
				UserData.RegistrationPolicy = policy;
				UserData.DefaultAccessMode = mode;
			}
		}

		public class Bell
		{
			public event Action Rung;

			public void Ring()
			{
				Rung?.Invoke();
			}

			public System.Collections.IEnumerable Tones()
			{
				yield return "ding";
				yield return "dong";
			}
		}

		// The library's own types, each registered at the first look.
		[Test]
		public void Library_OwnTypesAreWhatTheyWere()
		{
			string[] own = { "MoonSharp.Interpreter.Interop.AnonWrapper", "MoonSharp.Interpreter.Interop.EnumerableWrapper",
				"MoonSharp.Interpreter.Interop.StandardDescriptors.EventFacade", "MoonSharp.Interpreter.Serialization.Json.JsonEmptyArray",
				"MoonSharp.Interpreter.Serialization.Json.JsonNull" };

			bool wasRegistered = UserData.IsTypeRegistered<Bell>();

			try
			{
				UserData.RegisterType<Bell>();
				Script script = new Script(CoreModules.Preset_Complete);
				Assert.IsTrue(UserData.IsTypeRegistered(typeof(AnonWrapper)));
				script.Globals["box"] = UserData.Create(new AnonWrapper<int>(3));
				script.Globals["bell"] = new Bell();
				script.Globals["nul"] = MoonSharp.Interpreter.Serialization.Json.JsonNull.Create();
				Assert.AreEqual("userdata|true|false|true|true|false|null|[]", script.DoString(@"
					local n, e = json.null(), json.emptyarray and json.emptyarray() or json.parse('[]')
					return type(n) .. '|' .. tostring(n.isNull()) .. '|' .. tostring(pcall(function() return n.nothing() end)) .. '|'
						.. tostring(json.isnull(n)) .. '|' .. tostring(n == nul) .. '|' .. tostring(json.isnull(e)) .. '|'
						.. json.serialize({ n }):sub(2, -2) .. '|' .. json.serialize(e)").String);
				Assert.AreEqual("ding dong 1 false", script.DoString(@"
					local words, rings = {}, 0
					for tone in bell.Tones() do words[#words + 1] = tone end
					bell.Rung.add(function() rings = rings + 1 end)
					bell.Ring()
					return table.concat(words, ' ') .. ' ' .. rings .. ' ' .. tostring(pcall(function() return bell.Rung.other end))").String);
				Assert.AreEqual("false false", script.DoString(
					"return tostring(pcall(function() return box.Value end)) .. ' ' .. tostring(pcall(function() box.Value = 1 end))").String);

				var found = UserData.GetRegisteredTypes().Where(t => own.Contains(t.FullName)).Select(t => t.FullName).OrderBy(n => n, StringComparer.Ordinal);
				Assert.AreEqual(string.Join(" ", own), string.Join(" ", found.ToArray()));
				var modes = UserData.GetRegisteredTypes().Where(t => own.Contains(t.FullName)).OrderBy(t => t.FullName, StringComparer.Ordinal)
					.Select(t => UserData.GetDescriptorForType(t, false)).Select(d => d.GetType().Name + (d is StandardUserDataDescriptor s && !Script.GlobalOptions.Platform.IsRunningOnAOT() ? s.AccessMode.ToString() : ""));

				if (!Script.GlobalOptions.Platform.IsRunningOnAOT())
					Assert.AreEqual("StandardUserDataDescriptorHideMembers AutoDescribingUserDataDescriptor AutoDescribingUserDataDescriptor "
						+ "StandardUserDataDescriptorReflection StandardUserDataDescriptorReflection", string.Join(" ", modes.ToArray()));
			}
			finally
			{
				if (!wasRegistered)
					UserData.UnregisterType<Bell>();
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
