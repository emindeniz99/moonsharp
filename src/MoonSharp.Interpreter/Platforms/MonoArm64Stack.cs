using System;
using System.Reflection;
using System.Threading;

namespace MoonSharp.Interpreter.Platforms
{
	/// <summary>
	/// The stack of a thread on Mono for ARM64. Mono says nowhere how much is left, and Mono 6.8 on ARM64 Linux does not raise a
	/// StackOverflowException either, as on x64: the process ends. (6.14 on macOS does raise it. Which it is in Unity's Mono is
	/// unknown.) So the size of the stack and the depth of the recursion have to say it. The numbers are measured,
	/// docs/research/2026-12-25-mono-arm64-stack.md.
	/// </summary>
	internal static class MonoArm64Stack
	{
		// The most that a level takes: from a C# function through Lua to the next C# function, and of the compiler,
		// of JSON and of the other conversions.
		private const int NativeLevel = 7;
		private const int DataLevel = 2;

		// For what the host has on the stack, what the last level still does, and an error on its way out.
		private const int NativeReserve = 160;
		private const int DataReserve = 96;

		private static readonly bool s_IsNeeded = PlatformAutoDetector.IsRunningOnMono && !PlatformAutoDetector.IsRunningOnAOT && IsArm64();

		// By name, because .NET Framework 4.5 has no RuntimeInformation.
		private static bool IsArm64()
		{
			Type t = Type.GetType("System.Runtime.InteropServices.RuntimeInformation");
			PropertyInfo architecture = t != null ? t.GetProperty("ProcessArchitecture") : null;
			return architecture != null && architecture.GetValue(null, null).ToString() == "Arm64";
		}

		/// <summary>
		/// The kilobytes of this thread's stack; 0 where the runtime itself says when it ends.
		/// </summary>
		internal static int Kilobytes()
		{
			if (!s_IsNeeded)
				return 0;

			const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
			PropertyInfo thread = typeof(Thread).GetProperty("Internal", any);
			Type type = Type.GetType("System.Threading.InternalThread");
			FieldInfo size = type != null ? type.GetField("stack_size", any) : null;
			int bytes = thread != null && size != null && size.FieldType == typeof(int) ? (int)size.GetValue(thread.GetValue(Thread.CurrentThread, null)) : 0;

			if (bytes > 0)
				return bytes / 1024;

			// Mono did not start this thread. The main one has 8 MB on Linux and macOS, any other at least 512 KB on macOS.
			return Thread.CurrentThread.ManagedThreadId == 1 ? 8192 : 512;
		}

		/// <summary>
		/// How many levels of C# functions that call back into Lua fit in a stack.
		/// </summary>
		internal static int Levels(int kilobytes)
		{
			return Math.Max(1, (kilobytes - NativeReserve) / NativeLevel);
		}

		/// <summary>
		/// Whether a recursion of the compiler or of a conversion that is <paramref name="depth"/> levels deep, at level
		/// <paramref name="nesting"/> of the C# functions, can go on.
		/// </summary>
		internal static bool Fits(int kilobytes, int nesting, int depth)
		{
			return nesting * NativeLevel + depth * DataLevel + DataReserve <= kilobytes;
		}
	}
}
