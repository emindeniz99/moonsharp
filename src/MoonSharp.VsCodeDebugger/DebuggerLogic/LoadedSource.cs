#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || MOONSHARP_DEBUG_SERVER // see ReleaseBuild.cs

using System;
using System.IO;
using MoonSharp.Interpreter.Debugging;

namespace MoonSharp.VsCodeDebugger.DebuggerLogic
{
	/// <summary>
	/// A chunk of a debugged script, and where the client finds its text.
	/// </summary>
	internal sealed class LoadedSource
	{
		public SourceCode Code { get; }

		/// <summary>The name of the chunk, or the file that the host's source finder gave for it.</summary>
		public string Name { get; }

		/// <summary>The path the client knows the chunk by.</summary>
		public string Path { get; private set; }

		/// <summary>False when the client must ask for the text, since no such file exists.</summary>
		public bool IsOnDisk { get; private set; }

		public LoadedSource(SourceCode code, string name)
		{
			Code = code;
			Name = Path = name;
		}

		/// <param name="basePath">The folder that relative names start from, or null for the host's current folder.</param>
		public void Resolve(string basePath)
		{
			Path = Name;
			IsOnDisk = false;

			try
			{
				string path = System.IO.Path.Combine(basePath ?? Directory.GetCurrentDirectory(), Name);
				IsOnDisk = System.IO.File.Exists(path);

				if (IsOnDisk || basePath != null)
					Path = System.IO.Path.GetFullPath(path);
			}
			catch (Exception)
			{
				// A chunk can have any name: it is not a path.
			}
		}

		public bool HasPath(string path)
		{
			return IsSamePath(path, Path);
		}

		/// <summary>
		/// Case does not count, as on Windows and macOS.
		/// </summary>
		public static bool IsSamePath(string a, string b)
		{
			return string.Equals(a.Replace('\\', '/'), b.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase);
		}
	}
}

#endif
