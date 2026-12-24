using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MoonSharp.PhoneTest
{
	/// <summary>
	/// The builds phone.py starts with -executeMethod MoonSharp.PhoneTest.PhoneBuild.Ios or .Android. It passes
	/// the settings in the environment: MOONSHARP_PHONE_OUTPUT, _STRIPPING, _INCREMENTAL, _APP_ID and _PRODUCT.
	/// </summary>
	public static class PhoneBuild
	{
		public static void Ios()
		{
			PlayerSettings.iOS.targetOSVersionString = "15.0";
			PlayerSettings.iOS.sdkVersion = iOSSdkVersion.DeviceSDK;
			Build(BuildTarget.iOS, NamedBuildTarget.iOS);
		}

		public static void Android()
		{
			EditorUserBuildSettings.buildAppBundle = false;
			PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
			PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
			Build(BuildTarget.Android, NamedBuildTarget.Android);
		}

		static string Setting(string name)
		{
			string value = Environment.GetEnvironmentVariable("MOONSHARP_PHONE_" + name);
			if (string.IsNullOrEmpty(value))
				throw new ArgumentException("MOONSHARP_PHONE_" + name + " is not set: run phone.py");
			return value;
		}

		static void Build(BuildTarget target, NamedBuildTarget named)
		{
			const string scene = "Assets/Phone.unity";
			PlayerSettings.companyName = "MoonSharp";
			PlayerSettings.productName = Setting("PRODUCT");
			PlayerSettings.SetApplicationIdentifier(named, Setting("APP_ID"));
			PlayerSettings.SetScriptingBackend(named, ScriptingImplementation.IL2CPP);
			PlayerSettings.SetManagedStrippingLevel(named, (ManagedStrippingLevel)Enum.Parse(typeof(ManagedStrippingLevel), Setting("STRIPPING")));
			// Not a switch of the player: il2cpp puts the write barriers into the code, or leaves them out.
			PlayerSettings.gcIncremental = Setting("INCREMENTAL") == "on";
			EditorUserBuildSettings.development = false;

			var open = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
			new GameObject("PhoneTest").AddComponent<PhoneTest>();
			EditorSceneManager.SaveScene(open, scene);

			BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
			{
				scenes = new[] { scene },
				locationPathName = Setting("OUTPUT"),
				target = target,
				targetGroup = BuildPipeline.GetBuildTargetGroup(target),
				options = BuildOptions.None,
			});
			if (report.summary.result != BuildResult.Succeeded)
				throw new Exception("the build ended with " + report.summary.result);
			Debug.Log("MOONSHARP_PHONE_BUILD_PASS: " + target + ", Unity " + Application.unityVersion + ", stripping "
				+ PlayerSettings.GetManagedStrippingLevel(named) + ", incremental GC " + (PlayerSettings.gcIncremental ? "on" : "off") + ", " + Path.GetFileName(Setting("OUTPUT")));
		}
	}
}
