using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Generated;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// A number of a script is the same C# number in every binding mode, on every runtime and processor
	/// (<see cref="NumberTargets"/>). Each mode converts in its own code: Reflection boxes, the compiled modes and
	/// generated code read the number in place, and a C# cast of a number outside the range differs per processor.
	/// </summary>
	[TestFixture]
	public class NumberTargetsTests
	{
		static void Check(Action<Type> register)
		{
			// Elsewhere the delegates that MoonSharp makes itself are checked too.
			if (Script.GlobalOptions.Platform.IsRunningOnAOT())
				GeneratedUserData.RegisterDelegateTypes();

			using (new RegistrySnapshot(NumberTargets.Types))
			{
				foreach (Type t in NumberTargets.Types)
					register(t);

				List<string> wrong = NumberTargets.Check();
				wrong.AddRange(NumberTargets.Check(LuaVersion.Lua55).Select(w => "Lua 5.5: " + w));
				wrong.AddRange(NumberTargets.CheckBack(LuaVersion.Lua52));
				wrong.AddRange(NumberTargets.CheckBack(LuaVersion.Lua55).Select(w => "Lua 5.5: " + w));
				Assert.IsTrue(wrong.Count == 0, wrong.Count + " wrong: " + string.Join("; ", wrong.Take(12).ToArray()));
			}
		}

		[Test]
		public void NumberTargets_Reflection()
		{
			Check(t => UserData.RegisterType(t, InteropAccessMode.Reflection));
		}

		[Test]
		public void NumberTargets_LazyOptimized()
		{
			Check(t => UserData.RegisterType(t, InteropAccessMode.LazyOptimized));
		}

		[Test]
		public void NumberTargets_Preoptimized()
		{
			Check(t => UserData.RegisterType(t, InteropAccessMode.Preoptimized));
		}

		[Test]
		public void NumberTargets_Generated()
		{
			Check(t => UserData.RegisterType(GeneratedUserData.CreateDescriptor(t)));
		}
	}
}
