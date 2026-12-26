using System;

namespace JsEngine
{
	// Globals whose text runs when a script reads one of them the first time.
	sealed class PackageGlobal
	{
		readonly Runtime R;
		readonly string m_Name; // of the text: the first of them
		readonly string[] m_Names;
		readonly Accessor[] m_Offers; // what stands in the place of each until then
		readonly Func<string> m_Text;
		readonly Originals m_Originals;

		public PackageGlobal(Runtime runtime, string names, Func<string> text)
		{
			R = runtime;
			m_Names = names.Split(' ');
			m_Name = m_Names[0];
			m_Offers = new Accessor[m_Names.Length];
			m_Text = text;
			m_Originals = Originals.Of(runtime);
		}

		Name Key(int k) { return R.NameOf(m_Names[k], true); }

		public void Offer()
		{
			for (int k = 0; k < m_Names.Length; k++)
				Offer(k);
		}

		// The global is a getter until then. An assignment puts the value there, as for any other one.
		void Offer(int k)
		{
			m_Offers[k] = new Accessor
			{
				Getter = new JsFunction { Name = m_Names[k], Native = (r, at, n, to) => Load(k, to) },
				Setter = new JsFunction
				{
					Name = m_Names[k], Length = 1, Native = (r, at, n, to) =>
					{
						r.Define(r.Global, Key(k), Flags.Writable | Flags.Configurable, r.Argument(at, n, 0));
						return r.Return(to, Value.Undefined);
					}
				}
			};
			R.Define(R.Global, Key(k), Flags.Configurable | Flags.Accessor, Value.Of(Tag.Literal, m_Offers[k]));
		}

		// False: a script has put something of its own there, or has taken it away.
		bool IsOffered(int k)
		{
			int slot = R.Global.Shape.Find(Key(k));
			return slot >= 0 && ReferenceEquals(R.Global.Slot(slot).Object, m_Offers[k]);
		}

		bool Load(int which, int to)
		{
			int c;
			string text;

			try { text = m_Text(); }
			catch (Exception e) { return R.FailFor(e); }

			if (text == null)
				return R.Fail("Error", "There is no text for " + m_Name);

			if (!R.Reserve(2, out c))
				return false;

			// The text asks whether a global is there, and must not come here again.
			Value global = Value.Of(R.Global);
			var wanted = new bool[m_Names.Length];

			for (int k = 0; k < m_Names.Length; k++)
			{
				Value key = Value.Of(m_Names[k]);
				wanted[k] = IsOffered(k);

				if (wanted[k] && !R.DeleteElement(ref global, ref key, c))
					return false;
			}

			wanted[which] = true; // by a getter that a script kept
			bool ok = Run(text, c, wanted);

			for (int k = 0; k < m_Names.Length && ok; k++)
				if (wanted[k])
					ok = R.Get(ref global, Key(k), c) && (!R.Stack[c].IsUndefined || R.Fail("Error", "The text of " + m_Name + " made no " + m_Names[k]));

			if (ok)
				return R.Get(ref global, Key(which), to);

			// What went wrong can be a limit, and the next call has a new one.
			for (int k = 0; k < m_Names.Length; k++)
				if (wanted[k])
					Offer(k);

			return false;
		}

		bool Run(string text, int c, bool[] wanted)
		{
			if (!R.MayCompile(text))
				return false;

			try
			{
				if (HasExport(text))
					return RunModule(text, c, wanted);

				R.Package = m_Originals.PutInto;
				JsFunction script = R.CodeOf(text, false, m_Name, null, null, m_Originals.PutInto);
				R.Package = null;

				if (script == null)
					return false;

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
				R.Package = null;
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

		bool RunModule(string text, int c, bool[] wanted)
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

			for (int k = 0; k < m_Names.Length; k++)
			{
				if (!wanted[k])
					continue;

				if (!R.Get(ref module, Key(k), c) || R.Stack[c].IsUndefined && k == 0 && !R.Get(ref module, R.NameOf("default", true), c))
					return false;

				if (!R.Stack[c].IsUndefined)
					R.Define(R.Global, Key(k), Flags.Writable | Flags.Configurable, R.Stack[c]);
			}

			return true;
		}
	}
}
