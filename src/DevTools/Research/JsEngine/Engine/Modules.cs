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

	sealed class Module
	{
		public string Name;
		public FunctionCode Code;
		public readonly List<string> Requests = new List<string>(); // as the source has them
		public Module[] Imported;
		public ModuleImport[] Cells;
		public readonly List<ModuleImport> Checks = new List<ModuleImport>();
		public readonly Dictionary<string, ModuleImport> Exports = new Dictionary<string, ModuleImport>();
		public readonly List<int> Stars = new List<int>(); // export * from
		public readonly Dictionary<string, Cell> Own = new Dictionary<string, Cell>();
		public JsFunction Function;
		public JsObject Namespace;
		public ModuleState State;
		public Value Error;
		public JsObject Promise; // while it waits for an await at its top

		public int Request(string specifier)
		{
			int k = Requests.IndexOf(specifier);

			if (k >= 0)
				return k;

			Requests.Add(specifier);
			return Requests.Count - 1;
		}
	}

	// What a host gives for a specifier.
	public sealed class ModuleSource
	{
		public string Name; // one name for one module: a path. import.meta.url, and what is given back as the referrer
		public string Text;
		public bool IsTypeScript;
	}

	sealed partial class Runtime
	{
		readonly Dictionary<string, Module> m_Modules = new Dictionary<string, Module>();

		// The host's: the module that `specifier` means in the module `referrer`, or null. Text is asked for only the first time that a Name comes.
		public Func<string, string, ModuleSource> ModuleLoader;

		// Loads a module with all that it imports and runs it. The promise of its namespace; call RunJobs after it. A module that is wrong is a rejection too.
		public JsObject ImportModule(string specifier, string referrer = "")
		{
			return (JsObject)CallFunction(new JsFunction { Name = "", Native = (r, at, n, to) => r.Import(specifier, referrer, to) }, Value.Undefined).Object;
		}

		public PromiseState StateOf(JsObject promise, out Value value)
		{
			var data = (PromiseData)promise.Data;
			value = data.Value;
			return data.State;
		}

		void VisitModules(MemoryMeter meter)
		{
			foreach (Module m in m_Modules.Values)
			{
				meter.Count(200);
				meter.Add(m.Function);
				meter.Add(m.Namespace);
				meter.Add(m.Promise);
				meter.Add(m.Error.Object);

				foreach (Cell cell in m.Own.Values)
					meter.Add(cell);
			}
		}

		// Stack[to] = the promise that import(specifier) is.
		bool Import(string specifier, string referrer, int to)
		{
			JsObject promise = NewPromise();
			Module m = null;
			bool ok = Load(specifier, referrer, out m) && Link(m);

			if (ok)
			{
				var order = new List<Module>();
				Order(m, order, new HashSet<Module>());
				ok = RunModules(order, 0, m, promise);
			}

			if (!ok)
			{
				if (m_Stopped)
					return false;

				RejectPromise(promise, Error);
			}

			return Return(to, Value.Of(promise));
		}

		bool Load(string specifier, string referrer, out Module m)
		{
			m = null;
			ModuleSource source = ModuleLoader != null ? ModuleLoader(specifier, referrer) : null;

			if (source == null)
				return Fail("Error", "Cannot find module '" + specifier + "'" + (referrer.Length > 0 ? " imported from " + referrer : ""));

			if (m_Modules.TryGetValue(source.Name, out m))
				return true;

			if (!Room(20L * source.Text.Length))
				return false;

			m = new Module { Name = source.Name };

			try
			{
				Compiler.CompileModule(this, m, source.Text, source.IsTypeScript);
			}
			catch (JsError e)
			{
				return FailRefused(e);
			}
			catch (NotSupportedException e)
			{
				return Fail("SyntaxError", e.Message + " (" + m.Name + ")");
			}

			m_Modules[m.Name] = m;
			m.Imported = new Module[m.Requests.Count];

			for (int k = 0; k < m.Imported.Length; k++)
				if (!Load(m.Requests[k], m.Name, out m.Imported[k]))
				{
					m_Modules.Remove(m.Name);
					return false;
				}

			return true;
		}

		// ---- linking ----

		bool Link(Module m)
		{
			if (m.State != ModuleState.New)
				return true;

			m.State = ModuleState.Linked;

			foreach (ModuleImport c in m.Cells)
				if (c.Own != null && !c.IsMeta)
					m.Own[c.Own] = new Cell { Value = c.StartsEmpty ? Value.Undefined : Value.Of(Tag.Hole, null) };

			foreach (Module i in m.Imported)
				if (!Link(i))
				{
					m.State = ModuleState.New;
					return false;
				}

			foreach (ModuleImport c in m.Checks)
			{
				Cell cell;

				if (!CellOf(m, c, out cell))
				{
					m.State = ModuleState.New;
					return false;
				}
			}

			return true;
		}

		// The cells of its function, after everything is linked: a cycle can need the variables of a module that comes later.
		bool MakeFunction(Module m)
		{
			var cells = new Cell[m.Cells.Length];

			for (int k = 0; k < cells.Length; k++)
			{
				ModuleImport c = m.Cells[k];

				if (c.IsMeta)
				{
					var meta = new PlainObject(NewRoot(null));
					AddProperty(meta, NameOf("url", true), Flags.All, Value.Of(m.Name));
					cells[k] = new Cell { Value = Value.Of(meta) };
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

			if (c.Name == null)
			{
				cell = new Cell { Value = Value.Of(NamespaceOf(from)) };
				return true;
			}

			bool twice = false;
			cell = Resolve(from, c.Name, new HashSet<Module>(), ref twice);
			return cell != null || FailRefused(Compiler.RefusedAt("The requested module '" + m.Requests[c.From] + "' " + (twice ? "contains conflicting star exports for name '" + c.Name + "'" : "does not provide an export named '" + c.Name + "'"), c.At, m.Code.Source, m.Name));
		}

		// The variable that a module exports as this, wherever it is from.
		Cell Resolve(Module m, string name, HashSet<Module> seen, ref bool twice)
		{
			ModuleImport e;

			if (!seen.Add(m))
				return null;

			if (m.Exports.TryGetValue(name, out e))
			{
				if (e.From < 0)
					return m.Own[e.Own];

				if (e.Name == null)
					return new Cell { Value = Value.Of(NamespaceOf(m.Imported[e.From])) };

				return Resolve(m.Imported[e.From], e.Name, e.Name == name ? seen : new HashSet<Module>(seen), ref twice);
			}

			if (name == "default")
				return null;

			Cell found = null;

			foreach (int star in m.Stars)
			{
				Cell one = Resolve(m.Imported[star], name, seen, ref twice);

				if (one != null && found != null && one != found)
				{
					twice = true;
					return null;
				}

				found = found ?? one;
			}

			return twice ? null : found;
		}

		void NamesOf(Module m, SortedSet<string> names, HashSet<Module> seen, bool withDefault)
		{
			if (!seen.Add(m))
				return;

			foreach (string name in m.Exports.Keys)
				if (withDefault || name != "default")
					names.Add(name);

			foreach (int star in m.Stars)
				NamesOf(m.Imported[star], names, seen, false);
		}

		// An object with a getter for each export, since the variables behind them change.
		JsObject NamespaceOf(Module m)
		{
			if (m.Namespace != null)
				return m.Namespace;

			var o = new PlainObject(NewRoot(null));
			m.Namespace = o;
			var names = new SortedSet<string>(StringComparer.Ordinal);
			NamesOf(m, names, new HashSet<Module>(), true);
			Value on = Value.Of(o), none = Value.Undefined;

			foreach (string name in names)
			{
				string text = name;
				Cell cell = null;
				Value getter = Value.Of(new JsFunction
				{
					Name = text, Native = (r, at, n, to) =>
					{
						bool twice = false;
						cell = cell ?? r.Resolve(m, text, new HashSet<Module>(), ref twice);

						if (cell == null)
							return r.Return(to, Value.Undefined);

						return cell.Value.IsHole ? r.Fail("ReferenceError", "Cannot access '" + text + "' before initialization") : r.Return(to, cell.Value);
					}
				});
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
		bool RunModules(List<Module> order, int k, Module m, JsObject promise)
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

					bool ok = MakeFunction(one) && Call(one.Function, to, 0, to);
					Value result = Stack[to];
					m_NativeTop = before;

					if (!ok)
					{
						one.State = ModuleState.Failed;
						one.Error = Error;
						return false;
					}

					if (one.Code.IsAsync)
						one.Promise = (JsObject)result.Object;
					else
						one.State = ModuleState.Done;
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
							one.State = ModuleState.Done;
							one.Promise = null;

							if (!r.RunModules(order, next, m, promise))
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
							one.State = ModuleState.Failed;
							one.Error = r.Argument(at, n, 0);
							one.Promise = null;
							r.RejectPromise(promise, one.Error);
							return r.Return(to, Value.Undefined);
						}
					},
				});
				return true;
			}

			FulfillPromise(promise, Value.Of(NamespaceOf(m)));
			return true;
		}
	}
}
