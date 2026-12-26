using System;
using System.Collections.Generic;
using JsEngine.Parsing;

namespace JsEngine
{
	// The ModuleLoader of an engine with packages, and require().
	sealed class PackageLoader
	{
		public readonly PackageFiles Files;
		readonly Runtime m_Runtime;
		public readonly Func<string, string, ModuleSource> Host; // or null
		readonly Dictionary<JsObject, JsObject> m_ForRequire = new Dictionary<JsObject, JsObject>();
		string m_Direct; // the path that require() found: Load gives this file

		public PackageLoader(Runtime runtime, PackageFiles files, Func<string, string, ModuleSource> host)
		{
			m_Runtime = runtime;
			Files = files;
			Host = host;
		}

		// What files that were written for bundlers and Node ask for.
		public void AddGlobals(string nodeEnv)
		{
			Runtime r = m_Runtime;
			bool isThere;

			if (r.HasKey(r.Global, -1, r.NameOf("process", true), out isThere) && !isThere)
			{
				var process = r.NewPlain();
				var env = r.NewPlain();
				r.Define(env, r.NameOf("NODE_ENV", true), Flags.All, Value.Of(nodeEnv));
				r.Define(process, r.NameOf("env", true), Flags.All, Value.Of(env));
				r.Define(r.Global, r.NameOf("process", true), Flags.Writable | Flags.Configurable, Value.Of(process));
			}

			if (r.HasKey(r.Global, -1, r.NameOf("global", true), out isThere) && !isThere)
				r.Define(r.Global, r.NameOf("global", true), Flags.Writable | Flags.Configurable, Value.Of(r.Global));
		}

		public ModuleSource Load(string specifier, string importer)
		{
			if (m_Direct != null)
			{
				string direct = m_Direct;
				m_Direct = null;
				return SourceOf(direct);
			}

			bool isOurs = PackageFiles.IsInPackages(importer);
			ModuleSource source = isOurs || Host == null ? null : Host(specifier, importer);

			if (source != null)
			{
				if (source.Body == null && Ends(source.Name, ".json"))
					source.Body = new CommonJs(this, source.Name, source.Text, null);

				return source;
			}

			string path = Files.Find(specifier, importer, false), mistake = Files.Mistake;

			if (path != null)
				return SourceOf(path);

			// What a package wants from outside, such as react-native, the host can have.
			if (isOurs && Host != null && (source = Host(specifier, importer)) != null)
				return source;

			return mistake != null ? new ModuleSource { Name = specifier, Mistake = mistake } : null;
		}

		// ---- what kind of module a file is ----

		static bool Ends(string path, string ending) { return path.EndsWith(ending, StringComparison.OrdinalIgnoreCase); }

		public ModuleSource SourceOf(string path)
		{
			Module there;

			if (m_Runtime.FindModule(path, out there))
				return new ModuleSource { Name = path, Body = there.Body, Text = there.Body != null ? Files.Read(path) : null };

			var source = new ModuleSource { Name = path, IsTypeScript = Engine.IsTypeScript(path) };
			bool isJson = Ends(path, ".json");

			if (!isJson && !source.IsTypeScript && !Ends(path, ".js") && !Ends(path, ".mjs") && !Ends(path, ".cjs") && !Ends(path, ".jsx"))
			{
				source.Mistake = "Unknown file extension: " + path + " is no script";
				return source;
			}

			source.Text = Files.Read(path).TrimStart('\ufeff');

			if (isJson)
			{
				source.Body = new CommonJs(this, path, source.Text, null);
				return source;
			}

			if (!Ends(path, ".js") && !Ends(path, ".cjs") || !m_Runtime.MayCompile(source.Text))
				return source;

			string type = null;

			if (Ends(path, ".js"))
			{
				Package p = Files.Around(path);
				type = p != null ? p.Type : null;
			}

			if (type == "module")
				return source;

			var body = new CommonJs(this, path, null, null);
			JsError refused = body.Compile(m_Runtime, source.Text);

			// A file of which nobody says what it is: that of the two which it can be, or in which the mistake comes later. Some packages have files for bundlers beside a "type"
			// that says something else.
			if (refused != null && !m_Runtime.IsStopped && !Ends(path, ".cjs") && IsModule(source.Text, refused))
				return source;

			source.Body = body;
			return source;
		}

		bool IsModule(string text, JsError refused)
		{
			ParseError error;
			return Parser.Parse(text, new ParserOptions { Module = true, GoesOn = m_Runtime.CompilesOn }, out error) != null || error.Line > refused.Line || error.Line == refused.Line && error.Column > refused.Column;
		}

		// Whether `import x from "./commonjs.js"` in this file is module.exports in any case, as in Node.js, and not exports.default when __esModule says that the file was one of ES
		// before. Bundlers do the first in files that Node.js too takes for modules.
		public bool IsOfNode(string importer)
		{
			if (Ends(importer, ".mjs") || Ends(importer, ".mts"))
				return true;

			Package p = importer.Length > 0 ? Files.Around(importer) : null;
			return p != null && p.Type == "module";
		}

		// ---- require ----

		public JsFunction RequireFor(string importer)
		{
			Runtime r = m_Runtime;
			var require = new JsFunction { Name = "require", Length = 1, Native = (x, at, n, to) => Require(at, n, to, importer) };
			JsObject o = r.PropertiesOf(require);
			r.Method(o, "resolve", 1, (x, at, n, to) =>
			{
				string path = PathFor(at, n, importer);
				return path != null && x.Return(to, path);
			});
			r.Define(o, r.NameOf("cache", true), Flags.All, Value.Of(r.NewPlain()));
			r.Define(o, r.NameOf("main", true), Flags.All, Value.Undefined);
			return require;
		}

		// Null: r.Error.
		string PathFor(int at, int count, string importer)
		{
			Runtime r = m_Runtime;

			if (count == 0 || !r.Stack[at + 1].IsText)
			{
				r.FailType("The \"id\" argument must be of type string");
				return null;
			}

			string specifier = r.TextOf(r.Stack[at + 1]), path = Files.Find(specifier, importer, true);

			if (path != null)
				return path;

			r.Fail("Error", Files.Mistake ?? "Cannot find module '" + specifier + "' imported from " + importer);

			// Packages look at this when they can do without another one.
			if (!r.IsStopped)
				r.Define((JsObject)r.Error.Object, r.NameOf("code", true), Flags.All, Value.Of("MODULE_NOT_FOUND"));

			return null;
		}

		bool Require(int at, int count, int to, string importer)
		{
			Runtime r = m_Runtime;
			string path = PathFor(at, count, importer);
			Module m;

			if (path == null)
			{
				// As in Load.
				if (r.IsStopped || Host == null || count == 0 || !r.Stack[at + 1].IsText)
					return false;

				string specifier = r.TextOf(r.Stack[at + 1]);
				Value error = r.Error;
				ModuleSource other = Host(specifier, importer);

				if (other == null)
				{
					r.Error = error;
					return false;
				}

				return RequireModule(specifier, importer, to);
			}

			if (!r.FindModule(path, out m))
			{
				ModuleSource source = SourceOf(path);

				if (source.Mistake != null)
					return r.Fail("Error", source.Mistake);

				if (source.Body == null)
				{
					m_Direct = path;
					return RequireModule(path, "", to);
				}

				m = new Module { Name = path, Body = source.Body, Imported = new Module[0], Cells = new ModuleImport[0] };
				r.KeepModule(m, true);

				// One that fails can be asked for again.
				if (!source.Body.Run(r))
				{
					r.KeepModule(m, false);
					return false;
				}

				m.Finish();
			}

			var body = m.Body as CommonJs;

			if (body == null)
			{
				m_Direct = path;
				return RequireModule(path, "", to);
			}

			if (m.State == ModuleState.Failed)
			{
				r.Error = m.Error;
				return false;
			}

			// It can be linked and wait for its turn. In a circle it runs already, and there is what it has exported so far.
			if (!body.Run(r))
			{
				if (!r.IsStopped) // after a limit it can be asked for again
					m.Fail(r.Error);

				return false;
			}

			return r.Return(to, body.Exports(r));
		}

		// A module of ES: its exports, as Node.js gives them since version 22.
		bool RequireModule(string specifier, string importer, int to)
		{
			Runtime r = m_Runtime;
			JsObject promise = r.ImportModule(specifier, importer);
			Value value;
			PromiseState state = r.StateOf(promise, out value);
			m_Direct = null;

			if (r.IsStopped)
				return false;

			if (state == PromiseState.Pending)
				return r.Fail("Error", "require() cannot be used on a module that waits at its top: " + specifier + ". Use import() instead");

			if (state == PromiseState.Rejected)
			{
				r.SetHandled(Value.Of(promise), true);
				r.Error = value;
				return false;
			}

			return ForRequire((JsObject)value.Object, to);
		}

		// With a default export it gets __esModule, so that code which a compiler made of `import x from` finds it.
		bool ForRequire(JsObject names, int to)
		{
			Runtime r = m_Runtime;
			Value own = Value.Of(names);

			// What a module of ES says that it is for require().
			if (names.Shape.Find(r.NameOf("module.exports", true)) >= 0)
				return r.Get(ref own, r.NameOf("module.exports", true), to);

			if (names.Shape.Find(r.NameOf("default", true)) < 0 || names.Shape.Find(r.NameOf("__esModule", true)) >= 0)
				return r.Return(to, names);

			JsObject all;

			if (m_ForRequire.TryGetValue(names, out all))
				return r.Return(to, all);

			all = m_ForRequire[names] = r.NewPlain();
			bool isMarked = false;

			for (int k = 0; k < names.Shape.Count; k++)
			{
				Name name = names.Shape.KeyOf(k);

				if (!isMarked && (name.Text == null || string.CompareOrdinal(name.Text, "__esModule") > 0))
				{
					r.Define(all, r.NameOf("__esModule", true), Flags.Enumerable, Value.Of(true));
					isMarked = true;
				}

				r.Define(all, name, names.Shape.FlagsOf(k), names.Slot(k)); // the getters of the variables
			}

			return r.Return(to, all);
		}
	}
}
