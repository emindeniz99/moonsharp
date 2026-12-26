using System.Collections.Generic;

namespace JsEngine
{
	// A let, const or class at the top of a script, which later scripts see too.
	sealed class ScriptVariable
	{
		public Parsing.Variable Variable;
		public Cell Cell;
		public bool IsConstant;
	}

	sealed partial class Runtime
	{
		public DebugHook Debugger { get { return m_Debugger; } }
		public Watcher Watcher { get { return m_Watcher; } }

#if JSENGINE_PACKAGE
		public bool IsPackage; // what is compiled now: a let of the game's scripts does not hide a global from it

		public bool FindScriptVariable(string name, out ScriptVariable v)
		{
			v = null;
			return !IsPackage && m_ScriptVariables.TryGetValue(name, out v);
		}
#else
		public bool IsPackage { get { return false; } }
		public bool FindScriptVariable(string name, out ScriptVariable v) { return m_ScriptVariables.TryGetValue(name, out v); }
#endif

		// isGlobal: var or a function.
		public bool IsLexical(string name) { return m_ScriptVariables.ContainsKey(name); }

		// Null, or the error.
		public JsError CheckDeclaration(string name, bool isGlobal)
		{
			Name known = NameOf(name, false);
			int slot = isGlobal || known == null ? -1 : Global.Shape.Find(known);

			if (m_ScriptVariables.ContainsKey(name) || slot >= 0 && (Global.Shape.FlagsOf(slot) & Flags.Configurable) == 0)
				return new JsError("SyntaxError: Identifier '" + name + "' has already been declared") { Name = "SyntaxError", Text = "SyntaxError: Identifier '" + name + "' has already been declared" };

			return null;
		}

		public void Declare(Many<ScriptVariable> added)
		{
			for (int k = 0; k < added.Count; k++)
			{
				ScriptVariable v = added[k];
				m_ScriptVariables[v.Variable.Name] = v;
				m_IsMathHidden |= v.Variable.Name == "Math"; // Tests/Api, AnotherMath

				// It hides a property of the global object: what found that one by its place has to look again.
				if (Global.Shape.Find(NameOf(v.Variable.Name, true)) >= 0)
					Global.Shape = Global.Shape.Copy();
			}
		}
	}
}
