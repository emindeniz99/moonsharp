#if JSENGINE_JSX || !UNITY_5_3_OR_NEWER // a tick of a Unity game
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

	internal sealed partial class ParserOptions
	{
		/// <summary>What reads JSX in this file, a new one for each. Null: a &lt; where an expression begins is a mistake.</summary>
		public JsxReader Jsx;
	}

	internal sealed partial class Parser
	{
		JsxReader m_Jsx;
		bool HasJsx { get { return m_Jsx != null; } }
		void SetJsx(ParserOptions options) { m_Jsx = options.Jsx; }
		Expression JsxElement() { return m_Jsx.Element(this); }
		bool IsArrowInJsx() { return m_Jsx.IsArrow(this); }
		void EndJsx(Program program) { m_Jsx.End(this, program); }
	}
}
#else // left out
namespace JsEngine.Parsing
{
	internal sealed partial class Parser
	{
		static bool HasJsx { get { return false; } }
		static void SetJsx(ParserOptions options) { }
		static Expression JsxElement() { throw LeftOut.Never(); }
		static bool IsArrowInJsx() { throw LeftOut.Never(); }
		static void EndJsx(Program program) { }
	}
}
#endif

#if JSENGINE_JSX || UNITY_EDITOR || !UNITY_5_3_OR_NEWER // the importer of the editor says what is missing also without the tick
namespace JsEngine.Parsing
{
	internal sealed partial class ParserOptions
	{
		/// <summary>The file, for a mistake that has to do with its name.</summary>
		public string File;
	}

	internal sealed partial class Parser
	{
#if UNITY_5_3_OR_NEWER && !JSENGINE_JSX
		static string Missing { get { return LeftOut.Why("JSX", LeftOut.Jsx); } }
#else
		const string Missing = "JSX needs JsJsx.Library in EngineOptions.Libraries";
#endif
		int m_CastAt = -1; // the last <T>x

		// For a text that failed: what to say when the mistake is JSX in a file that has none. In TypeScript <div>text</div> begins as a cast.
		ParseError NoJsx(ParserOptions options)
		{
			string file = options.File;
			int at = m_TS ? m_CastAt : L.ErrorAt, end = at + 1;
			string s = L.Source;

			if (HasJsx || at < 0 || at >= s.Length || s[at] != '<' || at > L.ErrorAt)
				return null;

			while (end < s.Length && (s[end] == '.' || s[end] == '-' || s[end] == ':' || Lexer.IsNameCodePoint(s[end], false)))
				end++;

			int close = s.IndexOf('>', end);

			if (close < 0 || s[close - 1] != '/' && s.IndexOf("</" + s.Substring(at + 1, end - at - 1), end, System.StringComparison.Ordinal) < 0)
				return null;

			bool isJsx = file != null && (file.EndsWith(".jsx", System.StringComparison.OrdinalIgnoreCase) || file.EndsWith(".tsx", System.StringComparison.OrdinalIgnoreCase));
			return new ParseError { Message = "Unexpected token '<'. " + (isJsx ? Missing : "JSX can stand only in files whose name ends in .jsx or .tsx"), Offset = at };
		}
	}
}
#else
namespace JsEngine.Parsing
{
	internal sealed partial class ParserOptions
	{
		public string File { set { } }
	}

	internal sealed partial class Parser
	{
		static int m_CastAt { set { } }
		ParseError NoJsx(ParserOptions options) { return null; }
	}
}
#endif
