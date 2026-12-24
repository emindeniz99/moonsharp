// OneTest <folder of DotNetCoreTestRunner> <test method>...: runs single tests of the unit suite, which the runner cannot.
using System;
using System.IO;
using System.Linq;
using System.Runtime.Loader;

static class Program
{
	static int Main(string[] args)
	{
		string dir = Path.GetFullPath(args[0]);
		AssemblyLoadContext.Default.Resolving += (context, name) =>
		{
			string path = Path.Combine(dir, name.Name + ".dll");
			return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
		};
		var tests = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(dir, "MoonSharp.Interpreter.Tests.dll"));
		int failed = 0;

		foreach (string name in args.Skip(1))
		{
			var test = tests.GetTypes().SelectMany(t => t.GetMethods()).First(m => m.Name == name);

			try
			{
				test.Invoke(Activator.CreateInstance(test.DeclaringType), null);
				Console.WriteLine(name + ": ok");
			}
			catch (Exception e)
			{
				failed++;
				Console.WriteLine(name + ": " + (e.InnerException ?? e).Message);
			}
		}

		return failed;
	}
}
