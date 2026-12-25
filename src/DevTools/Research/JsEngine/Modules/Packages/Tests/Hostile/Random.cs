using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

static partial class Program
{
	static T Pick<T>(Random r, params T[] all) { return all[r.Next(all.Length)]; }

	// ---- packages ----

	static readonly string[] s_Packages = { "a", "b", "@c/d" }, s_Paths = { "./x.js", "./lib/y.js", "./lib/*.js", "./*", "./x", "./lib/", "../b/x.js", "./node_modules/b/x.js", "x.js", "/x.js", ".", "..", "", "./", "b", "#in", "#in/x", "node:fs", "./x.json", "./x.cjs", "./x.mjs", "./x.ts", "./lib/../x.js", "./%2e%2e/x.js", "./*/*", "*" },
		s_Keys = { ".", "./x", "./lib/*", "./*", "./lib/", "import", "require", "default", "node", "browser", "module-sync", "types", "#in", "#in/*", "0", "1", "__proto__", "constructor", "", "./x.js", "./lib/y*z" };

	static string Quoted(string s)
	{
		var b = new StringBuilder("\"");

		foreach (char c in s)
			b.Append(c == '"' || c == '\\' ? "\\" + c : c < ' ' ? "\\u" + ((int)c).ToString("x4") : c.ToString());

		return b.Append('"').ToString();
	}

	static string Target(Random r, int deep)
	{
		int kind = r.Next(12);

		if (deep > 4 || kind < 6)
			return Quoted(Pick(r, s_Paths));

		if (kind < 9)
			return "{" + string.Join(",", Enumerable.Range(0, r.Next(4)).Select(k => Quoted(Pick(r, s_Keys)) + ":" + Target(r, deep + 1))) + "}";

		return kind == 9 ? "[" + string.Join(",", Enumerable.Range(0, r.Next(4)).Select(k => Target(r, deep + 1))) + "]" : Pick(r, "null", "true", "5", "1e999", "\"\\ud800\"", "[]", "{}");
	}

	static string Config(Random r)
	{
		var parts = new List<string>();

		foreach (string key in new[] { "name", "main", "module", "type", "exports", "imports" })
			if (r.Next(key == "exports" || key == "imports" ? 2 : 4) == 0)
				parts.Add(Quoted(key) + ":" + (r.Next(8) == 0 ? Target(r, 0) : key == "name" ? Quoted(Pick(r, s_Packages)) : key == "type" ? Pick(r, "\"module\"", "\"commonjs\"", "\"x\"") : key == "main" || key == "module" ? Quoted(Pick(r, s_Paths))
					: "{" + string.Join(",", Enumerable.Range(0, r.Next(1, 5)).Select(k => Quoted(key == "imports" ? Pick(r, "#in", "#in/*", "#b", "x") : r.Next(4) == 0 ? Pick(r, s_Keys) : Pick(r, ".", "./x", "./lib/*", "./*")) + ":" + Target(r, 0))) + "}"));

		string s = "{" + string.Join(",", parts) + "}";
		return r.Next(6) == 0 ? Break(r, s) : s;
	}

	static readonly string[] s_Bits = { "{", "}", "[", "]", "\"", ":", ",", "*", "./", "..", "\\", "\0", "\ud800", "null", "<", ">", "</", "/>", "<>", "&", ";", "=", "'", "`", "${", "{...", "/*", "//", "\n", "<a", "</a>", "?", "=>", "(", ")", "as ", "<T,>", "<T extends ", "&amp;", "&#x", "//x", "return ", "async ", "yield ", ".b", ":b", "-b", "\u2028", "{/**/}", "@jsx h", "/** @jsxImportSource x */", "/** @jsxRuntime classic */" };

	static string Break(Random r, string text)
	{
		var s = new StringBuilder(text);

		for (int n = r.Next(1, 5); n > 0; n--)
		{
			int at = r.Next(s.Length + 1), length = Math.Min(s.Length - at, r.Next(3) == 0 ? r.Next(60) : r.Next(5));

			switch (r.Next(7))
			{
				case 0: s.Remove(at, length); break;
				case 1: s.Insert(at, s.ToString(at, length)); break;
				case 2: case 3: s.Insert(at, Pick(r, s_Bits)); break;
				case 4: if (at < s.Length) s[at] = (char)(r.Next(5) == 0 ? r.Next(65536) : r.Next(128)); break;
				case 5: string part = s.ToString(at, length); for (int k = r.Next(3) == 0 ? r.Next(3000) : r.Next(5); k > 0 && s.Length < 300000; k--) s.Insert(at, part); break;
				case 6: if (r.Next(4) == 0) s.Length = at; break;
			}
		}

		return s.ToString();
	}

	static string Specifier(Random r)
	{
		string s = Pick(r, s_Packages) + Pick(r, "", "", "/x", "/x.js", "/lib/y", "/lib/", "/lib/y.js", "/../b/x.js", "/package.json");
		return r.Next(4) != 0 ? s : r.Next(5) == 0 ? Pick(r, s_Bits) + s : Pick(r, s_Paths);
	}

	static string Code(Random r, bool isModule)
	{
		var s = new StringBuilder();

		for (int k = r.Next(3); k >= 0; k--)
			s.Append(isModule && r.Next(2) == 0 ? "import " + Pick(r, "x" + k, "* as x" + k, "{ default as x" + k + " }", "{ n as x" + k + " }", "") .TrimEnd() + " from " : isModule ? "const y" + k + " = await import(" : "const y" + k + " = require(").Append(Quoted(Specifier(r))).Append(s.ToString().EndsWith("from ") ? ";\n" : ");\n");

		string code = s.ToString().Replace("import  from", "import");
		var lines = code.Split('\n').Select(l => l.StartsWith("import ") ? l.Replace(");", ";") : l);
		return string.Join("\n", lines) + (isModule ? "export const n = 1; export default typeof n;" : Pick(r, "exports.n = 1;", "module.exports = require;", "module.exports = null;", "exports.__esModule = true; exports.default = 5;", "Object.defineProperty(module, 'exports', { get() { throw 1; } });", "module.exports = new Proxy({}, { ownKeys() { throw 2; }, has() { throw 3; } });", "exports.x = require(module.id);"));
	}

	static Dictionary<string, string> RandomPackages(Random r)
	{
		var files = new Dictionary<string, string>();

		foreach (string name in s_Packages)
			foreach (string root in new[] { "", "node_modules/a/" })
			{
				string folder = root + "node_modules/" + name + "/";

				if (r.Next(root == "" ? 8 : 2) == 0)
					continue;

				if (r.Next(6) != 0)
					files[folder + "package.json"] = Config(r);

				foreach (string file in new[] { "x.js", "index.js", "lib/y.js", "x.cjs", "x.mjs", "x.ts", "x.json", "lib/index.js", "x" })
					if (r.Next(2) == 0)
						files[folder + file] = r.Next(12) == 0 ? Break(r, Code(r, true)) : file.EndsWith("json") ? Config(r) : Code(r, file.EndsWith(".mjs") || file.EndsWith(".ts") || r.Next(2) == 0);
			}

		if (r.Next(3) == 0)
			files["package.json"] = Config(r);

		files["main.js"] = string.Join("\n", Enumerable.Range(0, 5).Select(k => "try { await import(" + Quoted(Specifier(r)) + "); } catch (e) { globalThis.seen = String(e); }")) + "\n" + (r.Next(3) == 0 ? "import z from " + Quoted(Specifier(r)) + ";" : "") + "export default 'end';";
		return files;
	}

	// ---- JSX ----

	static string Element(Random r, int deep)
	{
		string name = Pick(r, "a", "B", "a.b", r.Next(9) == 0 ? "a:b" : "a", "a-b", "", "_x", "über");
		var s = new StringBuilder("<" + name);

		if (r.Next(90) == 0 && name != "") s.Append("<T>");

		for (int k = r.Next(3); k > 0 && name != ""; k--)
			s.Append(Pick(r, " ", "\n", " /* c */ ")).Append(Pick(r, "b", "b-c", "x:y", "key", "children", "__proto__", "ref")).Append(Pick(r, "", "=''", "='a&quot;\n b'", "={1}", "={b}", "={b.c}", r.Next(12) == 0 ? "={...b}" : "={b}", r.Next(12) == 0 ? "={}" : "", "=" + (deep < 5 ? Element(r, deep + 1) : "'x'")));

		if (r.Next(5) == 0 && name != "") s.Append(" {...").Append(Pick(r, "b", "{ key: 1 }", "null", r.Next(12) == 0 ? "" : "b")).Append("}");
		if (r.Next(4) == 0 && name != "") return s.Append("/>").ToString();
		s.Append('>');

		for (int k = r.Next(4); k > 0; k--)
			s.Append(Pick(r, "text", " \n  two  \n lines ", "&nbsp;&#65;&#x41;&zz;", "{1}", "{}", "{/* c */}", "{...b}", "{b ? <a/> : null}", "{[1].map(x => <a key={x}/>)}", r.Next(12) == 0 ? "}" : "", "\u00a0", "'", "//no comment", deep < 5 ? Element(r, deep + 1) : "x"));

		return s.Append("</").Append(r.Next(60) == 0 ? "c" : name).Append('>').ToString();
	}

	static Dictionary<string, string> RandomJsx(Random r)
	{
		string ending = Pick(r, "jsx", "tsx"), text = "const a = { b: 'ab' }, B = 'B', b = [1], _x = 1, über = 2; const f = " + (r.Next(4) == 0 ? "function* () { yield " + Element(r, 0) + " };" : Pick(r, "x => ", ending == "tsx" ? "<T,>(x: T) => " : "x => ", ending == "tsx" ? "<T extends string>(x: T): any => " : "", "async () => ") + Element(r, 0) + Pick(r, ";", ending == "tsx" ? " as any;" : ";", " < 5;", ".type;")) + "\nexport default typeof (" + Element(r, 0) + ");";

		if (r.Next(5) == 0) text = Pick(r, "/** @jsx h */", "/** @jsxImportSource y */", "/** @jsxRuntime classic */ const React = null;", "/* @jsx */", "// @jsx h.x") + "\n" + text;
		if (r.Next(3) == 0) text = Break(r, text);

		return new Dictionary<string, string>
		{
			["main.js"] = "export { default } from './x." + ending + "';", ["x." + ending] = text, ["node_modules/react/jsx-runtime.js"] = "export const jsx = (t, p, k) => ({ t, p, k }), jsxs = jsx, Fragment = 'f';", ["node_modules/y/jsx-runtime.js"] = "exports.jsx = exports.jsxs = () => { throw 1; };"
		};
	}
}
