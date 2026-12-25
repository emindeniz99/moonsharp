#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || MOONSHARP_HOT_RELOAD // see NoReload.cs
using System.Collections.Generic;

namespace MoonSharp.Interpreter.Execution.Reload
{
	/// <summary>
	/// Runs the top of a new text over the variables of a run: the chunk asks for each statement whether it is to run, and for each field of
	/// a table that is there whether it is to be set.
	/// </summary>
	internal sealed class HotExchange
	{
		readonly HotFile m_File;
		readonly HotRun m_Run;
		readonly HotSource m_Source;
		readonly HotUndo m_Undo;
		readonly ScriptReload m_Result;
		readonly DynValue m_Returned;
		// The variables and fields that have another value now, and those where another object is.
		readonly List<string> m_Changed = new List<string>();
		readonly List<string> m_Replaced = new List<string>();
		HotStatement m_Running;
		readonly List<DynValue> m_Before = new List<DynValue>();
		Table m_Table; // of the statement whose fields are asked for

		public HotExchange(HotFile file, HotRun run, HotSource source, HotUndo undo, ScriptReload result)
		{
			m_File = file;
			m_Run = run;
			m_Source = source;
			m_Undo = undo;
			m_Result = result;
			m_Returned = run.Returned;
		}

		public bool Run(int number)
		{
			Settle();
			HotStatement s = m_Source.Statements[number];
			m_Table = null;

			if (s.Steps != null)
			{
				DynValue there = s.IsReturn ? m_Run.Returned : ValueOf(s.Targets[0]);

				if (there.Type == DataType.Table)
				{
					m_Table = there.Table;
					return false;
				}
			}

			if (s.Old != null && s.Same && !m_Source.Reads(s.From, s.To, m_Replaced) && !(s.Computed && m_Source.Reads(s.From, s.To, m_Changed)))
				return false;

			m_Running = s;
			m_Before.Clear();
			m_Result.Statements++;

			foreach (HotTarget t in s.Targets)
			{
				m_Before.Add(t != null ? ValueOf(t) : DynValue.Nil);

				if (t == null)
					continue;

				Table table = TableOf(t);

				if (table != null)
				{
					DynValue key = t.Keys.Length > 0 ? t.Keys[t.Keys.Length - 1] : DynValue.NewString(t.Variable);
					m_Undo.Save(table, key);

					// 'global x = 1' is an error when there is an x.
					if (s.DefinesGlobals)
						table.Set(key, DynValue.Nil);
				}
			}

			return true;
		}

		// What the statement that ran last has changed.
		void Settle()
		{
			HotStatement s = m_Running;
			m_Running = null;

			for (int k = 0; s != null && k < s.Targets.Count; k++)
				if (s.Targets[k] != null)
					Changed(s.Targets[k].Path, m_Before[k], ValueOf(s.Targets[k]));
		}

		void Changed(string path, DynValue before, DynValue now)
		{
			if (path == null || before.Equals(now))
				return;

			m_Changed.Add(path);

			if (before.Type == DataType.Table || before.Type == DataType.UserData)
				m_Replaced.Add(path);
		}

		// The table that holds the variable or field, or null for a variable at the top of the file and when there is none.
		Table TableOf(HotTarget t)
		{
			if (t.Keys.Length == 0)
				return t.Cell == null ? Globals : null;

			DynValue value = t.Cell == null ? Raw(Globals, DynValue.NewString(t.Variable)) : m_Run.Find(t.Cell).Get().ToDynValue();

			for (int k = 0; k < t.Keys.Length - 1; k++)
				value = Raw(value.Type == DataType.Table ? value.Table : null, t.Keys[k]);

			return value.Type == DataType.Table ? value.Table : null;
		}

		Table Globals
		{
			get
			{
				DynValue environment = m_Run.Environment.Get().ToDynValue();
				return environment.Type == DataType.Table ? environment.Table : null;
			}
		}

		static DynValue Raw(Table table, DynValue key)
		{
			return (table != null ? table.RawGet(key) : null) ?? DynValue.Nil;
		}

		DynValue ValueOf(HotTarget t)
		{
			if (t.Cell != null && t.Keys.Length == 0)
				return m_Run.Find(t.Cell).Get().ToDynValue();

			return Raw(TableOf(t), t.Keys.Length > 0 ? t.Keys[t.Keys.Length - 1] : DynValue.NewString(t.Variable));
		}

		public bool Field(int number, int step)
		{
			if (m_Table == null)
				return false;

			HotStep s = m_Source.Statements[number].Steps[step];

			return s.Changed || m_Source.Reads(s.From, s.To, m_Replaced)
				|| (m_Source.IsQuiet(s.From, s.To) && m_Source.IsOnlySetHere(s) && m_Source.Reads(s.From, s.To, m_Changed));
		}

		public void Set(int number, int step, DynValue value, DynValue[] keys)
		{
			HotStep s = m_Source.Statements[number].Steps[step];
			Table table = m_Table;

			if (s.IsMetatable)
			{
				m_Undo.SaveMetatable(table);
				table.MetaTable = value.Type == DataType.Table ? value.Table : null;
				m_Result.Fields++;
				return;
			}

			if (s.OfMetatable)
				table = table.MetaTable;

			for (int k = 0; k < keys.Length - 1; k++)
			{
				DynValue next = Raw(table, keys[k]);
				table = next.Type == DataType.Table ? next.Table : null;
			}

			if (table == null)
			{
				m_Result.Keep(m_Source.LineOf(s.From) + "the table of this field is gone, so the field was not set");
				return;
			}

			DynValue key = keys[keys.Length - 1];
			DynValue before = Raw(table, key);
			m_Undo.Save(table, key);
			table.Set(key, value);
			m_Result.Fields++;
			Changed(s.Path, before, value);
		}

		/// <summary>The value that the new text returns.</summary>
		public void Keep(DynValue value)
		{
			DynValue loaded = Raw(m_File.Script.Globals, DynValue.NewString("package"));
			loaded = Raw(loaded.Type == DataType.Table ? loaded.Table : null, DynValue.NewString("loaded"));

			// What require gives from now on.
			if (loaded.Type == DataType.Table && m_Run.Arguments.Length > 0 && Raw(loaded.Table, m_Run.Arguments[0]).Equals(m_Returned))
			{
				m_Undo.Save(loaded.Table, m_Run.Arguments[0]);
				loaded.Table.Set(m_Run.Arguments[0], value);
			}

			if (!value.Equals(m_Returned))
				m_Result.Keep(m_File.Name + ": the file returns another value now: who has the old one keeps it");
		}

		/// <summary>All of the text has run: what is gone from it.</summary>
		public void End()
		{
			Settle();

			foreach (HotStatement s in m_Source.Statements)
				if (s.Old != null)
					s.Old.Found = true;

			foreach (HotStatement s in m_Source.Before.Statements)
			{
				if (s.Found || s.IsLocal || s.IsReturn)
					continue;

				if (s.Function != null && s.HasTarget)
				{
					HotTarget t = s.Targets[0];
					HotFunction f = m_File.FunctionOf(t.Cell == null || m_Run.Find(t.Cell) != null ? ValueOf(t) : null);

					if (f != null && (f == s.Function || f.Old == s.Function))
					{
						Table table = TableOf(t);

						if (table != null)
							table.Set(t.Keys.Length > 0 ? t.Keys[t.Keys.Length - 1] : DynValue.NewString(t.Variable), DynValue.Nil);
					}
				}
				else if (s.Key.Length > 0)
				{
					m_Result.Keep(string.Format("{0}line {1} of the old text is gone or changed: what it did stays", m_File.Name + ": ", m_Source.Before.Tokens[s.From].FromLine));
				}
			}
		}
	}
}
#endif
