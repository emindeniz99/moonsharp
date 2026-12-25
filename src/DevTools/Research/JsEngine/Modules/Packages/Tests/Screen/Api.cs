using System;
using System.Collections.Generic;
using JsEngine;

// What C# sees of JSX and packages: screen api.
static class Api
{
	static readonly Dictionary<string, string> s_Runtime = new Dictionary<string, string>
	{
		["node_modules/react/jsx-runtime.js"] = "exports.jsx = (type, props) => type + JSON.stringify(props); exports.jsxs = exports.jsx;",
		["node_modules/p/package.json"] = "{ \"main\": \"p.js\" }", ["node_modules/p/p.js"] = "exports.n = (exports.n || 0) + 1; exports.where = [__filename, __dirname].join();",
	};

	static JsPackages PackagesOf(Dictionary<string, string> files) { return new JsPackages(files.ContainsKey, path => files[path]); }

	static Dictionary<string, string> With(params string[] files)
	{
		var all = new Dictionary<string, string>(s_Runtime);

		for (int k = 0; k < files.Length; k += 2)
			all[files[k]] = files[k + 1];

		return all;
	}

	static void Classic()
	{
		foreach (string wrong in new[] { "", "a b", "a..b", ".a", "a.", "1", null })
			Check.Throws<ArgumentException>(() => JsJsx.Classic(wrong));

		Check.Throws<ArgumentNullException>(() => JsJsx.From(""));
		using var engine = new Engine(new EngineOptions { Libraries = { JsJsx.Classic("h", "ALL") } });
		engine.Run("const h = (type, props, ...children) => type + JSON.stringify(props) + children, ALL = 'all'; const T = 'T';");
		Check.Same("b{\"x\":1}allnullhi,T", engine.Run("<b x={1}><>hi</>{T}</b>", "view.jsx").ToString());
		Check.Same("bnull5", engine.Run("const n: number = 5; <b>{n}</b>", "view.tsx").ToString());
		// The place of a mistake that a script makes in an element
		JsException e = Check.Throws<JsException>(() => engine.Run("const f = () =>\n  <b>\n    {null.x}\n  </b>;\nf();", "view.jsx"));
		Check.Same("view.jsx:3:11", e.FileName + ":" + e.Line + ":" + e.Column);
		e = Check.Throws<JsException>(() => engine.Run("<b/>", "view.js"));
		Check.Same("SyntaxError: Unexpected token '<'. JSX can stand only in files whose name ends in .jsx or .tsx", e.ErrorText);
	}

	static void WithoutTheLibrary()
	{
		using var engine = new Engine();
		Check.Same("SyntaxError: Unexpected token '<'. JSX needs JsJsx.Library in EngineOptions.Libraries", Check.Throws<JsException>(() => engine.Run("<b/>", "view.jsx")).ErrorText);
		Check.Same(3.0, engine.Run("const f = <T,>(a: T) => a; f(<number>3)", "generic.ts").AsNumber());
	}

	// The newer form needs an import, which a script cannot have.
	static void ScriptAndModule()
	{
		using var engine = new Engine(new EngineOptions { Libraries = { JsJsx.Library, PackagesOf(With("app.tsx", "export const view = <b>{1}</b>;")).Library } });
		Check.Same("SyntaxError: JSX that imports \"react/jsx-runtime\" needs a module: load the file with Import, or write /** @jsxRuntime classic */ at its start", Check.Throws<JsException>(() => engine.Run("<b/>", "view.jsx")).ErrorText);
		Check.Same("b{\"children\":1}", engine.Import("./app.tsx").Get("view").AsString());
	}

	static void NewCode()
	{
		var files = With("./app.tsx", "import { where } from 'p';\nexport const view = () => <b>{1}</b>;\nexport let count = 0; export const more = () => ++count;");
		using var engine = new Engine(new EngineOptions
		{
			HotReload = true, ModuleLoader = (name, from) => files.TryGetValue(name, out string code) ? new JsSource(name, code) : null, Libraries = { JsJsx.Library, PackagesOf(files).Library }
		});
		JsValue main = engine.Import("./app.tsx");
		main.Invoke("more");
		Check.Same("b{\"children\":1}", main.Invoke("view").AsString());
		files["./app.tsx"] = files["./app.tsx"].Replace("<b>{1}</b>", "<i a={where}/>");
		Check.That(engine.Reload("./app.tsx"), "changed");
		Check.Same("i{\"a\":\"node_modules/p/p.js,node_modules/p\"}", main.Invoke("view").AsString());
		Check.Same(2.0, main.Invoke("more").AsNumber());
	}

	static void WhoKeeps()
	{
		var files = With("a.mjs", "import { list } from 'keeps'; export { list }; export { default as all } from 'keeps';", "node_modules/keeps/index.js", "class Thing { }\nexports.list = [new Thing()]; exports.other = { thing: new Thing() };");
		using var engine = new Engine(new EngineOptions { Libraries = { PackagesOf(files).Library } });
		engine.RecordHeap();
		JsValue main = engine.Import("./a.mjs");
		JsValue thing = main.Get("all").Get("other").Get("thing");
		const string made = " = Thing, made at node_modules/keeps/index.js:2";
		Check.Same("node_modules/keeps/index.js: list[0]" + made, engine.WhoKeeps(main.Get("list").Get(0)));
		Check.Same("node_modules/keeps/index.js.exports.other.thing" + made, engine.WhoKeeps(thing));
		files["node_modules/keeps/more.js"] = "module.kept = require('.').other.thing; delete require('.').other;";
		engine.Import("keeps/more.js");
		Check.Same("node_modules/keeps/more.js.kept" + made, engine.WhoKeeps(thing));
	}

	// The host's own files come from its ModuleLoader, a .json file too, and packages after it.
	static void LoaderFirst()
	{
		var asked = new List<string>();
		using var engine = new Engine(new EngineOptions
		{
			ModuleLoader = (name, from) => { asked.Add(name); return name == "data.json" ? new JsSource("data.json", "{ \"a\": [1, 2] }") : name == "main" ? new JsSource("main", "import d from 'data.json'; import { n } from 'p'; export const x = d.a.length + n;") : null; },
			Libraries = { PackagesOf(With()).Library }
		});
		Check.Same(3.0, engine.Import("main").Get("x").AsNumber());
		Check.Same("main,data.json,p", string.Join(",", asked));
		Check.Same("production", engine.Run("process.env.NODE_ENV").AsString());
	}

	static void Limits()
	{
		var files = With("endless.js", "require('./loop');", "loop.js", "for (;;) ;", "large.js", "const a = []; for (;;) a.push(new Array(1000).fill(0));", "circle.js", "function f() { require('./circle'); f(); } f();", "large.json", "[" + new string('[', 100000));
		using var engine = new Engine(new EngineOptions { TimeLimitMs = 100, MemoryLimit = 20 * 1024 * 1024, Libraries = { PackagesOf(files).Library } });

		foreach (string file in new[] { "./endless.js", "./large.js", "./circle.js", "./large.json" })
			for (int round = 0; round < 2; round++)
				Check.Throws<JsException>(() => engine.Import(file));

		Check.Same(1.0, engine.Import("p").Get("n").AsNumber());

		// Text that is read counts for the memory.
		files["much.js"] = "exports.x = '" + new string('x', 30 * 1024 * 1024) + "';";
		Check.Throws<JsException>(() => engine.Import("./much.js"));
	}

	static void LoaderThatThrows()
	{
		var files = With("main.js", "require('late'); exports.x = 1;", "node_modules/late/index.js", "exports.x = 1;");
		bool isBroken = true;
		var packages = new JsPackages(files.ContainsKey, path => isBroken && path.Contains("late") ? throw new TimeoutException("disk") : files[path]);
		using var engine = new Engine(new EngineOptions { Libraries = { packages.Library } });
		Check.Throws<TimeoutException>(() => engine.Import("./main.js"));
		isBroken = false;
		Check.Same(1.0, engine.Import("./main.js").Get("x").AsNumber());
	}

#if !UNITY_5_3_OR_NEWER // a finished game has no Collect
	static void CollectAlone()
	{
		var files = With("./main.tsx", "import 'p'; export default <b/>;", "node_modules/p/other.js", "");
		JsPackages packages = PackagesOf(files);
		var mistakes = new List<string>();
		using var engine = new Engine(new EngineOptions { ModuleLoader = (name, from) => files.TryGetValue(name, out string code) ? new JsSource(name, code) : null, Libraries = { JsJsx.Library, packages.Library } });
		Check.Same("node_modules/p/p.js,node_modules/p/package.json,node_modules/react/jsx-runtime.js", string.Join(",", packages.Collect(engine, new[] { "./main.tsx" }, mistakes).Keys));
		Check.Same(0, mistakes.Count);
		packages.Collect(engine, new[] { "./none.js" }, mistakes);
		Check.Same("Cannot find module './none.js'", string.Join(",", mistakes));
	}

#endif

	public static int RunAll()
	{
		foreach (Action test in new Action[] { Classic, WithoutTheLibrary, ScriptAndModule, NewCode, WhoKeeps, LoaderFirst, Limits, LoaderThatThrows })
			Check.Run(test.Method.Name, test);

#if !UNITY_5_3_OR_NEWER
		Check.Run("CollectAlone", CollectAlone);
#endif

		Console.WriteLine("JSX and packages from C#: " + Check.Good + " good, " + Check.Bad + " bad");
		return Check.Bad == 0 ? 0 : 1;
	}
}
