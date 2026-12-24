using System.IO;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.UnityLinker;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace MoonSharp.UnityImporter
{
	/// <summary>
	/// Gives the link.xml of the interpreter package to managed code stripping. Unity looks for link.xml under
	/// Assets only, so in a package nothing reads it by itself; without it, stripping level Medium and High
	/// remove the functions of the standard library.
	/// </summary>
	public class InterpreterLinkXml : IUnityLinkerProcessor
	{
		public int callbackOrder { get { return 0; } }

		public string GenerateAdditionalLinkXmlFile(BuildReport report, UnityLinkerBuildPipelineData data)
		{
			return PathIn("org.moonsharp.moonsharp");
		}

		/// <summary>The link.xml of an installed package; null, which Unity skips, without the package.</summary>
		internal static string PathIn(string package)
		{
			PackageInfo info = PackageInfo.FindForAssetPath("Packages/" + package + "/Runtime/link.xml");
			return info == null ? null : Path.Combine(info.resolvedPath, "Runtime", "link.xml");
		}
	}

	/// <summary>
	/// The same for the VS Code debugger package, which has no editor code.
	/// </summary>
	public class DebuggerLinkXml : IUnityLinkerProcessor
	{
		public int callbackOrder { get { return 0; } }

		public string GenerateAdditionalLinkXmlFile(BuildReport report, UnityLinkerBuildPipelineData data)
		{
			return InterpreterLinkXml.PathIn("org.moonsharp.debugger.vscode");
		}
	}
}
