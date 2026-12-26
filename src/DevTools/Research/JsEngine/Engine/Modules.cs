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

	sealed partial class Module
	{
		public string Name;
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
		public Generator Start; // the call that has made the functions, until it goes on
		public JsObject Namespace;
		public ModuleState State;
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
			Start = null;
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
	sealed partial class ModuleSource
	{
		public string Name; // one name for one module: a path. import.meta.url, and what is given back as the referrer
		public string Text;
		public byte[] Bytes; // compiled code in place of the text, and what reads it
		public BytecodeLoader Loader;
		public bool IsTypeScript;
#if JSENGINE_PACKAGE
		public Action<FunctionCode> Compiled; // sees the code of a package before it runs
		public string Wrong; // or why the module cannot come, for the script
#endif
	}

	sealed partial class Runtime
	{
		Dictionary<string, Module> m_Modules; // null until there is one
		bool m_IsLoading; // the host's loader runs
		const int MostModulesDeep = 400; // each that imports the next one nests C# calls, and the last one has to be compiled there

		// The host's: the module that `specifier` means in the module `referrer`, or null. Text is asked for only the first time that a Name comes.
		public Func<string, string, ModuleSource> ModuleLoader;
#if JSENGINE_PACKAGE

		// Of packages that the game downloads: Stack[to] = the promise of an import that waits, or false if this is none.
		public Func<string, int, bool> ImportLater;
		public object GameParts; // PartsOfEngine, if it has some
#endif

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
				meter.Add(m.Start);
				meter.Add(m.Namespace);
				meter.Add(m.Promise);
				meter.Add(m.Error.Object);
				VisitBody(m, meter);

				foreach (Cell cell in m.Own.Values)
					meter.Add(cell);
			}
		}

		// What the host's loader has for a specifier, or null.
		public ModuleSource AskLoader(string specifier, string referrer)
		{
			if (ModuleLoader == null)
				return null;

			// What the loader does with the engine is inside of this call, and it must not see modules that are there without what they import.
			bool before = m_IsLoading;
			int top = m_NativeTop;
			m_IsLoading = true;
			m_NativeDepth++;
			m_NativeTop = Top(); // import() is an instruction and no library function: what the loader reserves comes after the registers of the script

			try { return ModuleLoader(specifier, referrer); }
			finally
			{
				m_NativeTop = top;
				m_IsLoading = before;
				m_NativeDepth--;
			}
		}

		// Stack[to] = the promise that import(specifier) is. later: the module runs after the script that asks for it, as import() has it.
		public bool Import(string specifier, string type, string referrer, int to, bool later = false)
		{
#if JSENGINE_PACKAGE
			if (ImportLater != null && ImportLater(specifier, to))
				return !m_Stopped;

#endif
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

				if (later)
				{
					JsObject now = NewPromise();
					FulfillPromise(now, Value.Undefined);
					React((PromiseData)now.Data, new Reaction { OnFulfilled = GoOn(order, 0, m, promise, referrer) });
				}
				else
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

			ModuleSource source = AskLoader(specifier, referrer);

			if (m_Stopped)
				return false; // a limit that came while the loader looked

#if JSENGINE_PACKAGE
			if (source != null && source.Wrong != null)
				return Fail("Error", source.Wrong);

#endif
			if (source == null)
				return Fail("Error", "Cannot find module '" + specifier + "'" + (referrer.Length > 0 ? " imported from " + referrer : ""));

			if (MistakeOf(source) != null)
				return Fail("Error", MistakeOf(source));

			if (TakeBody(source, type, added, ref m))
				return true;

			string key = type == null ? source.Name : source.Name + " as " + type;

			m_Modules = m_Modules ?? new Dictionary<string, Module>();

			if (m_Modules.TryGetValue(key, out m))
				return true;

			m = new Module { Name = source.Name };

			if (type != null)
			{
				int own, before;

				if (source.Text == null)
					return FailType(source.Name + " is bytecode and no text");

				if (!MayCompile(source.Text) || !Hold(6, out own, out before))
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

			JsError refused = null;
			string text = source.Text, name;
			bool isTypeScript = source.IsTypeScript;
			System.Action<FunctionCode> compiled = null;

			if (text == null && source.Loader(this, source.Bytes, source.Name, m, out text, out isTypeScript, out name) == null && (text == null || !MayCompile(text)))
				return false;

			try
			{
#if JSENGINE_PACKAGE
				compiled = source.Compiled;
				IsPackage = compiled != null;
#endif
				if (source.Text != null)
				{
					if (CodeOf(text, isTypeScript, m.Name, m, null, compiled, out refused) == null && refused == null)
						return false;
				}
				else if (text != null)
					refused = Compiler.TryCompileModule(this, m, text, isTypeScript);

				if (compiled != null && refused == null)
					compiled(m.Code);
			}
			catch (JsError e)
			{
				refused = e;
			}
			catch (NotSupportedException e)
			{
				return Fail("SyntaxError", e.Message + " (" + m.Name + ")");
			}
#if JSENGINE_PACKAGE
			finally
			{
				IsPackage = false;
			}
#endif

			if (refused != null)
				return !m_Stopped && FailRefused(refused); // a big integer in it can meet a limit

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

			// What a module of another kind exports is known when it has run, so who imports from it begins after that.
			foreach (Module one in all)
				ok = ok && (one.HasBody || one.IsUnsure || Start(one));

			if (!ok)
				foreach (Module one in all)
				{
					one.State = ModuleState.New;
					one.Namespace = null;
					one.Start = null;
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

			// A namespace has names from there too, and what the JSX reader imports is in no list.
			foreach (Module one in m.Imported)
				isUnsure = isUnsure || IsUnknown(one);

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

		// Makes the functions of a module.
		bool Start(Module m)
		{
			int to, before;

			if (!Hold(1, out to, out before))
				return false;

			bool ok = MakeFunction(m) && Call(m.Function, to, 0, to);
			m.Start = ok ? (Generator)Stack[to].Object : null;
			m_NativeTop = before;
			return ok;
		}

		bool RunText(Module m, int to)
		{
			bool done;

			if (m.Start == null && !Start(m))
				return false;

			Generator start = m.Start;
			m.Start = null;
			return Resume(start, ResumeMode.Next, Value.Undefined, to, out done);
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

#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD
				// Reload gives these cells to functions that live, before a new import of CommonJS has run. When it has, this is called again.
				if (cells[k] == s_Later)
					cells[k] = new Cell { Value = s_Later.Value };
				else if (m.Function != null && m.Function.Code == m.Code && m.Function.Cells[k] != cells[k])
					m.Function.Cells[k].Value = cells[k].Value;
#endif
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

			if (c.Name == null && IsUnknown(from))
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

			if (cell != null)
				return true;

			var error = new Parsing.ParseError { Message = "The requested module '" + m.Requests[c.From] + "' " + (twice ? "contains conflicting star exports for name '" + c.Name + "'" : "does not provide an export named '" + c.Name + "'"), Offset = c.At };
			Places.LineOf(m.Code, c.At, out error.Line, out error.Column);
			return FailRefused(Compiler.Refused(error, m.Name));
		}

		// The variable that a module exports as this, wherever it is from. importer: the name of the module that asks.
		Cell Resolve(Module m, string name, HashSet<string> seen, ref bool twice, string importer)
		{
			ModuleImport e;

			if (!seen.Add(m.Name + "\n" + name))
				return null;

			if (m.HasBody)
				return ExportOfBody(m, name, importer);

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

			if (m.HasBody)
				AddNamesOfBody(m, names, withDefault);

			foreach (string name in m.Exports.Keys)
				if (withDefault || name != "default")
					names.Add(name);

			foreach (int star in m.Stars)
				NamesOf(m.Imported[star], names, seen, false);
		}

		// An object with a getter for each export, since the variables behind them change.
		JsObject NamespaceOf(Module m, string importer = "")
		{
			bool isOfNode = IsOfNode(m, importer);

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

		// Whether the module of a namespace object has come to where a name gets its value. Who asks for more than the name gets an error before.
		bool IsThere(NamespaceCells all, Name name)
		{
			Cell cell;
			return name == null || !all.Cells.TryGetValue(name, out cell) || !cell.Value.IsHole || Fail("ReferenceError", "Cannot access '" + name + "' before initialization");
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

		// The function that runs the modules from k on, after one that is done.
		static JsFunction GoOn(List<Module> order, int k, Module m, JsObject promise, string importer, Module one = null)
		{
			return new JsFunction
			{
				Name = "", Data = promise, Native = (r, at, n, to) =>
				{
					if (one != null)
						one.Finish();

					if (!r.RunModules(order, k, m, promise, importer))
					{
						if (r.m_Stopped)
							return false;

						r.RejectPromise(promise, r.Error);
					}

					return r.Return(to, Value.Undefined);
				}
			};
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

					if (!Hold(1, out to, out before))
						return false;

					one.State = ModuleState.Running;

					bool ok = false, isBack = false;

					try
					{
						ok = one.HasBody ? RunBody(one) : RunText(one, to);
						isBack = true;
					}
					finally
					{
						if (!isBack)
							one.State = ModuleState.Linked; // an exception of the host, such as of its loader in an import() or a require(): the next import runs it again
					}

					Value result = Stack[to];
					m_NativeTop = before;

					if (!ok)
					{
						if (m_Stopped)
							one.State = ModuleState.Linked; // the same after a limit, which may not come the next time
						else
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
					OnFulfilled = GoOn(order, next, m, promise, importer, one),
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
