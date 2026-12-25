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
			// null, which Unity skips, when the package is not there
			PackageInfo info = PackageInfo.FindForAssetPath("Packages/org.moonsharp.moonsharp/Runtime/link.xml");
			return info == null ? null : Path.Combine(info.resolvedPath, "Runtime", "link.xml");
		}
	}
}
