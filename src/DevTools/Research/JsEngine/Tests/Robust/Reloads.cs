using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using JsEngine;

// A module that gets one text after the other while its functions and objects live. A second engine that begins with the newest text is the judge: functions, held ones too, and methods,
// of old objects too, must give the same as there. The values at the top depend on each other only, since what is computed by a function that changed does not run again.
sealed class Reloads
{
	readonly Random m_Random;
	readonly List<Part> m_Parts = new List<Part>();
	int m_Names;

	sealed class Part
	{
		public char Kind; // const, function, arrow function, generator, class, state
		public string Name, Text, Parent;
		public List<(string Name, string Text)> Members;
		public override string ToString() { return Members == null ? Text : "export class " + Name + (Parent != null ? " extends " + Parent : "") + " {\n" + string.Concat(Members.Select(m => "\t" + m.Text + "\n")) + "}"; }
	}

	public Reloads(int seed) { m_Random = new Random(seed); }

	T Pick<T>(params T[] all) { return all[m_Random.Next(all.Length)]; }

	// before: how many parts can be named, so that nothing calls itself.
	string Expression(int before, int depth, string own = "a")
	{
		string e() { return Expression(before, depth + 1, own); }
		Part p = before > 0 ? m_Parts[m_Random.Next(before)] : null;

		switch (depth > 3 ? m_Random.Next(3) : m_Random.Next(16))
		{
			case 0: return own;
			case 1: return m_Random.Next(9).ToString();
			case 2: return Pick("'t'", "'u'", "1.5", "null");
			case 3: return "(" + e() + Pick(" + ", " + ", " - ", " * ") + e() + ")";
			case 4: return "`${" + e() + "}:${" + e() + "}`";
			case 5: return "[1, 2].map(x => x + " + e() + ").join()";
			case 6: return "[3, 4].map(function (x, k) { return k + " + Expression(before, depth + 1, "x") + "; }).join()";
			case 7: return "(() => { let n = " + e() + "; const up = () => n += 1; up(); return n; })()";
			case 8: return "((x, y = " + e() + ") => x + y)(" + e() + ")";
			case 9: return "(" + own + " === 1 ? " + e() + " : " + e() + ")";
			case 10: return "(function g(n) { return n > 2 ? " + e() + " : g(n + 1); })(0)";
			case 12: return "'a//b'.replace(/\\/\\//, " + e() + ")";
			case 11: return "(() => { try { return null.x; } catch (e) { return " + e() + "; } })()";
			default:
				if (p == null || p.Kind == 's')
					return own;

				if (p.Kind == 'c')
					return p.Name;

				if (p.Kind == 'g')
					return "[..." + p.Name + "(" + e() + ")].join()";

				if (p.Kind != 'C')
					return p.Name + "(" + e() + ")";

				string member = p.Members[m_Random.Next(p.Members.Count)].Name;
				return member[0] == 'm' ? "new " + p.Name + "(" + e() + ")." + member + "(" + e() + ")" : member[0] == 's' ? p.Name + "." + member + "(" + e() + ")" : member[0] == 'g' ? "new " + p.Name + "(1)." + member : p.Name + ".name";
		}
	}

	(string, string) Member(int before, string name = null)
	{
		name = name ?? Pick("m", "m", "m", "s", "g") + m_Names++;
		string value() { return Pick(Expression(before, 1), Expression(before, 1, "this.v"), "this.v + " + Expression(before, 1), "this.#p + " + Expression(before, 1)); }

		switch (name[0])
		{
			case 'm': return (name, name + "(a) { " + Pick("", "const b = () => this.v; ", "/* a */ ") + "return " + value() + Pick("", "", " + this.other(a)") + "; }");
			case 's': return (name, "static " + name + "(a) { return " + Expression(before, 1) + "; }");
			default: return (name, "get " + name + "() { return " + Expression(before, 1, "this.v") + "; }");
		}
	}

	Part Make(int before, Part old = null)
	{
		var p = new Part { Kind = old?.Kind ?? Pick('c', 'c', 'f', 'f', 'a', 'a', 'g', 'C', 'C', 's') };
		p.Name = old?.Name ?? p.Kind + (m_Names++).ToString();

		switch (p.Kind)
		{
			case 'c':
				Part other = m_Parts.Take(before).LastOrDefault(x => x.Kind == 'c');
				p.Text = "export const " + p.Name + " = " + m_Random.Next(100) + (other != null && m_Random.Next(2) == 0 ? " + " + other.Name : "") + Pick("", "", " + (/[/]\\/\\//.test('///') ? " + m_Random.Next(9) + " : 0)", " + +`${`// ${" + m_Random.Next(9) + "}`.slice(3)}`", " / 1 / " + m_Random.Next(1, 9)) + ";";
				break;
			case 'f': p.Text = "export function " + p.Name + "(a) { " + Pick("", "function inner(a) { return " + Expression(before, 1) + "; } a = inner(a); ") + "return " + Expression(before, 0) + "; }"; break;
			case 'a': p.Text = "export const " + p.Name + " = " + Pick("a", "(a)") + " => " + Expression(before, 0) + ";"; break;
			case 'g': p.Text = "export function* " + p.Name + "(a) { yield " + Expression(before, 1) + "; yield " + Expression(before, 1) + "; }"; break;
			case 's': p.Text = "let " + p.Name + " = 0; export const up" + p.Name + " = () => ++" + p.Name + ";"; break;
			default:
				p.Parent = m_Parts.Take(before).Where(x => x.Kind == 'C').Select(x => x.Name).LastOrDefault(x => m_Random.Next(2) == 0);
				p.Members = new List<(string, string)> { ("constructor", "#p = 5; constructor(v) { " + (p.Parent != null ? "super(v); " : "") + "this.v = v; }"), ("other", "other(a) { return this.#p + '" + p.Name + "'; }") };

				for (int k = m_Random.Next(1, 5); k > 0; k--)
					p.Members.Add(Member(before));

				break;
		}

		return p;
	}

	// One or more changes such as somebody makes: a body, a value, something more or less, another order of the methods, a comment.
	void Change()
	{
		if (m_Parts.Count == 0)
			m_Parts.Add(Make(0));

		int at = m_Random.Next(m_Parts.Count);
		Part p = m_Parts[at];

		switch (m_Random.Next(7))
		{
			case 0:
				m_Parts.Insert(at, Make(at));
				break;
			case 1:
				if (!m_Parts.Exists(x => x != p && x.ToString().Contains(p.Name)))
					m_Parts.RemoveAt(at);

				break;
			case 2: case 3:
				if (p.Members == null)
				{
					if (p.Kind != 's')
						p.Text = Make(at, p).Text;
				}
				else
				{
					int k = m_Random.Next(2, p.Members.Count + 1);

					if (k == p.Members.Count || m_Random.Next(3) == 0)
						p.Members.Insert(k, Member(at));
					else
						p.Members[k] = Member(at, p.Members[k].Name);
				}

				break;
			case 4:
				if (p.Members != null)
				{
					int k = m_Random.Next(2, p.Members.Count);
					(string Name, string Text) one = p.Members[k];
					p.Members.RemoveAt(k);

					if (p.Members.Count > 2 && !m_Parts.Exists(x => x.ToString().Contains("." + one.Name)) && m_Random.Next(2) == 0)
						break;

					p.Members.Insert(m_Random.Next(2, p.Members.Count + 1), one);
				}

				break;
			case 5: if (p.Members == null) p.Text = "// " + m_Names++ + "\n" + p.Text; break;
			default: if (p.Members == null && p.Kind != 's') p.Text = p.Text.Replace(" + ", "  + "); break;
		}
	}

	string Text() { return string.Concat(m_Parts.Select(p => p + "\n")); }

	static Engine Start(Func<string> text)
	{
		return new Engine(new EngineOptions { HotReload = true, TimeLimitMs = 1000, ModuleLoader = (name, from) => new JsSource(name, text()) });
	}

	static string Try(Func<JsValue> f)
	{
		try { return f().ToString(); }
		catch (JsException e) when (e.InnerException == null) { return e.ErrorText; }
	}

	public string Run()
	{
		for (int k = m_Random.Next(3, 9); k > 0; k--)
			m_Parts.Add(Make(m_Parts.Count));

		string text = Text();
		var log = new StringBuilder(text);
		using Engine engine = Start(() => text);
		JsValue module = engine.Import("m");
		var held = new Dictionary<string, JsValue>();
		var objects = new List<(string Name, JsValue Object)>();
		var counts = new Dictionary<string, int>();

		for (int round = 0; round < 6; round++)
		{
			foreach (Part p in m_Parts)
			{
				string name = p.Kind == 's' ? "up" + p.Name : p.Name;

				if (p.Kind != 'c' && !held.ContainsKey(name))
					held[name] = module.Get(name);

				if (p.Kind == 'C')
					objects.Add((p.Name, engine.Run("(C, v) => new C(v)").Call(module.Get(p.Name), 1)));
			}

			string before = text;

			for (int k = m_Random.Next(4); k >= 0; k--)
				Change();

			if (m_Random.Next(4) == 0) // a text that is wrong changes nothing
			{
				text = Text() + Pick("(", "import { no } from 'n'", "let q = 1; let q = 2;", "class A { #a; #a; }");

				try
				{
					engine.Reload("m");
					throw new Exception("taken\n" + text);
				}
				catch (JsException) { }

				text = before;

				if (engine.Reload("m"))
					throw new Exception("a wrong text changed something\n" + log);
			}

			text = Text();
			log.Append("\n---- then\n").Append(text);

			if (engine.Reload("m") != (text != before))
				throw new Exception("Reload says the opposite\n" + log);

			using Engine fresh = Start(() => text);
			JsValue wanted = fresh.Import("m");
			module = engine.Import("m");

			foreach (Part p in m_Parts)
			{
				void Same(string what, Func<JsValue> is_, Func<JsValue> should)
				{
					string a = Try(is_), b = Try(should);

					if (a != b)
						throw new Exception(what + " gives " + a + " and not " + b + "\n" + log);
				}

				if (p.Kind == 'c')
					Same(p.Name, () => module.Get(p.Name), () => wanted.Get(p.Name));
				else if (p.Kind == 's')
				{
					counts[p.Name] = counts.TryGetValue(p.Name, out int n) ? n + 1 : 1; // the value stays
					Same("up" + p.Name, () => module.Get("up" + p.Name).Call(), () => counts[p.Name]);
				}
				else if (p.Kind != 'C')
				{
					string call = p.Kind == 'g' ? "(f, a) => [...f(a)].join()" : "(f, a) => f(a)";

					foreach (JsValue argument in new JsValue[] { 1, "s" })
					{
						Same(p.Name, () => engine.Run(call).Call(module.Get(p.Name), argument), () => fresh.Run(call).Call(wanted.Get(p.Name), argument));

						if (held.ContainsKey(p.Name))
							Same("held " + p.Name, () => engine.Run(call).Call(held[p.Name], argument), () => fresh.Run(call).Call(wanted.Get(p.Name), argument));
					}
				}
				else
				{
					const string All = "(o, C) => { const seen = []; for (let p = o; p !== Object.prototype; p = Object.getPrototypeOf(p)) for (const k of Object.getOwnPropertyNames(p).sort()) if (/^[mg]\\d|^other/.test(k)) { let v; try { v = o[k]; if (typeof v === 'function') v = v.call(o, 2); } catch (e) { v = String(e); } seen.push(k + '=' + v); } for (const k of Object.getOwnPropertyNames(C).sort()) if (/^s\\d/.test(k)) seen.push(k + '=' + C[k](1)); return seen.join('\\n'); }";

					foreach ((string name, JsValue o) in objects.Where(x => x.Name == p.Name).Prepend((p.Name, engine.Run("(C, v) => new C(v)").Call(module.Get(p.Name), 1))))
						Same("an object of " + name, () => engine.Run(All).Call(o, module.Get(name)), () => fresh.Run("(C, all) => all(new C(1), C)").Call(wanted.Get(name), fresh.Run(All)));
				}
			}

			foreach (string gone in held.Keys.Where(x => !m_Parts.Exists(p => p.Name == x || "up" + p.Name == x)).ToList())
			{
				held.Remove(gone);
				counts.Remove(gone.Replace("up", ""));
			}

			objects.RemoveAll(o => !m_Parts.Exists(p => p.Name == o.Name));
		}

		return "ended";
	}
}
