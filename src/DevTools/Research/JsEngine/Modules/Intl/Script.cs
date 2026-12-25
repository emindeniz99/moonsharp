using System;

namespace JsEngine
{
	// The parts of Intl that are written in TypeScript, Script/*.ts: they run when a script reads Intl the first time. Such a text is a function that gets find, which gives a line of
	// the data files, and gives an object with classes for Intl.
	sealed partial class IntlLibrary
	{
		// Until the first touch Intl is a getter. An assignment puts the value there, as for any other global.
		void OfferScripts()
		{
			Name key = R.NameOf("Intl", true);
			var pair = new Accessor
			{
				Getter = new JsFunction { Name = "Intl", Native = (r, at, n, to) => RunScripts() && Return(to, key) },
				Setter = new JsFunction
				{
					Name = "Intl", Length = 1, Native = (r, at, n, to) =>
					{
						r.Define(r.Global, key, Hidden, r.Argument(at, n, 0));
						return r.Return(to, Value.Undefined);
					}
				}
			};
			R.Define(R.Global, key, Flags.Configurable | Flags.Accessor, Value.Of(Tag.Literal, pair));
		}

		bool Return(int to, Name key)
		{
			R.Define(R.Global, key, Hidden, Value.Of(m_Intl));
			return R.Return(to, m_Intl);
		}

		bool RunScripts()
		{
			var find = new JsFunction { Name = "find", Length = 2, Native = Find };

			foreach (string text in m_Scripts)
				if (!RunScript(text, find))
					return false;

			return true;
		}

		bool RunScript(string text, JsFunction find)
		{
			int c;

			if (!R.MayCompile(text) || !R.Reserve(2, out c))
				return false;

			try
			{
				R.Stack[c] = Value.Of(R.Global);

				if (!R.Call(Compiler.CompileScript(R, text, true, false, "Intl"), c, 0, c))
					return false;
			}
			catch (JsError e)
			{
				return !R.IsStopped && R.FailRefused(e);
			}

			// The text sees the Intl of C# without the getter.
			R.Define(R.Global, R.NameOf("Intl", true), Hidden, Value.Of(m_Intl));
			var f = (JsFunction)R.Stack[c].Object;
			R.Stack[c] = Value.Undefined;
			R.Stack[c + 1] = Value.Of(find);

			if (!R.Call(f, c, 1, c))
				return false;

			var made = (PlainObject)R.Stack[c].Object;

			for (int k = 0; k < made.Shape.Count; k++)
				R.Define(m_Intl, made.Shape.KeyOf(k), Hidden, made.Slot(k));

			return true;
		}

		bool Find(Runtime r, int at, int n, int to)
		{
			Value locale = r.Argument(at, n, 0), key = r.Argument(at, n, 1);
			LocaleData data;
			string found = m_Languages.Locales.TryGetValue(Available(WithoutExtensions(r.ToText(ref locale))), out data) ? data.Find(r.ToText(ref key)) : null;
			return found == null ? r.Return(to, Value.Undefined) : r.Return(to, found);
		}
	}
}
