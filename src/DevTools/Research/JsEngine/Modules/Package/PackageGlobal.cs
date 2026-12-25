using System;

namespace JsEngine
{
	// A global whose text runs when a script reads it the first time.
	sealed class PackageGlobal
	{
		readonly Runtime R;
		readonly string m_Name;
		readonly Func<string> m_Text;
		readonly Originals m_Originals;

		public PackageGlobal(Runtime runtime, string name, Func<string> text)
		{
			R = runtime;
			m_Name = name;
			m_Text = text;
			m_Originals = Originals.Of(runtime);
		}

		Name Key { get { return R.NameOf(m_Name, true); } }

		// The global is a getter until then. An assignment puts the value there, as for any other one.
		public void Offer()
		{
			var pair = new Accessor
			{
				Getter = new JsFunction { Name = m_Name, Native = (r, at, n, to) => Load(to) },
				Setter = new JsFunction
				{
					Name = m_Name, Length = 1, Native = (r, at, n, to) =>
					{
						r.Define(r.Global, Key, Flags.Writable | Flags.Configurable, r.Argument(at, n, 0));
						return r.Return(to, Value.Undefined);
					}
				}
			};
			R.Define(R.Global, Key, Flags.Configurable | Flags.Accessor, Value.Of(Tag.Literal, pair));
		}

		bool Load(int to)
		{
			int c;
			string text;

			try { text = m_Text(); }
			catch (Exception e) { return R.FailFor(e); }

			if (text == null)
				return R.Fail("Error", "There is no text for " + m_Name);

			if (!R.Reserve(2, out c))
				return false;

			// The text asks whether the global is there, and must not come here again.
			Value global = Value.Of(R.Global), key = Value.Of(m_Name);

			if (!R.DeleteElement(ref global, ref key, c))
				return false;

			if (Run(text, c) && R.Get(ref global, Key, c) && (!R.Stack[c].IsUndefined || R.Fail("Error", "The text of " + m_Name + " made no " + m_Name)))
			{
				R.Stack[to].Set(ref R.Stack[c]);
				return true;
			}

			Offer(); // what went wrong can be a limit, and the next call has a new one
			return false;
		}

		bool Run(string text, int c)
		{
			if (!R.MayCompile(text))
				return false;

			try
			{
				if (HasExport(text))
					return RunModule(text, c);

				R.IsPackage = true;
				JsFunction script = Compiler.CompileScript(R, text, false, false, m_Name);
				R.IsPackage = false;
				m_Originals.PutInto(script.Code);
				R.Stack[c] = Value.Of(R.Global);
				return R.Call(script, c, 0, c);
			}
			catch (JsError e)
			{
				return !R.IsStopped && R.FailRefused(e);
			}
			catch (NotSupportedException e)
			{
				return R.Fail("SyntaxError", e.Message + " (" + m_Name + ")");
			}
			finally
			{
				R.IsPackage = false;
			}
		}

		// Whether there is an export at the start of a statement, as far as one sees that without reading the text: then it is a module.
		static bool HasExport(string text)
		{
			for (int at = text.IndexOf("export", StringComparison.Ordinal); at >= 0; at = text.IndexOf("export", at + 6, StringComparison.Ordinal))
			{
				int before = at - 1;

				while (before >= 0 && (text[before] == ' ' || text[before] == '\t'))
					before--;

				if ((before < 0 || ";}\n\r/".IndexOf(text[before]) >= 0) && at + 6 < text.Length && " {*".IndexOf(text[at + 6]) >= 0)
					return true;
			}

			return false;
		}

		bool RunModule(string text, int c)
		{
			Value module;
			Func<string, string, ModuleSource> before = R.ModuleLoader;
			R.ModuleLoader = (specifier, referrer) => specifier == m_Name && referrer.Length == 0 ? new ModuleSource { Name = m_Name, Text = text, Compiled = m_Originals.PutInto } : before != null ? before(specifier, referrer) : null;

			try
			{
				if (!R.Import(m_Name, null, "", c))
					return false;
			}
			finally
			{
				R.ModuleLoader = before;
			}

			var promise = (JsObject)R.Stack[c].Object;
			PromiseState state = R.StateOf(promise, out module);

			if (state == PromiseState.Pending)
				return R.Fail("Error", "The module " + m_Name + " waits for something, so it can only be imported");

			if (state == PromiseState.Rejected)
			{
				R.SetHandled(Value.Of(promise), true);
				return R.Rethrow(module, false);
			}

			if (!R.Get(ref module, Key, c))
				return false;

			if (R.Stack[c].IsUndefined && !R.Get(ref module, R.NameOf("default", true), c))
				return false;

			if (!R.Stack[c].IsUndefined)
				R.Define(R.Global, Key, Flags.Writable | Flags.Configurable, R.Stack[c]);

			return true;
		}
	}
}
