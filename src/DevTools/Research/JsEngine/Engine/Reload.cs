using System;
using System.Collections.Generic;
using System.Text;
using JsEngine.Parsing;

namespace JsEngine
{
	// A module gets another text while its objects live. The rules, for who changes a game that runs:
	// - Nothing happens if the new text does not compile or link.
	// - A variable at the top keeps its cell, so that everybody who uses it, other modules too, sees its new value.
	// - A statement at the top that is as before does not run again: `const enemies = new Map()` keeps its enemies. A changed one runs, and so does a variable that is
	//   computed from a changed one, unless that makes an object with `new`.
	// - Functions that are there, whoever holds them, go on with the code of their successor. A class stays the same object: its instances see the new methods.
	// - A generator or an async function that waits ends with the old code.
	//
	// It needs EngineOptions.HotReload before the module is loaded: then every function is on a list, and each variable at the top is in a cell.

	// What the compiler notes for it, and what it must leave out the next time.
	sealed class Reloading
	{
		public Program Program;
		public readonly List<Identifier> Reads = new List<Identifier>(); // by the code at the top
		public readonly List<int> News = new List<int>(); // where it says new
		public readonly HashSet<int> Skips = new HashSet<int>(); // where statements, declarators and static fields begin that do not run again
		public readonly Dictionary<string, Name> Privates = new Dictionary<string, Name>(); // the private names of the classes at the top: those of the objects that live
	}

#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD // not in a finished game: Engine.Reload
	// The functions with one code that are still there.
	sealed class Living
	{
		readonly List<WeakReference<JsFunction>> m_All = new List<WeakReference<JsFunction>>();
		int m_Most = 32;

		public void Add(JsFunction f)
		{
			if (m_All.Count >= m_Most)
			{
				JsFunction there;
				m_All.RemoveAll(w => !w.TryGetTarget(out there));
				m_Most = Math.Max(32, 2 * m_All.Count);
			}

			m_All.Add(new WeakReference<JsFunction>(f));
		}

		public List<JsFunction> Now()
		{
			var all = new List<JsFunction>();
			JsFunction f;

			foreach (WeakReference<JsFunction> w in m_All)
				if (w.TryGetTarget(out f))
					all.Add(f);

			return all;
		}
	}

	// A statement at the top of a module, or one variable of it.
	sealed class TopItem
	{
		public int Start, End;
		public string Key;      // what it declares; null: only its text says which one it is
		public string Text;     // without the texts of the functions in it
		public string[] Names;
		public ClassNode Class;
		public bool IsFunction;
		public TopItem Old;     // the one before that it stands for
		public bool Runs;
	}

	sealed class ReloadPlan
	{
		readonly string m_Source, m_OldSource;
		readonly FunctionCode m_Code, m_OldCode;
		public readonly List<TopItem> Items;
		public readonly Reloading Next = new Reloading();
		public string Why; // objects that live are not as new ones would be; null: they are

		// code: of the new text, compiled once to see what it has. unfinished: what the last time did not come to its end.
		public ReloadPlan(FunctionCode oldCode, Program old, FunctionCode code, Reloading notes, HashSet<string> unfinished)
		{
			m_Code = code;
			m_OldCode = oldCode;
			m_Source = code.Source;
			m_OldSource = oldCode.Source;
			List<TopItem> before = ItemsOf(old, m_OldSource, m_OldCode);
			Items = ItemsOf(notes.Program, m_Source, m_Code);
			var changed = new HashSet<string>();

			foreach (TopItem one in Items)
			{
				one.Old = before.Find(o => o.Key != null ? o.Key == one.Key : one.Key == null && o.Text == one.Text);
				before.Remove(one.Old);
				one.Runs = one.Old == null || !one.IsFunction && one.Old.Text != one.Text || unfinished != null && unfinished.Contains(one.Key ?? one.Text);

				if (one.Runs)
					changed.UnionWith(one.Names);

				if (one.Class != null && one.Old != null && Why == null)
					Why = one.Old.Text != one.Text ? "the class " + one.Names[0] + " has another parent or other computed names" : NewIn(one);
			}

			TopItem gone = before.Find(o => o.Class != null);

			if (gone != null && Why == null)
				Why = "the class " + gone.Names[0] + " is gone";

			for (bool again = true; again;)
			{
				again = false;

				foreach (TopItem one in Items)
				{
					if (one.Runs || one.Key == null || one.IsFunction || one.Class != null || notes.News.Exists(at => at >= one.Start && at < one.End))
						continue;

					if (notes.Reads.Exists(r => r.Start >= one.Start && r.Start < one.End && changed.Contains(r.Name)))
					{
						one.Runs = again = true;
						changed.UnionWith(one.Names);
					}
				}
			}

			foreach (TopItem one in Items)
				if (!one.Runs)
				{
					Next.Skips.Add(one.Start);

					if (one.Class != null)
						Statics(one);
				}

			foreach (ClassCode c in oldCode.Classes)
				if (c.Privates != null)
					foreach (Name name in c.Privates)
						Next.Privates[c.Name + name.Description] = name;
		}

		// What only a new object gets: from a field, the constructor or start(). The functions in them are not looked at, since those that live get their new code.
		string NewIn(TopItem one)
		{
			Dictionary<string, string> before = OnlyOnce(one.Old, m_OldSource, m_OldCode);

			foreach (KeyValuePair<string, string> now in OnlyOnce(one, m_Source, m_Code))
			{
				string was;

				if (!before.TryGetValue(now.Key, out was) || was != now.Value)
					return now.Key + " of " + one.Names[0] + (was == null ? " is new" : " has changed");

				before.Remove(now.Key);
			}

			foreach (string name in before.Keys)
				if (name.EndsWith("()", StringComparison.Ordinal)) // a field that is gone harms nobody
					return name + " of " + one.Names[0] + " is gone";

			return null;
		}

		static Dictionary<string, string> OnlyOnce(TopItem one, string source, FunctionCode code)
		{
			var all = new Dictionary<string, string>();
			FunctionCode constructor = null; // it has the functions in the fields

			foreach (ClassCode c in code.Classes)
			{
				FunctionCode f = code.Functions[c.Constructor];

				if (f.Start >= one.Start && f.Start < one.End && (constructor == null || f.Start < constructor.Start))
					constructor = f;
			}

			foreach (Node n in one.Class.Body)
			{
				var m = n as MethodDefinition;
				var p = n as PropertyDefinition;

				if (p != null && !p.Static)
					all["the field " + source.Substring(p.Key.Start, p.Key.End - p.Key.Start)] = Plain(source, p.Start, p.End, constructor);
				else if (m != null && !m.Static && !m.Computed)
				{
					string name = source.Substring(m.Key.Start, m.Key.End - m.Key.Start);

					if (name == "constructor" || name == "start" && one.Class.SuperClass != null)
						all[name + "()"] = Plain(source, m.Key.End, m.Value.End, Array.Find(code.Functions, f => f.End == m.Value.End && f.Start >= m.Start) ?? constructor);
				}
			}

			return all;
		}

		// Static fields and blocks that are as before.
		void Statics(TopItem one)
		{
			var before = new HashSet<string>();

			foreach (Node n in one.Old.Class.Body)
				if (IsStatic(n))
					before.Add(Plain(m_OldSource, n.Start, n.End, null));

			foreach (Node n in one.Class.Body)
				if (IsStatic(n) && before.Contains(Plain(m_Source, n.Start, n.End, null)))
					Next.Skips.Add(n.Start);
		}

		static bool IsStatic(Node n) { return n is StaticBlock || n is PropertyDefinition && ((PropertyDefinition)n).Static; }

		static List<TopItem> ItemsOf(Program program, string source, FunctionCode code)
		{
			var all = new List<TopItem>();

			foreach (Statement s in program.Body)
			{
				Statement inner = s;
				Expression declared = null;
				bool isDefault = false;

				switch (s.Kind)
				{
					case NodeKind.ImportDeclaration: case NodeKind.ExportAllDeclaration:
						continue;
					case NodeKind.ExportNamedDeclaration:
						inner = ((ExportNamedDeclaration)s).Declaration;
						break;
					case NodeKind.ExportDefaultDeclaration:
						declared = ((ExportDefaultDeclaration)s).Declaration;
						isDefault = true;
						break;
				}

				if (inner == null)
					continue;

				if (inner is DeclarationStatement)
					declared = ((DeclarationStatement)inner).Declaration;

				var f = declared as FunctionNode;
				var c = declared as ClassNode;

				if (inner is VariableDeclaration)
				{
					foreach (VariableDeclarator d in ((VariableDeclaration)inner).Declarations)
					{
						string[] names = Compiler.NamesIn(d.Id);
						all.Add(new TopItem { Start = d.Start, End = d.End, Names = names, Key = "variable " + string.Join(",", names), Text = Plain(source, d.Start, d.End, code) });
					}
				}
				else if (f != null && f.Kind == NodeKind.FunctionDeclaration && f.Id != null)
					all.Add(new TopItem { Start = f.Start, End = f.End, Names = new[] { f.Id.Name }, Key = "function " + f.Id.Name, Text = "", IsFunction = true });
				else if (c != null)
				{
					string name = c.Id != null ? c.Id.Name : "default";
					all.Add(new TopItem { Start = isDefault || inner != s ? s.Start : inner.Start, End = c.End, Names = new[] { name }, Key = "class " + name, Class = c, Text = HeadOf(c, source) });
				}
				else
					all.Add(new TopItem { Start = s.Start, End = s.End, Names = Compiler.NamesIn(inner), Key = isDefault ? "default" : null, Text = Plain(source, s.Start, s.End, code) });
			}

			return all;
		}

		// What a class cannot change without being another one.
		static string HeadOf(ClassNode c, string source)
		{
			var b = new StringBuilder();

			// Its decorators can have replaced or noted whatever it had, so every change makes another one, which they get too.
			if (Compiler.HasDecorators(c))
				b.Append(Plain(source, c.Decorators != null && c.Decorators.Length > 0 ? Math.Min(c.Start, c.Decorators[0].Start) : c.Start, c.End, null));

			if (c.SuperClass != null)
				b.Append(Plain(source, c.SuperClass.Start, c.SuperClass.End, null));

			foreach (Node n in c.Body)
			{
				var m = n as MethodDefinition;
				var p = n as PropertyDefinition;

				if (m != null && m.Computed)
					b.Append("\n[").Append(Plain(source, m.Key.Start, m.Key.End, null));
				else if (p != null && (p.Computed || p.Accessor))
					b.Append("\n[").Append(Plain(source, p.Start, p.End, null));
			}

			return b.ToString();
		}

		// A piece of the text without comments and with one space for many; what stands in functions of the code is left out.
		static string Plain(string source, int from, int to, FunctionCode code)
		{
			var b = new StringBuilder();

			for (int k = from; k < to; k++)
			{
				if (code != null)
				{
					int end = -1;

					foreach (FunctionCode f in code.Functions)
						if (f.Start == k && f.End <= to && f.End > end && !(f.Start == from && f.End == to && f.End == 0))
							end = f.End;

					if (end > k)
					{
						b.Append('\u0001');
						k = end - 1;
						continue;
					}
				}

				char c = source[k];

				if (IsComment(source, k, to))
					k = After(source, k, to) - 1;
				else if (c == '"' || c == '\'' || c == '`' || c == '/')
				{
					int end = After(source, k, to);
					b.Append(source, k, end - k);
					k = end - 1;
				}
				else if (!char.IsWhiteSpace(c))
					b.Append(c);
				else if (b.Length > 0 && b[b.Length - 1] != ' ')
					b.Append(' ');
			}

			return b.ToString().Trim();
		}

		static bool IsComment(string s, int k, int to) { return s[k] == '/' && k + 1 < to && (s[k + 1] == '/' || s[k + 1] == '*'); }

		// The place behind the comment, the text, the template, the pattern or else the character at k, in a text that the parser took.
		static int After(string s, int k, int to)
		{
			char c = s[k];

			if (IsComment(s, k, to))
			{
				int end = s[k + 1] == '/' ? s.IndexOf('\n', k) : s.IndexOf("*/", k + 2, StringComparison.Ordinal) + 2;
				return end < k + 2 || end > to ? to : end;
			}

			if (c != '"' && c != '\'' && c != '`' && (c != '/' || !IsPattern(s, k)))
				return k + 1;

			bool inClass = false; // [/] in a pattern

			for (k++; k < to; k++)
			{
				if (s[k] == '\\')
					k++;
				else if (s[k] == c && !inClass)
					return k + 1;
				else if (c == '/' && (s[k] == '[' || s[k] == ']'))
					inClass = s[k] == '[';
				else if (c == '`' && s[k] == '$' && k + 1 < to && s[k + 1] == '{')
				{
					int open = 1;

					for (k += 2; k < to && open > 0; k = After(s, k, to))
						open += s[k] == '{' ? 1 : s[k] == '}' ? -1 : 0;

					k--;
				}
			}

			return to;
		}

		// Whether the / at k begins a pattern: not after a value, which it divides.
		static bool IsPattern(string s, int k)
		{
			while (k > 0 && char.IsWhiteSpace(s[k - 1]))
				k--;

			int end = k;

			while (k > 0 && (char.IsLetterOrDigit(s[k - 1]) || s[k - 1] == '_' || s[k - 1] == '$'))
				k--;

			if (k < end)
				return Array.IndexOf(new[] { "return", "typeof", "case", "in", "of", "delete", "void", "throw", "new", "instanceof", "yield", "await", "else", "do" }, s.Substring(k, end - k)) >= 0;

			return k == 0 || ")]}\"'`.".IndexOf(s[k - 1]) < 0 && !(k > 1 && s[k - 1] == s[k - 2] && (s[k - 1] == '+' || s[k - 1] == '-'));
		}
	}

	sealed partial class Runtime
	{
		public bool HotReload;
		public bool ReloadsWhole; // Reload changes nothing if WhyNot has a reason then
		public string WhyNot;     // of the last Reload: why objects that live would not be as new ones

		public bool HasModule(string name)
		{
			return m_Modules != null && (m_Modules.ContainsKey(name) || m_Modules.ContainsKey(name + " as json") || m_Modules.ContainsKey(name + " as text"));
		}

		// Stack[to] = the promise of the new run, or undefined if there is nothing new.
		public bool Reload(ModuleSource source, int to)
		{
			Module m;
			JsObject promise = null;
			WhyNot = null;

			foreach (string type in new[] { "json", "text" })
				if (m_Modules.TryGetValue(source.Name + " as " + type, out m))
				{
					int own, before;

					if (!Hold(6, out own, out before))
						return false;

					Stack[own] = Value.Of(source.Text);
					bool ok = type == "text" || ReadJson(source.Text, own);
					Value made = Stack[own];
					m_NativeTop = before;

					if (!ok)
						return false;

					m.Own["default"].Value = made;
					FulfillPromise(promise = NewPromise(), Value.Undefined);
				}

			if (!m_Modules.TryGetValue(source.Name, out m) || m.Code == null || m.Code.Source == source.Text && m.State != ModuleState.Failed && m.Unfinished == null)
				return Return(to, promise != null ? Value.Of(promise) : Value.Undefined);

			if (m.State == ModuleState.Running && ReloadsWhole)
			{
				WhyNot = m.Name + " still waits at its top";
				return Return(to, Value.Undefined);
			}

			if (m.State == ModuleState.Running)
				return Fail("Error", "The module " + m.Name + " still waits at its top");

			var added = new List<string>();
			ReloadPlan plan;
			Module next;

			bool isReady = false;

			try
			{
				isReady = Prepare(m, source, added, out next, out plan);

				if (isReady && m.State == ModuleState.Done && m.Unfinished == null)
					WhyNot = plan.Why;
			}
			finally
			{
				// As in Import, also after an exception of the host's loader.
				if (!isReady || ReloadsWhole && WhyNot != null)
					foreach (string name in added)
						m_Modules.Remove(name);
			}

			if (!isReady || ReloadsWhole && WhyNot != null)
				return isReady && Return(to, Value.Undefined);

			// From here on it is the new one.
			FunctionCode old = m.Code;
			bool ran = m.State == ModuleState.Done;
			bool sameNames = m.Namespace == null || SameExports(m, next);
			m.Take(next);
			m.State = ModuleState.Linked;

			if (!MakeFunction(m))
				return false;

			if (!sameNames)
			{
				var data = (NamespaceCells)m.Namespace.Data;
				m.Namespace = null;
				data.Own.Value = Value.Of(NamespaceOf(m));
				((NamespaceCells)m.Namespace.Data).Own = data.Own;
			}

			var top = new Dictionary<string, Cell>();
			var statics = new List<JsFunction>();

			for (int k = 0; k < m.Code.Captured.Length; k++)
				top[m.Code.Captured[k].Name] = m.Function.Cells[k];

			foreach (TopItem one in plan.Items)
				if (one.Old != null && !one.Runs && ran)
					Follow(one, old, m.Code, top, statics);

			m.Unfinished = new HashSet<string>();

			foreach (TopItem one in plan.Items)
				if (one.Runs || !ran)
					m.Unfinished.Add(one.Key ?? one.Text);

			promise = NewPromise();
			var order = new List<Module>();
			Order(m, order, new HashSet<Module>());

			bool runs = RunModules(order, 0, m, promise, "");

			if (!runs && m.State == ModuleState.Linked)
				m.Fail(Error); // something that it imports failed

			if (runs && !RunStatics(statics))
			{
				runs = false;
				promise = NewPromise();
			}

			if (!runs && m_Stopped)
				return false;

			if (!runs)
				RejectPromise(promise, Error);

			return Return(to, promise);
		}

		bool RunStatics(List<JsFunction> all)
		{
			int own, before;

			if (!Hold(1, out own, out before))
				return false;

			bool ok = true;

			foreach (JsFunction f in all)
				ok = ok && CallWith(f, Value.Of(f.Home), 0, default(Value), own);

			m_NativeTop = before;
			return ok;
		}

		// Compiles and links the new text. The module that runs is not touched.
		bool Prepare(Module m, ModuleSource source, List<string> added, out Module next, out ReloadPlan plan)
		{
			next = new Module { Name = m.Name };
			plan = null;

			if (!Room(3 * TreeBytes(source.Text)))
				return false;

			try
			{
				var notes = new Reloading();
				Compiler.CompileModule(this, next, source.Text, source.IsTypeScript, notes);
				ParseError error;
				ParserOptions options = Compiler.OptionsFor(this, m.Name, source.IsTypeScript);
				options.Module = true;
				options.GoesOn = null; // it was read before
				Program old = Parser.Parse(m.Code.Source, options, out error);
				plan = new ReloadPlan(m.Code, old, next.Code, notes, m.Unfinished);

				if (m.State != ModuleState.Done)
					plan.Next.Skips.Clear(); // it never ran to its end

				next = new Module { Name = m.Name };
				Compiler.CompileModule(this, next, source.Text, source.IsTypeScript, plan.Next);
			}
			catch (JsError e)
			{
				return !m_Stopped && FailRefused(e);
			}
			catch (NotSupportedException e)
			{
				return Fail("SyntaxError", e.Message + " (" + m.Name + ")");
			}

			if (next.Code.Debug != null)
				Debugger.Loaded(next.Code);

			next.Imported = new Module[next.Requests.Count];

			for (int k = 0; k < next.Imported.Length; k++)
				if (!Load(next.Requests[k], next.Types[k], m.Name, added, 0, out next.Imported[k]))
					return false;

			foreach (KeyValuePair<string, Cell> one in m.Own)
				next.Own[one.Key] = one.Value;

			foreach (ModuleImport c in next.Cells)
				if (c.Own != null && !c.IsMeta && !next.Own.ContainsKey(c.Own))
					next.Own[c.Own] = new Cell { Value = c.StartsEmpty ? Value.Undefined : Value.Of(Tag.Hole, null) };

			foreach (Module i in next.Imported)
				if (!Link(i))
					return false;

			Cell cell;

			foreach (ModuleImport c in next.Checks)
				if (!CellOf(next, c, out cell))
					return false;

			foreach (ModuleImport c in next.Exports.Values)
				if (c.From >= 0 && !CellOf(next, c, out cell))
					return false;

			foreach (ModuleImport c in next.Cells)
				if (!c.IsMeta && !CellOf(next, c, out cell))
					return false;

			return true;
		}

		bool SameExports(Module a, Module b)
		{
			HashSet<string> x = new HashSet<string>(), y = new HashSet<string>();
			NamesOf(a, x, new HashSet<Module>(), true);
			NamesOf(b, y, new HashSet<Module>(), true);
			return x.SetEquals(y);
		}

		// ---- the functions that live ----

		void Follow(TopItem one, FunctionCode old, FunctionCode next, Dictionary<string, Cell> top, List<JsFunction> statics)
		{
			var done = new HashSet<FunctionCode>();

			foreach (ClassCode c in next.Classes)
			{
				int start = next.Functions[c.Constructor].Start;

				if (start < one.Start || start >= one.End)
					continue;

				ClassCode before = Array.Find(old.Classes, b => b.Name == c.Name && old.Functions[b.Constructor].Start >= one.Old.Start && old.Functions[b.Constructor].Start < one.Old.End);

				if (before != null)
					FollowClass(before, old, c, next, top, statics, done);
			}

			FollowAll(Inside(old, one.Old.Start, one.Old.End, done), old.Source, Inside(next, one.Start, one.End, done), next.Source, top);
		}

		static List<FunctionCode> Inside(FunctionCode code, int from, int to, HashSet<FunctionCode> but)
		{
			var all = new List<FunctionCode>();

			foreach (FunctionCode f in code.Functions)
				if (f.End > f.Start && f.Start >= from && f.End <= to && !but.Contains(f))
					all.Add(f);

			all.Sort((a, b) => a.Start - b.Start);
			return all;
		}

		// Which function is which: first those with the same text, in their order; between them, if there are as many as before, each by its place and name.
		void FollowAll(List<FunctionCode> old, string oldSource, List<FunctionCode> next, string source, Dictionary<string, Cell> top)
		{
			int o = 0, n = 0;

			while (o < old.Count || n < next.Count)
			{
				int same = -1, at = -1;

				for (int sum = 0; same < 0 && sum <= old.Count - o + next.Count - n; sum++)
					for (int k = 0; k <= sum && same < 0; k++)
						if (o + k < old.Count && n + sum - k < next.Count && TextOf(old[o + k], oldSource) == TextOf(next[n + sum - k], source))
						{
							same = o + k;
							at = n + sum - k;
						}

				int endOld = same < 0 ? old.Count : same, endNew = same < 0 ? next.Count : at;

				if (endOld - o == endNew - n)
					for (int k = 0; k < endOld - o; k++)
						if (old[o + k].Name == next[n + k].Name && old[o + k].Kind == next[n + k].Kind)
							FollowOne(old[o + k], oldSource, next[n + k], source, top);

				if (same >= 0)
					FollowOne(old[same], oldSource, next[at], source, top);

				o = endOld + 1;
				n = endNew + 1;
			}
		}

		static string TextOf(FunctionCode f, string source) { return source.Substring(f.Start, f.End - f.Start); }

		void FollowOne(FunctionCode old, string oldSource, FunctionCode next, string source, Dictionary<string, Cell> top)
		{
			foreach (JsFunction f in old.Living.Now())
				if (f.Code == old)
					GoOnAs(f, next, top, f);

			FollowAll(Inside(old, 0, int.MaxValue, new HashSet<FunctionCode>()), oldSource, Inside(next, 0, int.MaxValue, new HashSet<FunctionCode>()), source, top);
		}

		// f gets the new code with the variables that it wants: those that the functions `from` hold, and those at the top. If one is missing f stays as it is.
		bool GoOnAs(JsFunction f, FunctionCode next, Dictionary<string, Cell> top, params JsFunction[] from)
		{
			var cells = new Cell[next.Captured.Length];
			var values = new Value[next.Taken.Length];

			for (int k = 0; k < cells.Length; k++)
			{
				Variable v = next.Captured[k];

				if (v.IsExternal ? !top.TryGetValue(v.Name, out cells[k]) : !FindCell(from, v.Name, out cells[k]) && !(v.Scope != null && v.Scope.Kind == ScopeKind.Class && top.TryGetValue("class " + v.Name, out cells[k])))
					return StaysOld(next, v.Name);
			}

			for (int k = 0; k < values.Length; k++)
			{
				Cell cell;

				if (!FindCell(from, next.Taken[k].Name, out cell) || cell.Value.IsHole)
					return StaysOld(next, next.Taken[k].Name);

				values[k] = cell.Value;
			}

			f.Code = next;
			f.Cells = cells;
			f.Values = values;
			next.Living.Add(f);
			return true;
		}

		bool StaysOld(FunctionCode next, string variable)
		{
			WhyNot = WhyNot ?? "a function that is held " + (string.IsNullOrEmpty(next.Name) ? "" : "(" + next.Name + ") ") + "never saw the variable " + variable + ", which it wants now";
			return false;
		}

		static bool FindCell(JsFunction[] from, string name, out Cell cell)
		{
			foreach (JsFunction f in from)
			{
				for (int k = 0; k < f.Code.Captured.Length; k++)
					if (f.Code.Captured[k].Name == name && !f.Code.Captured[k].IsExternal)
					{
						cell = f.Cells[k];
						return true;
					}

				for (int k = 0; k < f.Code.Taken.Length; k++)
					if (f.Code.Taken[k].Name == name)
					{
						cell = new Cell { Value = f.Values[k] };
						return true;
					}
			}

			cell = null;
			return false;
		}

		void FollowClass(ClassCode old, FunctionCode oldTop, ClassCode c, FunctionCode top, Dictionary<string, Cell> variables, List<JsFunction> statics, HashSet<FunctionCode> done)
		{
			FunctionCode before = oldTop.Functions[old.Constructor], after = top.Functions[c.Constructor];
			done.Add(before);
			done.Add(after);

			foreach (int k in old.Functions)
				done.Add(oldTop.Functions[k]);

			foreach (int k in c.Functions)
				done.Add(top.Functions[k]);

			foreach (JsFunction f in before.Living.Now())
			{
				if (f.Code != before)
					continue;

				JsObject proto = ObjectOf(ref f.Slot(f.Shape.Find(NamePrototype)));
				// All that knows a variable around the class.
				var known = new List<JsFunction> { new JsFunction { Code = f.Code, Cells = f.Cells, Values = f.Values } };

				for (int k = 0; k < old.Names.Length; k++)
				{
					JsFunction g = MemberOf(old.Statics[k] ? f : proto, old.Names[k], old.Kinds[k]);

					if (g != null && g.Code == oldTop.Functions[old.Functions[k]])
						known.Add(new JsFunction { Code = g.Code, Cells = g.Cells, Values = g.Values });
				}

				JsFunction[] from = known.ToArray();
				variables["class " + c.Name] = new Cell { Value = Value.Of(f) }; // its name inside
				GoOnAs(f, after, variables, from);

				for (int k = 0; k < c.Names.Length; k++)
				{
					JsObject target = c.Statics[k] ? f : proto;
					FunctionCode code = top.Functions[c.Functions[k]];
					int was = MemberIn(old, c.Names[k], c.Kinds[k], c.Statics[k]);
					JsFunction g = MemberOf(target, c.Names[k], c.Kinds[k]);

					if (was >= 0 && g != null && g.Code == oldTop.Functions[old.Functions[was]])
						GoOnAs(g, code, variables, from);
					else if (was < 0 && GoOnAs(g = new JsFunction { Home = target }, code, variables, from))
						AddMethod(target, c.Names[k], g, c.Kinds[k], Flags.None);
				}

				for (int k = 0; k < old.Names.Length; k++)
				{
					JsObject target = old.Statics[k] ? f : proto;
					JsFunction g = MemberOf(target, old.Names[k], old.Kinds[k]);
					bool gone;

					if (!old.Names[k].IsPrivate && MemberIn(c, old.Names[k], old.Kinds[k], old.Statics[k]) < 0 && g != null && g.Code == oldTop.Functions[old.Functions[k]])
						DeleteKey(target, -1, old.Names[k], out gone);
				}

				if (c.Init >= 0)
				{
					var init = new JsFunction { Home = f, Name = "" };

					if (GoOnAs(init, top.Functions[c.Init], variables, from))
						statics.Add(init);
				}
			}

			// The functions in the constructor and in the methods.
			FollowInside(before, oldTop.Source, after, top.Source, variables);

			for (int k = 0; k < c.Names.Length; k++)
			{
				int was = MemberIn(old, c.Names[k], c.Kinds[k], c.Statics[k]);

				if (was >= 0)
					FollowInside(oldTop.Functions[old.Functions[was]], oldTop.Source, top.Functions[c.Functions[k]], top.Source, variables);
			}
		}

		void FollowInside(FunctionCode old, string oldSource, FunctionCode next, string source, Dictionary<string, Cell> top)
		{
			FollowAll(Inside(old, 0, int.MaxValue, new HashSet<FunctionCode>()), oldSource, Inside(next, 0, int.MaxValue, new HashSet<FunctionCode>()), source, top);
		}

		static int MemberIn(ClassCode c, Name name, MemberKind kind, bool isStatic)
		{
			for (int k = 0; k < c.Names.Length; k++)
				if (c.Names[k] == name && c.Kinds[k] == kind && c.Statics[k] == isStatic)
					return k;

			return -1;
		}

		// The function that is this method now, or null.
		JsFunction MemberOf(JsObject target, Name name, MemberKind kind)
		{
			int slot = target.Shape.Find(name);

			if (slot < 0)
				return null;

			if ((target.Shape.FlagsOf(slot) & Flags.Accessor) == 0)
				return kind == MemberKind.Method ? target.Slot(slot).Object as JsFunction : null;

			var pair = (Accessor)target.Slot(slot).Object;
			return kind == MemberKind.Getter ? pair.Getter : kind == MemberKind.Setter ? pair.Setter : null;
		}
	}
#endif
}
