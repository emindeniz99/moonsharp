using System;
using System.Collections.Generic;

namespace JsEngine
{
	// A module of CommonJS, or a .json file. For who imports it: `default` is module.exports, and each of its properties is a name. Which names those are is known when it
	// has run, so a name that is not there is a mistake of who imports it just before that one runs.
	sealed class CommonJs : ModuleBody
	{
		public static readonly string[] Parameters = { "exports", "require", "module", "__filename", "__dirname" };

		readonly PackageLoader m_Loader;
		readonly string m_Path;
		string m_Json; // else null
		JsFunction m_Script; // gives the function
		JsError m_Refused;
		PlainObject m_Module; // null before it begins
		readonly Dictionary<string, Cell> m_Cells = new Dictionary<string, Cell>(); // for who has imported a name

		public CommonJs(PackageLoader loader, string path, string json, JsFunction script)
		{
			m_Loader = loader;
			m_Path = path;
			m_Json = json;
			m_Script = script;
		}

		// The mistake in the text, or null. It is said again when the module runs.
		public JsError Compile(Runtime r, string text)
		{
			try
			{
				m_Script = r.CodeOf(text, false, m_Path, null, Parameters);

				if (m_Script == null)
					m_Refused = r.ErrorFor(r.Error); // a limit
			}
			catch (JsError e)
			{
				m_Refused = e;
			}
			catch (NotSupportedException e)
			{
				m_Refused = new JsError(e.Message + " (" + m_Path + ")") { Text = "SyntaxError: " + e.Message, File = m_Path, ScriptStack = "" };
			}

			return m_Refused;
		}

		public override bool Run(Runtime r)
		{
			int c;

			if (m_Module != null)
				return true;

			if (m_Refused != null)
				return !r.IsStopped && r.FailRefused(m_Refused);

			if (!r.Reserve(8, out c))
				return false;

			if (m_Json != null && !r.ReadJson(m_Json, c))
			{
				if (!r.IsStopped)
					r.Fail("SyntaxError", m_Path + ": " + r.TextOf(r.Error).Replace("SyntaxError: ", ""));

				return false;
			}

			Value exports = m_Json != null ? r.Stack[c] : Value.Of(r.NewPlain());
			var module = r.NewPlain();
			r.Charge(600);
			m_Json = null;
			string folder = PackageFiles.FolderOf(m_Path);
			r.Define(module, r.NameOf("id", true), Flags.All, Value.Of(m_Path));
			r.Define(module, r.NameOf("path", true), Flags.All, Value.Of(folder));
			r.Define(module, r.NameOf("exports", true), Flags.All, exports);
			r.Define(module, r.NameOf("filename", true), Flags.All, Value.Of(m_Path));
			r.Define(module, r.NameOf("loaded", true), Flags.All, Value.Of(false));
			r.Define(module, r.NameOf("children", true), Flags.All, Value.Of(r.MakeArray(new Value[0], 0)));
			m_Module = module;

			if (m_Script != null)
			{
				if (!r.Call(m_Script, c, 0, c))
				{
					m_Module = null;
					return false;
				}

				var f = (JsFunction)r.Stack[c].Object;
				JsFunction require = m_Loader.RequireFor(m_Path);
				r.Define(module, r.NameOf("require", true), Flags.Writable | Flags.Configurable, Value.Of(require));
				r.Stack[c].Set(ref exports);
				r.Stack[c + 1].Set(ref exports);
				r.Stack[c + 2] = Value.Of(require);
				r.Stack[c + 3] = Value.Of(module);
				r.Stack[c + 4] = Value.Of(m_Path);
				r.Stack[c + 5] = Value.Of(folder);

				bool isDone = false;

				// Also after an exception of the host's functions it can begin again.
				try
				{
					isDone = r.Call(f, c, 5, c);
				}
				finally
				{
					if (!isDone)
						m_Module = null;
				}

				if (!isDone)
					return false;

				m_Script = null;
			}

			r.Define(module, r.NameOf("loaded", true), Flags.All, Value.Of(true));
			return true;
		}

		public Value Exports(Runtime r)
		{
			int c;
			Value module = Value.Of(m_Module);

			// A script can have made a getter of it.
			if (!r.Reserve(1, out c) || !r.Get(ref module, r.NameOf("exports", true), c))
				return Value.Undefined;

			return r.Stack[c];
		}

		// A property of module.exports. False: there is none. One whose getter throws is undefined, as in Node.js.
		static bool Read(Runtime r, Value exports, string name, out Value v)
		{
			bool found;
			int c;
			v = Value.Undefined;

			if (!exports.HasProperties || !r.HasKey(r.ObjectOf(ref exports), -1, r.NameOf(name, true), out found) || !found || !r.Reserve(1, out c))
				return false;

			if (r.Get(ref exports, r.NameOf(name, true), c))
				v = r.Stack[c];

			return !r.IsStopped;
		}

		static bool WasModule(Runtime r, Value exports)
		{
			Value v;
			return Read(r, exports, "__esModule", out v) && v.Truthy;
		}

		public override Cell Export(Runtime r, string name, string importer)
		{
			Value exports = Exports(r), v;
			bool isWhole = name == "module.exports" || name == "default" && (IsOfNode(importer) || !WasModule(r, exports));
			string key = isWhole ? "module.exports" : name;
			Cell cell;

			if (m_Cells.TryGetValue(key, out cell))
				return cell;

			if (isWhole)
				v = exports;
			else if (!Read(r, exports, name, out v))
			{
				if (name != "default")
					return null;

				v = exports;
			}

			r.Charge(80);
			return m_Cells[key] = new Cell { Value = v };
		}

		public override bool IsOfNode(string importer) { return m_Loader.IsOfNode(importer); }

		public override void AddNames(Runtime r, HashSet<string> names)
		{
			Value exports = Exports(r);
			names.Add("default");
			names.Add("module.exports");

			if (!exports.HasProperties)
				return;

			if (WasModule(r, exports))
				names.Add("__esModule");

			JsObject o = r.ObjectOf(ref exports);
			var keys = new Rows<Value>();

			if (!r.OwnKeysOf(o, keys, true, false))
				return;

			for (int k = 0; k < keys.Count; k++)
			{
				int at;
				Name name;
				Descriptor d;
				bool found;

				if (!r.KeyOf(ref keys.Items[k], true, out at, out name) || !r.FindOwn(o, at, name, out d, out found))
					return;

				if (found && (d.Flags & Flags.Enumerable) != 0)
					names.Add(r.TextOf(keys.Items[k]));
			}
		}

		public override string NameOf(object cell)
		{
			foreach (KeyValuePair<string, Cell> one in m_Cells)
				if (one.Value == cell)
					return one.Key;

			return null;
		}

		public override void Visit(MemoryMeter meter)
		{
			meter.Count(200);
			meter.Add(m_Script);
			meter.Add(m_Module);

			if (m_Json != null)
				meter.Add(m_Json);

			foreach (Cell cell in m_Cells.Values)
				meter.Add(cell);
		}
	}
}
