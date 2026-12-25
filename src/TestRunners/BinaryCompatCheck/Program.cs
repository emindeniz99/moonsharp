using System;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using MoonSharp.Interpreter;

namespace BinaryCompatCheck
{
	static class Program
	{
		const string Expected = "Ada\t70\t30\tint\tstring\tsum 3\t5\t8\t8\ta\tn2\n"
			+ "dump 42\nserialize 3 none\nasync 1 2 3 4\ncall 42 10 1 Suspended\njson {\"a\":[1,2.5,null]}\n"
			+ "error broken:(1,14-24): attempt to index local 't' (a nil value)\nversion 2.0.0.0 5.2\n";

		static int Main()
		{
			// The plugin asks for MoonSharp.Interpreter 2.0.0.0. A build of this repository has no version yet (a
			// release has 3.0.0.0, which .NET takes), so the name alone decides here, as it does in Unity.
			AssemblyLoadContext.Default.Resolving += (context, name) => name.Name == "MoonSharp.Interpreter" ? typeof(Script).Assembly : null;
			Script.DefaultOptions.LanguageVersion = LuaVersion.Lua52;

			Assembly plugin = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "Plugin.dll"));
			string output;

			try
			{
				output = (string)plugin.GetType("OldPlugin.Plugin").GetMethod("Run").Invoke(null, null);
			}
			catch (TargetInvocationException e)
			{
				Console.WriteLine("BINARY_COMPAT_FAIL: " + e.InnerException);
				return 1;
			}

			if (output != Expected)
			{
				Console.WriteLine("BINARY_COMPAT_FAIL: the plugin printed\n" + output + "and not\n" + Expected);
				return 1;
			}

			Console.WriteLine("BINARY_COMPAT_PASS: a DLL compiled against MoonSharp 2.0.0 runs with this library, " + (Expected.Split('\n').Length - 1) + " lines");
			return 0;
		}
	}
}
