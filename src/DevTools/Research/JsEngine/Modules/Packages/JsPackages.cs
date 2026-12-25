using System;
using System.Collections.Generic;

namespace JsEngine
{
	/// <summary>
	/// Packages of npm as they come: <c>import "name"</c> finds the file in the folders node_modules as Node.js does, and modules of CommonJS run, with <c>require</c>.
	/// It reads nothing itself: two functions of the host say which files there are and what is in them, such as those of a folder, of an asset or of a download.
	/// <code>Libraries = { new JsPackages(File.Exists, File.ReadAllText).Library }</code>
	/// </summary>
	public sealed partial class JsPackages
	{
		readonly Func<string, bool> m_Exists;
		readonly Func<string, string> m_Read;

		/// <param name="exists">Whether there is a file with this path. Paths have / between their parts and begin as the names of the host's modules do. A folder is no file.</param>
		/// <param name="read">The text of the file.</param>
		public JsPackages(Func<string, bool> exists, Func<string, string> read)
		{
			m_Exists = exists ?? throw new ArgumentNullException(nameof(exists));
			m_Read = read ?? throw new ArgumentNullException(nameof(read));
		}

		/// <summary>
		/// The conditions in "exports" of a package that hold besides <c>import</c>, <c>require</c>, <c>module-sync</c> and <c>default</c>. Such as <c>browser</c> or <c>node</c>,
		/// if the game has what files for them use. None at first.
		/// </summary>
		public IList<string> Conditions { get; } = new List<string>();

		/// <summary>What <c>process.env.NODE_ENV</c> is, which many packages ask: "production", or "development" for their warnings.</summary>
		public string NodeEnv { get; set; } = "production";

		/// <summary>For <see cref="EngineOptions.Libraries"/>. <see cref="EngineOptions.ModuleLoader"/>, if there is one, is asked first, but not by files in node_modules.</summary>
		public JsLibrary Library { get { return new JsLibrary(Install); } }

		void Install(Runtime r)
		{
			var loader = new PackageLoader(r, NewFiles(r), r.ModuleLoader);
			r.ModuleLoader = loader.Load;
			loader.AddGlobals(NodeEnv ?? "");
		}

		internal PackageFiles NewFiles(Runtime r) { return new PackageFiles(r, m_Exists, m_Read, Conditions); }
	}
}
