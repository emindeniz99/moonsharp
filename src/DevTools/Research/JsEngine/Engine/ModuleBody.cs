#if JSENGINE_PACKAGES || !UNITY_5_3_OR_NEWER // a tick of a Unity game
using System;
using System.Collections.Generic;

namespace JsEngine
{
	// A module whose exports C# makes when its turn comes, such as one of CommonJS (Modules/Packages). What it exports is not known before.
	abstract class ModuleBody
	{
		public abstract bool Run(Runtime r); // false: r.Error
		public abstract Cell Export(Runtime r, string name, string importer); // null: there is none
		public abstract void AddNames(Runtime r, HashSet<string> names);
		public abstract bool IsOfNode(string importer); // for whom `default` is another one than for others, so they get a namespace object of their own
		public abstract void Visit(MemoryMeter meter);
		public abstract string NameOf(object cell); // of one of its cells: what it exports, or null
	}

	sealed partial class Module
	{
		public ModuleBody Body; // else null
		public JsObject NodeNamespace; // ModuleBody.IsOfNode
		public bool IsUnsure; // what it imports is looked for again before it runs: s_Later
		public bool HasBody { get { return Body != null; } }
	}

	sealed partial class ModuleSource
	{
		public ModuleBody Body; // in place of the text
		public string Mistake;  // why there is no such module; the other fields count for nothing
	}

	sealed partial class Runtime
	{
		static readonly Cell s_Later = new Cell { Value = Value.Of(Tag.Hole, null) }; // for what a ModuleBody may export: while modules are linked it did not run yet

		internal PlainObject NewPlain() { return new PlainObject(ObjectShape); }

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

		// False: it has a text, or m is the one that is there already.
		bool TakeBody(ModuleSource source, string type, List<string> added, ref Module m)
		{
			if (source.Body == null || type != null)
				return false;

			if (!FindModule(source.Name, out m))
			{
				m = new Module { Name = source.Name, Body = source.Body, Imported = new Module[0], Cells = new ModuleImport[0] };
				KeepModule(m, true);
				added.Add(m.Name);
			}

			return true;
		}

		static string MistakeOf(ModuleSource source) { return source.Mistake; }

		// A body reserves registers as a library function does, and import() is an instruction: they come after those of the script.
		bool RunBody(Module m)
		{
			int before = m_NativeTop;
			m_NativeTop = Top();

			try { return m.Body.Run(this); }
			finally { m_NativeTop = before; }
		}

		Cell ExportOfBody(Module m, string name, string importer)
		{
			if (m.State != ModuleState.Done)
				return s_Later;

			int before = m_NativeTop;
			m_NativeTop = Top();

			try { return m.Body.Export(this, name, importer); }
			finally { m_NativeTop = before; }
		}

		static bool IsOfNode(Module m, string importer) { return m.Body != null && m.Body.IsOfNode(importer); }
		static string NameInBody(Module m, object cell) { return m.Body != null ? m.Body.NameOf(cell) : null; }

		void AddNamesOfBody(Module m, HashSet<string> names, bool withDefault)
		{
			int before = m_NativeTop;
			m_NativeTop = Top();

			try { m.Body.AddNames(this, names); }
			finally { m_NativeTop = before; }

			if (!withDefault)
				names.Remove("default");
		}

		static void VisitBody(Module m, MemoryMeter meter)
		{
			meter.Add(m.NodeNamespace);

			if (m.Body != null)
				m.Body.Visit(meter);
		}

		// Whether what it exports, of its own or of others, is known only when it has run.
		static bool IsUnknown(Module m, HashSet<Module> seen = null)
		{
			if (m.Body != null)
				return m.State != ModuleState.Done;

			seen = seen ?? new HashSet<Module>();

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
	}
}
#else // left out: every module has a text, so nothing here is called but what says so
using System.Collections.Generic;

namespace JsEngine
{
	sealed partial class Module
	{
		public JsObject NodeNamespace { get { return null; } set { } }
		public bool IsUnsure { get { return false; } set { } }
		public bool HasBody { get { return false; } }
	}

	sealed partial class Runtime
	{
		static Cell s_Later { get { return null; } }
		static bool TakeBody(ModuleSource source, string type, List<string> added, ref Module m) { return false; }
		static string MistakeOf(ModuleSource source) { return null; }
		static bool RunBody(Module m) { return false; }
		static Cell ExportOfBody(Module m, string name, string importer) { return null; }
		static bool IsOfNode(Module m, string importer) { return false; }
		static string NameInBody(Module m, object cell) { return null; }
		static void AddNamesOfBody(Module m, HashSet<string> names, bool withDefault) { }
		static void VisitBody(Module m, MemoryMeter meter) { }
		static bool IsUnknown(Module m) { return false; }
	}
}
#endif
