using System.Reflection;
using System.Reflection.Emit;
using MoonSharp.Interpreter.Platforms;
using NUnit.Framework;

namespace DotNetCoreTestRunner
{
	// Here and not in the shared tests: netstandard2.0 has no AssemblyBuilder.
	[TestFixture]
	public class PlatformDetectionTests
	{
		static bool DetectsUnity()
		{
			const BindingFlags Private = BindingFlags.Static | BindingFlags.NonPublic;
			typeof(PlatformAutoDetector).GetField("m_AutoDetectionsDone", Private).SetValue(null, false);
			typeof(PlatformAutoDetector).GetMethod("AutoDetectPlatformFlags", Private).Invoke(null, null);
			return PlatformAutoDetector.IsRunningOnUnity;
		}

		static void AddAssembly(string name, string type)
		{
			AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(name), AssemblyBuilderAccess.Run)
				.DefineDynamicModule(name).DefineType(type, TypeAttributes.Public).CreateType();
		}

		[Test]
		public void PlatformDetection_AsksForTheNamesOfAssembliesOnly()
		{
			try
			{
				AddAssembly("UnityEngineLookalike", "UnityEngine.Lookalike");
				Assert.IsFalse(DetectsUnity());

				AddAssembly("UnityEngine.ModuleOfATest", "Anything");
				Assert.IsTrue(DetectsUnity());
			}
			finally
			{
				typeof(PlatformAutoDetector).GetProperty("IsRunningOnUnity").SetValue(null, false);
			}
		}
	}
}
