using System;
using System.Linq;
using System.Reflection;
using MoonSharp.Interpreter.Loaders;

namespace MoonSharp.Interpreter.Platforms
{
	/// <summary>
	/// A static class offering properties for autodetection of system/platform details
	/// </summary>
	public static class PlatformAutoDetector
	{
		private static bool m_AutoDetectionsDone = false;

		/// <summary>
		/// Gets a value indicating whether this instance is running on mono.
		/// </summary>
		public static bool IsRunningOnMono { get; private set; }
		/// <summary>
		/// Gets a value indicating whether this instance is running on a CLR4 compatible implementation
		/// </summary>
		public static bool IsRunningOnClr4 { get; private set; }
		/// <summary>
		/// Gets a value indicating whether this instance is running on Unity-3D
		/// </summary>
		public static bool IsRunningOnUnity { get; private set; }
		/// <summary>
		/// Gets a value indicating whether this instance has been compiled natively in Unity (as opposite to importing a DLL).
		/// </summary>
		public static bool IsUnityNative { get; private set; }
		/// <summary>
		/// Gets a value indicating whether this instance has been compiled natively in Unity AND is using IL2CPP
		/// </summary>
		public static bool IsUnityIL2CPP { get; private set; }


		/// <summary>
		/// Gets a value indicating whether this instance is running a system using Ahead-Of-Time compilation
		/// and not supporting JIT.
		/// </summary>
		public static bool IsRunningOnAOT
		{
			// We do a lazy eval here, so we can wire out this code by not calling it, if necessary..
			get
			{
#if UNITY_WEBGL || UNITY_IOS || UNITY_TVOS || ENABLE_IL2CPP
				return true;
#else
				return Aot.IsRunning;
#endif
			}
		}

#if !(UNITY_WEBGL || UNITY_IOS || UNITY_TVOS || ENABLE_IL2CPP)
		// Found on first use, once for all threads.
		private static class Aot
		{
			internal static readonly bool IsRunning = Detect();

			private static bool Detect()
			{
				// .NET Core 3.0+ and NativeAOT say it directly (read by name: netstandard2.0 lacks it). The
				// probe below cannot tell NativeAOT apart, where expression trees run interpreted.
				PropertyInfo dynamicCode = Type.GetType("System.Runtime.CompilerServices.RuntimeFeature")?.GetProperty("IsDynamicCodeSupported");

				if (dynamicCode != null)
					return !(bool)dynamicCode.GetValue(null, null);

				try
				{
					System.Linq.Expressions.Expression e = System.Linq.Expressions.Expression.Constant(5, typeof(int));
					var lambda = System.Linq.Expressions.Expression.Lambda<Func<int>>(e);
					lambda.Compile();
					return false;
				}
				catch (Exception)
				{
					return true;
				}
			}
		}
#endif

		private static void AutoDetectPlatformFlags()
		{
			if (m_AutoDetectionsDone)
				return;

	#if UNITY_5_3_OR_NEWER
			IsRunningOnUnity = true;
			IsUnityNative = true;

	#if ENABLE_IL2CPP
					IsUnityIL2CPP = true;
	#endif
	#else
			// By name: asking all assemblies for their types takes most of the first new Script.
			IsRunningOnUnity = AppDomain.CurrentDomain
				.GetAssemblies()
				.Select(a => a.GetName().Name)
				.Any(name => name == "UnityEngine" || name.StartsWith("UnityEngine.", StringComparison.Ordinal));
	#endif

			IsRunningOnMono = (Type.GetType("Mono.Runtime") != null);

			// It asked for System.Lazy`1 by name, which every runtime that this library runs on has.
			IsRunningOnClr4 = true;

			m_AutoDetectionsDone = true;
		}



		internal static IPlatformAccessor GetDefaultPlatform()
		{
			AutoDetectPlatformFlags();

#if ENABLE_DOTNET
			return new LimitedPlatformAccessor();
#else
			if (IsRunningOnUnity)
				return new LimitedPlatformAccessor();

#if DOTNET_CORE
			return new DotNetCorePlatformAccessor();
#else
			return new StandardPlatformAccessor();
#endif
#endif
		}

		internal static IScriptLoader GetDefaultScriptLoader()
		{
			AutoDetectPlatformFlags();

			if (IsRunningOnUnity)
				return new UnityAssetsScriptLoader();
			else
				return new FileSystemScriptLoader();
		}
	}
}
