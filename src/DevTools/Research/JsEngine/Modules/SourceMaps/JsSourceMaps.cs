using System;
using System.Runtime.CompilerServices;

namespace JsEngine
{
	/// <summary>Errors, profiles and the debugger name the files that a person wrote, when a bundler or a minifier made the script from them: <c>new EngineOptions { Libraries = { JsSourceMaps.Library } }</c>.</summary>
	public static class JsSourceMaps
	{
		/// <summary>
		/// Reads the map that <c>//# sourceMappingURL=</c> at the end of a script names, when somebody asks for the text of an error, for a profile or with a debugger, and never before.
		/// The map is in that line itself, as <c>data:</c>, or <see cref="EngineOptions.ModuleLoader"/> gives it: it is asked for "./game.js.map" in the script "game.js". A map that is
		/// not there or that is broken changes nothing.
		/// </summary>
		public static JsLibrary Library { get { return new JsLibrary(runtime => runtime.MapOf = new Maps(runtime).Of); } }

		sealed class Maps
		{
			sealed class Entry { public SourceMap Map; }

			readonly Runtime m_Runtime;
			readonly ConditionalWeakTable<string, Entry> m_Entries = new ConditionalWeakTable<string, Entry>(); // by the text of the script, and gone with it

			public Maps(Runtime runtime) { m_Runtime = runtime; }

			public SourceMap Of(FunctionCode code)
			{
				Entry entry;

				if (string.IsNullOrEmpty(code.Source) || code.File == "<anonymous>") // new Function
					return null;

				if (m_Entries.TryGetValue(code.Source, out entry))
					return entry.Map;

				// There before the loader is asked, which can call the engine, where an error asks for the same map.
				entry = m_Entries.GetOrCreateValue(code.Source);
				string url = MapFile.UrlIn(code.Source);

				if (url == null)
					return null;

				bool isInside = url.StartsWith("data:", StringComparison.Ordinal);
				string text = isInside ? MapFile.TextOfData(url) : Load(url, code.File);
				return entry.Map = text != null ? MapFile.Read(text, code.Source, isInside ? code.File : MapFile.Join(code.File, url)) : null;
			}

			string Load(string url, string file)
			{
				bool isWhole = url[0] == '/' || url[0] == '.' || url.IndexOf(':') >= 0;

				try { return m_Runtime.AskLoader(isWhole ? url : "./" + url, file)?.Text; }
				catch (Exception) { return null; } // the error that somebody asked for is worth more than that of the loader
			}
		}
	}
}
