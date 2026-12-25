using System;

namespace JsEngine.Parsing
{
	/// <summary>
	/// Reads the JSX of one file. The code is in an assembly of its own (JsEngine/Modules/Jsx), which a game without JSX does not contain. It makes nodes of
	/// Ast.cs, calls and objects, so the compiler knows nothing of it.
	/// </summary>
	internal abstract class JsxReader
	{
		/// <summary>The token is the &lt; that begins an element where an expression can stand. Afterwards it is the first one behind the element.</summary>
		public abstract Expression Element(Parser p);
		/// <summary>TypeScript: whether the &lt; begins the type parameters of an arrow function, &lt;T,>(a: T) => a, and no element.</summary>
		public abstract bool IsArrow(Parser p);
		/// <summary>The whole text is read, and its names are not looked up yet: adds the import of what the elements call.</summary>
		public abstract void End(Parser p, Program program);
	}

	internal sealed partial class Parser
	{
		int m_CastAt = -1; // the last <T>x

		// For a text that failed: what to say when the mistake is JSX in a file that has none. In TypeScript <div>text</div> begins as a cast.
		ParseError NoJsx(string file)
		{
			int at = m_TS ? m_CastAt : L.ErrorAt, end = at + 1;
			string s = L.Source;

			if (m_Jsx != null || at < 0 || at >= s.Length || s[at] != '<' || at > L.ErrorAt)
				return null;

			while (end < s.Length && (s[end] == '.' || s[end] == '-' || s[end] == ':' || Lexer.IsNameCodePoint(s[end], false)))
				end++;

			int close = s.IndexOf('>', end);

			if (close < 0 || s[close - 1] != '/' && s.IndexOf("</" + s.Substring(at + 1, end - at - 1), end, StringComparison.Ordinal) < 0)
				return null;

			bool isJsx = file != null && (file.EndsWith(".jsx", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".tsx", StringComparison.OrdinalIgnoreCase));
			return new ParseError { Message = "Unexpected token '<'. " + (isJsx ? "JSX needs JsJsx.Library in EngineOptions.Libraries" : "JSX can stand only in files whose name ends in .jsx or .tsx"), Offset = at };
		}
	}
}
