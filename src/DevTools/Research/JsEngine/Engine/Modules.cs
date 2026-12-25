using System;
using System.Collections.Generic;

namespace JsEngine
{
	// Where a cell of a module comes from.
	sealed class ModuleImport
	{
		public int From = -1;     // which of Module.Requests, or -1: the module itself
		public string Name;       // what it exports; null: its namespace object
		public string Own;        // for the module itself: its variable
		public bool StartsEmpty;  // undefined and not an error before it is declared
		public bool IsMeta;       // import.meta
		public int At;            // where the source names it
	}

	enum ModuleState : byte { New, Linked, Running, Done, Failed }

	// A module whose exports C# makes when its turn comes, such as one of CommonJS (Modules/Packages). What it exports is not known before.
	abstract class ModuleBody
	{
		public abstract bool Run(Runtime r); // false: r.Error
		public abstract Cell Export(Runtime r, string name, string importer); // null: there is none
		public abstract void AddNames(Runtime r, HashSet<string> names);
		public abstract bool IsOfNode(string importer); // for whom `default` is another one than for others, so they get a namespace object of their own
		public abstract void Visit(MemoryMeter meter);
	}

	sealed class Module
	{
		public string Name;
		public ModuleBody Body; // else null
		public FunctionCode Code;
		public List<string> Requests = new List<string>(); // as the source has them
		public List<string> Types = new List<string>(); // of each: with { type: "json" }, or null
		public Module[] Imported;
		public ModuleImport[] Cells;
		public List<ModuleImport> Checks = new List<ModuleImport>();
		public Dictionary<string, ModuleImport> Exports = new Dictionary<string, ModuleImport>();
		public List<int> Stars = new List<int>(); // export * from
		public Dictionary<string, Cell> Own = new Dictionary<string, Cell>();
		public JsFunction Function;
		public JsObject Namespace, NodeNamespace; // the second: ModuleBody.IsOfNode
		public ModuleState State;
		public bool IsUnsure; // what it imports is looked for again before it runs: s_Later
		public Value Error;
		public JsObject Promise; // while it waits for an await at its top
		public HashSet<string> Unfinished; // after a new text of it failed (Reload.cs): what has to run again
		public Cell Meta;

		public void Take(Module next)
		{
			Code = next.Code;
			Requests = next.Requests;
			Types = next.Types;
			Imported = next.Imported;
			Cells = next.Cells;
			Checks = next.Checks;
			Exports = next.Exports;
			Stars = next.Stars;
			Own = next.Own;
		}

		// A new text that fails leaves the module as it is, with the functions that work.
		public void Fail(Value error)
		{
			State = Unfinished != null ? ModuleState.Done : ModuleState.Failed;
			Error = error;
			Promise = null;
		}

		public void Finish()
		{
			State = ModuleState.Done;
			Unfinished = null;
			Promise = null;
		}

		public int Request(string specifier, string type)
		{
			for (int k = 0; k < Requests.Count; k++)
				if (Requests[k] == specifier && Types[k] == type)
					return k;

			Requests.Add(specifier);
			Types.Add(type);
			return Requests.Count - 1;
		}
	}

	// The variables behind the names of a namespace object.
	sealed class NamespaceCells
	{
		public readonly Dictionary<Name, Cell> Cells = new Dictionary<Name, Cell>();
		public Cell Own; // with the object itself, for who exports it again
	}

	// What a host gives for a specifier.
	sealed class ModuleSource
	{
		public string Name; // one name for one module: a path. import.meta.url, and what is given back as the referrer
		public string Text;
		public bool IsTypeScript;
		public ModuleBody Body; // in place of the text
		public string Mistake;  // why there is no such module; the other fields count for nothing
	}

	sealed partial class Runtime
	{
		Dictionary<string, Module> m_Modules; // null until there is one
		bool m_IsLoading; // the host's loader runs
		const int MostModulesDeep = 400; // each that imports the next one nests C# calls, and the last one has to be compiled there

		// The host's: the module that `specifier` means in the module `referrer`, or null. Text is asked for only the first time that a Name comes.
		public Func<string, string, ModuleSource> ModuleLoader;

		// The reader of a .jsx or .tsx file, which JsJsx sets (Modules/Jsx). Null: such a file with JSX in it is a mistake.
		public Func<JsEngine.Parsing.JsxReader> Jsx;

		// Loads a module with all that it imports and runs it. The promise of its namespace; call RunJobs after it. A module that is wrong is a rejection too.
		public JsObject ImportModule(string specifier, string referrer = "")
		{
			return (JsObject)CallFunction(new JsFunction { Name = "", Native = (r, at, n, to) => r.Import(specifier, null, referrer, to) }, Value.Undefined).Object;
		}

		public PromiseState StateOf(JsObject promise, out Value value)
		{
			var data = (PromiseData)promise.Data;
			value = data.Value;
			return data.State;
		}

		void VisitModules(MemoryMeter meter)
		{
			if (m_Modules == null)
				return;

			foreach (Module m in m_Modules.Values)
			{
				meter.Count(200);
				meter.Add(m.Function);
				meter.Add(m.Namespace);
				meter.Add(m.NodeNamespace);
				meter.Add(m.Promise);
				meter.Add(m.Error.Object);

				if (m.Body != null)
					m.Body.Visit(meter);

				foreach (Cell cell in m.Own.Values)
					meter.Add(cell);
			}
		}

		// For the body of a module that loads others itself.
		public bool FindModule(string name, out Module m)
		{
			m = null;
			return m_Modules != null && m_Modules.TryGetValue(name, out m);
		}

		public void KeepModule(Module m, bool keep)
		{
			m_Modules = m_Modules ?? new Dictionary<string, Module>();

			if (keep)
				m_Modules[m.Name] = m;
			else
				m_Modules.Remove(m.Name);
		}

		// Stack[to] = the promise that import(specifier) is.
		public bool Import(string specifier, string type, string referrer, int to)
		{
			JsObject promise = NewPromise();
			Module m = null;
			var added = new List<string>();
			bool ok = false;

			try
			{
				ok = (!m_IsLoading || Fail("Error", "Cannot import '" + specifier + "' while the module loader runs: it gives the text of a module, and the engine imports the rest"))
					&& Load(specifier, type, referrer, added, 0, out m);
			}
			finally
			{
				// One that is there without all that it imports would be found by the next import. Nothing older knows these. An exception of the host's
				// loader comes by here too.
				if (!ok)
					foreach (string name in added)
						m_Modules.Remove(name);
			}

			ok = ok && Link(m);

			if (ok)
			{
				var order = new List<Module>();
				Order(m, order, new HashSet<Module>());
				ok = RunModules(order, 0, m, promise, referrer);
			}

			if (!ok)
			{
				if (m_Stopped)
					return false;

				RejectPromise(promise, Error);
			}

			return Return(to, promise);
		}

		// The type that import(x, options) asks for. What is wrong with the options is a rejection.
		bool TypeOf(ref Value options, out string type)
		{
			int own, before;
			type = null;

			if (options.IsUndefined)
				return true;

			if (!options.HasProperties)
				return FailType("The second argument of import() must be an object");

			if (!Hold(1, out own, out before))
				return false;

			bool ok = Get(ref options, NameOf("with", true), own) && TypeIn(Stack[own], own, out type);
			m_NativeTop = before;
			return ok;
		}

		bool TypeIn(Value attributes, int own, out string type)
		{
			type = null;

			if (attributes.IsUndefined)
				return true;

			if (!attributes.HasProperties)
				return FailType("The 'with' option must be an object");

			JsObject o = ObjectOf(ref attributes);
			var keys = new Rows<Value>();

			if (!OwnKeysOf(o, keys, true, false))
				return false;

			string wrong = null;

			for (int k = 0; k < keys.Count; k++)
			{
				int at;
				Name name;
				Descriptor d;
				bool exists = true;

				if (!KeyOf(ref keys.Items[k], true, out at, out name) || !FindOwn(o, at, name, out d, out exists))
					return false;

				if (!exists || (d.Flags & Flags.Enumerable) == 0)
					continue;

				if (!ReadElement(ref attributes, ref keys.Items[k], own))
					return false;

				if (!Stack[own].IsText)
					return FailType("Import attribute value must be a string");

				if ((string)keys.Items[k].Object == "type")
					type = Rope.TextOf(Stack[own].Object);
				else
					wrong = (string)keys.Items[k].Object;
			}

			return wrong == null || FailType("Import attribute '" + wrong + "' is not supported");
		}

		// added: the names of the modules that were not there before.
		bool Load(string specifier, string type, string referrer, List<string> added, int depth, out Module m)
		{
			m = null;

			if (depth > MostModulesDeep)
				return Fail("RangeError", "More than " + MostModulesDeep + " modules import one another in a row");

			if (type != null && type != "json" && type != "text")
				return FailType("Import attribute type '" + type + "' is not supported");

			ModuleSource source = null;

			if (ModuleLoader != null)
			{
				// What the loader does with the engine is inside of this call, and it must not see modules that are there without what they import.
				m_IsLoading = true;
				m_NativeDepth++;

				try { source = ModuleLoader(specifier, referrer); }
				finally
				{
					m_IsLoading = false;
					m_NativeDepth--;
				}
			}

			if (source == null)
				return Fail("Error", "Cannot find module '" + specifier + "'" + (referrer.Length > 0 ? " imported from " + referrer : ""));

			if (source.Mistake != null)
				return Fail("Error", source.Mistake);

			string key = type == null ? source.Name : source.Name + " as " + type;

			m_Modules = m_Modules ?? new Dictionary<string, Module>();

			if (m_Modules.TryGetValue(key, out m))
				return true;

			if (source.Body != null && type == null)
			{
				m = new Module { Name = source.Name, Body = source.Body, Imported = new Module[0], Cells = new ModuleImport[0] };
				m_Modules[m.Name] = m;
				added.Add(m.Name);
				return true;
			}

			if (!MayCompile(source.Text))
				return false;

			m = new Module { Name = source.Name };

			if (type != null)
			{
				int own, before;

				if (!Hold(6, out own, out before))
					return false;

				bool ok = true;

				if (type == "json")
					ok = ReadJson(source.Text, own);
				else
					Stack[own] = Value.Of(source.Text);

				m.Own["default"] = new Cell { Value = Stack[own] };
				m.Exports["default"] = new ModuleImport { Own = "default" };
				m.Imported = new Module[0];
				m.State = ModuleState.Done;
				m_NativeTop = before;

				if (ok)
				{
					m_Modules[key] = m;
					added.Add(key);
				}

				return ok;
			}

			try
			{
				Compiler.CompileModule(this, m, source.Text, source.IsTypeScript);
			}
			catch (JsError e)
			{
				return !m_Stopped && FailRefused(e); // a big integer in it can meet a limit
			}
			catch (NotSupportedException e)
			{
				return Fail("SyntaxError", e.Message + " (" + m.Name + ")");
			}

			m_Modules[m.Name] = m;
			added.Add(m.Name);
			m.Imported = new Module[m.Requests.Count];

			for (int k = 0; k < m.Imported.Length; k++)
				if (!Load(m.Requests[k], m.Types[k], m.Name, added, depth + 1, out m.Imported[k]))
					return false;

			return true;
		}

		// ---- linking ----

		bool Link(Module m)
		{
			var all = new List<Module>();
			MakeCells(m, all);
			bool ok = true;

			foreach (Module one in all)
				ok = ok && IsThere(one);

			if (!ok)
				foreach (Module one in all)
				{
					one.State = ModuleState.New;
					one.Namespace = null;
				}

			return ok;
		}

		bool IsThere(Module m)
		{
			Cell cell;
			bool isUnsure = false;

			foreach (ModuleImport c in m.Checks)
			{
				if (!CellOf(m, c, out cell))
					return false;

				isUnsure |= cell == s_Later;
			}

			foreach (ModuleImport c in m.Exports.Values)
				if (c.From >= 0)
				{
					if (!CellOf(m, c, out cell))
						return false;

					isUnsure |= cell == s_Later;
				}

			m.IsUnsure = isUnsure;
			return true;
		}

		// The variables of all new ones, before any name is looked for: in a cycle one can need a module that comes later.
		static void MakeCells(Module m, List<Module> all)
		{
			if (m.State != ModuleState.New)
				return;

			m.State = ModuleState.Linked;
			all.Add(m);

			foreach (ModuleImport c in m.Cells)
				if (c.Own != null && !c.IsMeta)
					m.Own[c.Own] = new Cell { Value = c.StartsEmpty ? Value.Undefined : Value.Of(Tag.Hole, null) };

			foreach (Module i in m.Imported)
				MakeCells(i, all);
		}

		// The cells of its function, after everything is linked: a cycle can need the variables of a module that comes later.
		bool MakeFunction(Module m)
		{
			var cells = new Cell[m.Cells.Length];

			if (m.IsUnsure && !IsThere(m))
				return false;

			for (int k = 0; k < cells.Length; k++)
			{
				ModuleImport c = m.Cells[k];

				if (c.IsMeta)
				{
					if (m.Meta == null)
					{
						var meta = new PlainObject(NewRoot(null));
						AddProperty(meta, NameOf("url", true), Flags.All, Value.Of(m.Name));
						m.Meta = new Cell { Value = Value.Of(meta) };
					}

					cells[k] = m.Meta;
				}
				else if (!CellOf(m, c, out cells[k]))
					return false;
			}

			Charge(JsFunction.Bytes + 40 * cells.Length);
			m.Function = new JsFunction { Code = m.Code, Cells = cells, Name = "" };
			return true;
		}

		bool CellOf(Module m, ModuleImport c, out Cell cell)
		{
			if (c.From < 0)
				return m.Own.TryGetValue(c.Own, out cell);

			Module from = m.Imported[c.From];

			if (c.Name == null && IsUnknown(from, new HashSet<Module>()))
			{
				cell = s_Later;
				return true;
			}

			if (c.Name == null)
			{
				cell = ((NamespaceCells)NamespaceOf(from, m.Name).Data).Own;
				return true;
			}

			bool twice = false;
			cell = Resolve(from, c.Name, new HashSet<string>(), ref twice, m.Name);
			return cell != null || FailRefused(Compiler.RefusedAt("The requested module '" + m.Requests[c.From] + "' " + (twice ? "contains conflicting star exports for name '" + c.Name + "'" : "does not provide an export named '" + c.Name + "'"), c.At, m.Code.Source, m.Name));
		}

		static readonly Cell s_Later = new Cell { Value = Value.Of(Tag.Hole, null) }; // for what a ModuleBody may export: while modules are linked it did not run yet

		// Whether what it exports, of its own or of others, is known only when it has run.
		static bool IsUnknown(Module m, HashSet<Module> seen)
		{
			if (m.Body != null)
				return m.State != ModuleState.Done;

			if (!seen.Add(m))
				return false;

			foreach (int star in m.Stars)
				if (IsUnknown(m.Imported[star], seen))
					return true;

			foreach (ModuleImport e in m.Exports.Values)
				if (e.From >= 0 && IsUnknown(m.Imported[e.From], seen))
					return true;

			return false;
		}

		// The variable that a module exports as this, wherever it is from. importer: the name of the module that asks.
		Cell Resolve(Module m, string name, HashSet<string> seen, ref bool twice, string importer)
		{
			ModuleImport e;

			if (!seen.Add(m.Name + "\n" + name))
				return null;

			if (m.Body != null)
				return m.State == ModuleState.Done ? m.Body.Export(this, name, importer) : s_Later;

			if (m.Exports.TryGetValue(name, out e))
			{
				if (e.From < 0)
					return m.Own[e.Own];

				if (e.Name == null)
					return ((NamespaceCells)NamespaceOf(m.Imported[e.From], m.Name).Data).Own;

				return Resolve(m.Imported[e.From], e.Name, seen, ref twice, m.Name);
			}

			if (name == "default")
				return null;

			Cell found = null;
			bool isLater = false;

			foreach (int star in m.Stars)
			{
				Cell one = Resolve(m.Imported[star], name, seen, ref twice, m.Name);

				if (one == s_Later)
				{
					isLater = true;
					continue;
				}

				if (one != null && found != null && one != found)
				{
					twice = true;
					return null;
				}

				found = found ?? one;
			}

			return twice ? null : found ?? (isLater ? s_Later : null);
		}

		void NamesOf(Module m, HashSet<string> names, HashSet<Module> seen, bool withDefault)
		{
			if (!seen.Add(m))
				return;

			if (m.Body != null)
				m.Body.AddNames(this, names);

			if (!withDefault && m.Body != null)
				names.Remove("default");

			foreach (string name in m.Exports.Keys)
				if (withDefault || name != "default")
					names.Add(name);

			foreach (int star in m.Stars)
				NamesOf(m.Imported[star], names, seen, false);
		}

		// An object with a getter for each export, since the variables behind them change.
		JsObject NamespaceOf(Module m, string importer = "")
		{
			bool isOfNode = m.Body != null && m.Body.IsOfNode(importer);

			if ((isOfNode ? m.NodeNamespace : m.Namespace) != null)
				return isOfNode ? m.NodeNamespace : m.Namespace;

			var o = new PlainObject(NewRoot(null));
			var data = new NamespaceCells { Own = new Cell { Value = Value.Of(o) } };

			if (isOfNode)
				m.NodeNamespace = o;
			else
				m.Namespace = o;

			o.Data = data;
			var all = new HashSet<string>();
			NamesOf(m, all, new HashSet<Module>(), true);
			var names = new List<string>(all);
			names.Sort(string.CompareOrdinal);
			Value on = Value.Of(o), none = Value.Undefined;

			foreach (string name in names)
			{
				string text = name;
				bool twice = false;
				Cell cell = Resolve(m, text, new HashSet<string>(), ref twice, importer);

				if (cell == null)
					continue; // two modules have it

				Value getter = Value.Of(new JsFunction
				{
					Name = text, Native = (r, at, n, to) => cell.Value.IsHole ? r.Fail("ReferenceError", "Cannot access '" + text + "' before initialization") : r.Return(to, cell.Value)
				});
				data.Cells[NameOf(text, true)] = cell;
				DefineAccessors(ref on, NameOf(text, true), ref getter, ref none, Flags.Enumerable);
			}

			Define(o, SymbolToStringTag, Flags.None, Value.Of("Module"));
			o.IsClosed = true;
			return o;
		}

		// ---- running ----

		// What a module imports comes before it.
		static void Order(Module m, List<Module> order, HashSet<Module> seen)
		{
			if (!seen.Add(m))
				return;

			foreach (Module i in m.Imported)
				Order(i, order, seen);

			order.Add(m);
		}

		// Runs the modules from k on, one after the other; one with an await at its top holds up those after it. Then promise gets the namespace of m.
		bool RunModules(List<Module> order, int k, Module m, JsObject promise, string importer)
		{
			for (; k < order.Count; k++)
			{
				Module one = order[k];

				if (one.State == ModuleState.Failed)
				{
					Error = one.Error;
					return false;
				}

				if (one.State == ModuleState.Linked)
				{
					int to, before;
					one.State = ModuleState.Running;

					if (!Hold(1, out to, out before))
						return false;

					bool ok = one.Body != null ? one.Body.Run(this) : MakeFunction(one) && Call(one.Function, to, 0, to);
					Value result = Stack[to];
					m_NativeTop = before;

					if (!ok)
					{
						one.Fail(Error);
						return false;
					}

					if (one.Code != null && one.Code.IsAsync)
						one.Promise = (JsObject)result.Object;
					else
						one.Finish();
				}

				if (one.State != ModuleState.Running || one.Promise == null)
					continue; // done, or in a cycle

				int next = k + 1;
				React((PromiseData)one.Promise.Data, new Reaction
				{
					OnFulfilled = new JsFunction
					{
						Name = "", Data = promise, Native = (r, at, n, to) =>
						{
							one.Finish();

							if (!r.RunModules(order, next, m, promise, importer))
							{
								if (r.m_Stopped)
									return false;

								r.RejectPromise(promise, r.Error);
							}

							return r.Return(to, Value.Undefined);
						}
					},
					OnRejected = new JsFunction
					{
						Name = "", Data = promise, Native = (r, at, n, to) =>
						{
							one.Fail(r.Argument(at, n, 0));
							r.RejectPromise(promise, one.Error);
							return r.Return(to, Value.Undefined);
						}
					},
				});
				return true;
			}

			FulfillPromise(promise, Value.Of(NamespaceOf(m, importer)));
			return true;
		}
	}
}
