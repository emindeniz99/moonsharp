using System;

namespace JsEngine
{
	/// <summary>
	/// JSX in files whose name ends in .jsx or .tsx: <c>Libraries = { JsJsx.Library }</c>. What the elements call is the form that TypeScript has as "react-jsx", an import of
	/// "react/jsx-runtime", or the older one, React.createElement. A file can choose for itself with the comments @jsxImportSource, @jsxRuntime, @jsx and @jsxFrag at its start.
	/// </summary>
	public static class JsJsx
	{
		/// <summary>Elements call <c>jsx</c> of "react/jsx-runtime".</summary>
		public static JsLibrary Library { get { return From("react"); } }

		/// <summary>Elements call <c>jsx</c> of another package or module: "preact" imports "preact/jsx-runtime".</summary>
		public static JsLibrary From(string source)
		{
			if (string.IsNullOrEmpty(source))
				throw new ArgumentNullException(nameof(source));

			return new JsLibrary(r =>
			{
				r.Jsx = () => new JsxFile(source, null, null);
				r.JsxForm = source;
			});
		}

		/// <summary>The older form, which works in scripts of <see cref="Engine.Run"/> too: elements call a function that the file knows by this name, such as <c>h</c>.</summary>
		public static JsLibrary Classic(string factory = "React.createElement", string fragment = "React.Fragment")
		{
			if (!JsxFile.IsPath(factory) || !JsxFile.IsPath(fragment))
				throw new ArgumentException("A name such as h or React.createElement is needed");

			return new JsLibrary(r =>
			{
				r.Jsx = () => new JsxFile(null, factory, fragment);
				r.JsxForm = "=" + factory + " =" + fragment;
			});
		}
	}
}
