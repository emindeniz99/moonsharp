#if JSENGINE_JSX || !UNITY_5_3_OR_NEWER // a tick of a Unity game
using System;
using JsEngine.Parsing;

namespace JsEngine
{
	sealed partial class Runtime
	{
		// The reader of a .jsx or .tsx file, which JsJsx sets (Modules/Jsx). Null: such a file with JSX in it is a mistake.
		public Func<JsxReader> Jsx;
		public string JsxForm; // what of its settings changes the code

		// For CodeCache: null for a file without such a reader.
		static string JsxFormOf(Runtime r, string file) { return r.Jsx != null && IsJsx(file) ? r.JsxForm : null; }

		public void TakeJsx(Runtime from)
		{
			Jsx = from.Jsx;
			JsxForm = from.JsxForm;
		}

		public static bool IsJsx(string file) { return file.EndsWith(".tsx", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".jsx", StringComparison.OrdinalIgnoreCase); }
	}

	sealed partial class Compiler
	{
		static void SetJsx(ParserOptions options, Runtime runtime, string file)
		{
			options.File = file;

			if (runtime.Jsx != null && Runtime.IsJsx(file))
				options.Jsx = runtime.Jsx();
		}

		static bool HasJsx(ParserOptions options) { return options.Jsx != null; }
	}
}
#else // left out
using JsEngine.Parsing;

namespace JsEngine
{
	sealed partial class Runtime
	{
		static string JsxFormOf(Runtime r, string file) { return null; }
		public void TakeJsx(Runtime from) { }
	}

	sealed partial class Compiler
	{
		static void SetJsx(ParserOptions options, Runtime runtime, string file) { options.File = file; }
		static bool HasJsx(ParserOptions options) { return false; }
	}
}
#endif
