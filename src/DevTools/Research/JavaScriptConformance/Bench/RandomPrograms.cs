using System.Text;
using System.Text.RegularExpressions;

namespace JavaScriptConformance;

/// <summary>
/// Random programs for two engines. Each program is a list of independent pieces, and each piece prints one line, so one difference does not hide the next.
/// Left out because the standard leaves them open: messages of errors, Math.sin and the like, the clock, chance, locales, the text of functions.
/// </summary>
sealed class RandomPrograms
{
	readonly Random m_Random;
	int m_Name;
	int m_Depth;

	public RandomPrograms(int seed) { m_Random = new Random(seed); }

	/// <summary>Prints a value with all that a script can see of it, a few levels deep.</summary>
	public const string Prelude = """
		var __n, __text = Function.prototype.toString;
		Function.prototype.toString = function () { return "function"; }; // open for built-in ones
		Error.prototype.toString = function () { return this.name; }; // so are messages
		Object.defineProperty(globalThis, Symbol.toStringTag, { value: "global", configurable: true }); // open too
		function __show(v, d) {
			d = d || 0;
			if (++__n > 300) return "~";
			switch (typeof v) {
				case "number": return Object.is(v, -0) ? "-0" : String(v);
				case "string": return JSON.stringify(v.length > 300 ? v.slice(0, 300) + "~" + v.length : v);
				case "bigint": return v + "n";
				case "symbol": return "symbol " + JSON.stringify(v.description);
				case "function": return "function " + JSON.stringify(v.name) + "/" + v.length;
				case "object": break;
				default: return String(v);
			}
			if (v === null) return "null";
			if (v === globalThis) return "global";
			if (d > 3) return "...";
			var r = Object.prototype.toString.call(v);
			var c = Object.prototype.hasOwnProperty.call(v, "constructor") && v.constructor;
			if (typeof c === "function" && c.prototype === v && /native code/.test(__text.call(c))) return "prototype of " + c.name; // the order of its properties is open
			if (v instanceof Error) return "error " + v.name;
			if (v instanceof Date) return "date " + v.getTime();
			if (v instanceof RegExp) return "regexp " + v + "@" + v.lastIndex;
			if (v instanceof Map || v instanceof Set) return r + "{" + Array.from(v).slice(0, 20).map(function (x) { return __show(x, d + 1); }).join(", ") + "}";
			var keys = Reflect.ownKeys(v), o = [];
			for (var i = 0; i < keys.length && i < 40; i++) {
				var p = Object.getOwnPropertyDescriptor(v, keys[i]);
				if (!p) continue;
				o.push((typeof keys[i] === "string" ? JSON.stringify(keys[i]) : String(keys[i])) + (p.writable === false ? "!w" : "") + (p.enumerable ? "" : "!e") + (p.configurable ? "" : "!c") + ":" + ("value" in p ? __show(p.value, d + 1) : (p.get ? "get" : "") + (p.set ? "set" : "")));
			}
			return r + (Object.isExtensible(v) ? "" : "!x") + "{" + o.join(", ") + "}";
		}
		function __try(i, f) {
			var log = [], r;
			__n = 0;
			try { r = __show(f(function (x) { if (log.length < 60) log.push(__show(x)); return x; })); }
			catch (e) { r = "throws " + (e instanceof Error ? e.name : __show(e)); }
			print(i + " " + r + " [" + log.join("; ") + "]");
		}

		""";

	/// <summary>Differences that are known (README.md) or that only shrinking makes: a piece with one of these is no news.</summary>
	public static readonly Regex Known = new(@"Date\(\s*\)|2021-02-29|[{,]\s*\.\.\.(?!Object\()|BigInt\(\s*\)|\\b|\([a-z?]\*\)\*|\bfor\s*\([^()]*;[^()]*;\s*\)|\.toString\(\d+\)|\bprint\b|\blog\s*=");

	int Next(int count) => m_Random.Next(count);
	string Pick(params string[] from) => from[Next(from.Length)];
	string New(string prefix = "v") => prefix + m_Name++;

	public List<string> Pieces(int count)
	{
		var pieces = new List<string>();

		for (int i = 0; i < count; i++)
		{
			m_Name = 0;
			m_Depth = 0;
			pieces.Add(Next(3) == 0 ? "return " + Expression(new Scope()) + ";" : Body(new Scope(), 2 + Next(5)));
		}

		return pieces;
	}

	public static string Program(IReadOnlyList<string> pieces)
	{
		var text = new StringBuilder(Prelude);

		for (int i = 0; i < pieces.Count; i++)
			text.Append("__try(").Append(i).Append(", function (log) {\n").Append(pieces[i]).Append("\n});\n");

		return text.ToString();
	}

	sealed class Scope
	{
		public readonly List<string> Names = new();
		public readonly List<string> Writable = new();
		public bool Generator, Loop, Async;

		public Scope Inner() { var x = new Scope { Generator = Generator, Loop = Loop, Async = Async }; x.Names.AddRange(Names); x.Writable.AddRange(Writable); return x; }
		public Scope Function(bool generator) { Scope x = Inner(); x.Generator = generator; x.Loop = false; return x; }
	}

	string Body(Scope scope, int count)
	{
		var text = new StringBuilder();

		for (int i = 0; i < count; i++)
			text.Append(Statement(scope)).Append('\n');

		return text.Append("return ").Append(scope.Names.Count > 0 && Next(2) == 0 ? "[" + string.Join(", ", scope.Names.Take(6)) + "]" : Expression(scope)).Append(';').ToString();
	}

	string Block(Scope scope, int count)
	{
		m_Depth++;
		var text = new StringBuilder("{ ");

		for (int i = 0; i < count; i++)
			text.Append(Statement(scope)).Append(' ');

		m_Depth--;
		return text.Append('}').ToString();
	}

	string Statement(Scope scope)
	{
		if (m_Depth > 3)
			return "log(" + Expression(scope) + ");";

		string name;

		switch (Next(20))
		{
			case 0: case 1: case 2: case 3:
			{
				name = New();
				string value = Expression(scope);
				bool constant = Next(4) == 0;
				scope.Names.Add(name);

				if (!constant)
					scope.Writable.Add(name);

				return (constant ? "const " : Pick("let ", "var ")) + name + " = " + value + ";";
			}
			case 4: case 5:
				return scope.Writable.Count == 0 ? "log(" + Expression(scope) + ");" : scope.Writable[Next(scope.Writable.Count)] + Pick(" = ", " += ", " -= ", " *= ", " ??= ", " ||= ", " &&= ", " |= ", " >>= ", " **= ", " %= ") + Expression(scope) + ";";
			case 6:
				return "if (" + Expression(scope) + ") " + Block(scope.Inner(), 1 + Next(2)) + (Next(2) == 0 ? "" : " else " + Block(scope.Inner(), 1));
			case 7:
			{
				name = New("i");
				Scope inner = scope.Inner();
				inner.Names.Add(name);
				inner.Loop = true;
				return "for (let " + name + " = 0; " + name + " < " + (1 + Next(4)) + "; " + name + "++) " + Block(inner, 1 + Next(2));
			}
			case 8: case 9:
			{
				name = New();
				string pattern = Next(3) == 0 ? Pattern(out _) : name;
				Scope inner = scope.Inner();
				inner.Names.AddRange(pattern == name ? new List<string> { name } : NamesIn(pattern));
				inner.Loop = true;
				return "for (" + Pick("const ", "let ", "var ") + pattern + (Next(4) == 0 && pattern == name ? " in " : " of ") + Iterable(scope) + ") " + Block(inner, 1 + Next(2));
			}
			case 10:
			{
				string caught = New("e");
				Scope inner = scope.Inner();
				inner.Names.Add(caught);
				string text = "try " + Block(scope.Inner(), 1 + Next(2)) + " catch (" + caught + ") " + Block(inner, 1);
				return Next(3) == 0 ? text + " finally " + Block(scope.Inner(), 1) : text;
			}
			case 11:
				return "{ const " + Pattern(out List<string> made) + " = " + Expression(scope) + "; log([" + string.Join(", ", made) + "]); }";
			case 12:
				name = New("f");
				scope.Names.Add(name);
				return FunctionText("function" + (Next(4) == 0 ? "* " : " "), name, scope);
			case 13:
				name = New("C");
				scope.Names.Add(name);
				return Class(name, scope);
			case 14:
				return scope.Loop ? "if (" + Expression(scope) + ") " + Pick("break;", "continue;") : "log(" + Expression(scope) + ");";
			case 15:
				return "switch (" + Expression(scope) + ") { case " + Expression(scope) + ": log(1); " + Pick("", "break; ") + (Next(2) == 0 ? "default: log(2); " : "") + "case " + Literal() + ": log(3); }";
			case 16:
				return "throw " + Expression(scope) + ";";
			case 17:
				name = New("L");
				return name + ": for (const a of [1, 2]) { for (const b of [1, 2]) { log([a, b]); if (" + Expression(scope.Inner()) + ") " + Pick("break ", "continue ") + name + "; } }";
			default:
				return "log(" + Expression(scope) + ");";
		}

		static List<string> NamesIn(string text) => Regex.Matches(text, @"\bd\d+").Select(x => x.Value).Distinct().ToList();
	}

	string Pattern(out List<string> names)
	{
		names = new List<string>();
		return PatternOf(names, 0);
	}

	string PatternOf(List<string> names, int depth)
	{
		bool array = Next(2) == 0;
		var parts = new List<string>();
		int count = 1 + Next(3);

		for (int i = 0; i < count; i++)
		{
			string target;

			if (depth < 1 && Next(5) == 0)
				target = PatternOf(names, depth + 1);
			else
				names.Add(target = New("d"));

			if (Next(3) == 0)
				target += " = " + Literal();

			parts.Add(array ? Next(8) == 0 ? "" : target : Pick("a", "b", "length", "0", "[\"x\" + 1]") + ": " + target);
		}

		if (Next(4) == 0)
		{
			string rest = New("d");
			names.Add(rest);
			parts.Add("..." + rest);
		}

		// A name that a hole took away is not there.
		string text = (array ? "[" : "{ ") + string.Join(", ", parts) + (array ? "]" : " }");
		names.RemoveAll(x => !Regex.IsMatch(text, "\\b" + x + "\\b"));
		return text;
	}

	string FunctionText(string head, string name, Scope scope)
	{
		bool generator = head.Contains('*');
		Scope inner = scope.Function(generator);
		var parameters = new List<string>();

		for (int i = Next(4); i > 0; i--)
		{
			string p = New("p");
			parameters.Add(p + (Next(4) == 0 ? " = " + Literal() : ""));
			inner.Names.Add(p);
			inner.Writable.Add(p);
		}

		if (Next(5) == 0)
		{
			string rest = New("p");
			parameters.Add("..." + rest);
			inner.Names.Add(rest);
		}

		m_Depth += 2;
		var text = new StringBuilder(head + name + "(" + string.Join(", ", parameters) + ") { ");

		for (int i = Next(3); i > 0; i--)
			text.Append(generator && Next(2) == 0 ? Pick("yield ", "const y = (yield ", "yield* ") is var y && y.StartsWith("const") ? "{ " + y + Expression(inner) + "); log(y); } " : y + (y == "yield* " ? Iterable(inner) : Expression(inner)) + "; " : Statement(inner) + " ");

		text.Append("return ").Append(Next(5) == 0 && !head.StartsWith("(") ? Pick("this", "arguments.length", "arguments[0]", "new.target") : Expression(inner)).Append("; }");
		m_Depth -= 2;
		return text.ToString();
	}

	string Class(string name, Scope scope)
	{
		m_Depth += 2;
		string parent = Next(3) == 0 ? " extends " + Pick("Array", "Object", "Map", "Error", "(class { constructor(x) { this.z = x; } m(x) { return [\"base\", x]; } })") : "";
		var text = new StringBuilder("class " + name + parent + " { ");

		for (int i = 1 + Next(4); i > 0; i--)
		{
			string prefix = Next(4) == 0 ? "static " : "";

			text.Append(Next(8) switch
			{
				0 => prefix + Pick("a", "b", "\"x y\"", "1", "[\"k\" + 1]") + " = " + Expression(scope.Function(false)) + ";",
				1 => prefix + "get " + Pick("a", "g") + "() { return " + Pick("this.b", "1", "typeof this", "new.target") + "; }",
				2 => prefix + "set " + Pick("a", "g") + "(x) { this.s = x; }",
				3 => FunctionText(prefix + Pick("m", "*[Symbol.iterator]", "toString", "valueOf", "[Symbol.toPrimitive]"), "", scope),
				4 => "static { this.t = " + Expression(scope.Function(false)) + "; }",
				5 => parent == "" ? "" : "m(x) { return [" + Pick("super.m", "super.toString", "super.x") + "?.(x), x]; }",
				_ => FunctionText(prefix + Pick("m", "n", "*g"), "", scope),
			}).Append(' ');
		}

		if (Next(3) == 0)
			text.Append("#p = " + Literal() + "; q(o) { return [#p in o, this.#p]; } ");

		m_Depth -= 2;
		return text.Append('}').ToString();
	}

	string Iterable(Scope scope) => Next(5) switch
	{
		0 => String(),
		1 => "new " + Pick("Set", "Map") + "([[1, 2], [\"a\", 3], [1, 4]])",
		2 => "(function* () { try { yield 1; yield " + Literal() + "; } finally { log(\"end\"); } })()",
		3 => "Object." + Pick("keys", "entries", "values") + "(" + Object(scope) + ")",
		_ => Array(scope),
	};

	string Number() => Pick("0", "-0", "1", "2", "3", "7", "-1", "-5", "0.1", "0.5", "1.5", "2.5", "-2.5", "10", "16", "36", "100", "255", "1e21", "1e-7", "123456789.125", "2147483647", "2147483648", "-2147483648", "4294967295", "4294967296", "9007199254740991", "9007199254740993", "NaN", "Infinity", "-Infinity", "5e-324", "1.7976931348623157e308", "0xff", "1_000", "0.000001", "1.005", "4.35");

	string String() => Pick("\"\"", "\"a\"", "\"abc\"", "\"Hello, World\"", "\"  12 \"", "\"0x1f\"", "\"1e3\"", "\"-0\"", "\"aXbxc\"", "\"a,b,,c\"", "\"\\u{1F600}x\"", "\"\\ud83d\"", "\"\\u0130\\u00df\"", "\"\\ufb01\\u03a3\"", "\"foo bar foo\"", "\"2020-02-30\"", "\"\\n\\t\\ufeff1\"", "\"length\"", "\"0\"", "\"1\"", "`t${1 + 1}`", "\"$&$1$$\"", "\"aaa\"", "\"10n\"", "\"Infinity\"", "\"\\0\"");

	string Literal() => Next(12) switch
	{
		0 or 1 or 2 or 3 => Number(),
		4 or 5 or 6 => String(),
		7 => Pick("true", "false"),
		8 => Pick("null", "undefined"),
		9 => Pick("0n", "1n", "-7n", "12345678901234567890n", "(-(2n ** 64n))"),
		10 => Pick("[]", "[1, 2, 3]", "{}", "[, 1]").Replace("{}", "({})"),
		_ => Pick("Symbol.iterator", "Symbol(\"s\")", "/a(b)?/g", "/(?<x>[a-c])\\1?/gi", "/^\\s*(\\d+)/u", "/(?<=a)b|x/y"),
	};

	string RegExp() => Pick("/a/", "/a/g", "/(a)(b)?/g", "/[a-c]+/gi", "/(?<x>o)(?<y>.)/", "/(?:)/g", "/(\\w+)\\s(\\w+)/", "/,/", "/(,)/", "/./gu", "/./gs", "/\\ud83d/", "/^|$/gm", "/(?=(a+))a*b\\1/", "/(z)((a+)?(b+)?(c))*/", "/x*?/y", "/[^]/g", "/(?!a)[a-z]/g", "/(?<!a)[b-x]/dg", "/\\p{Lu}/gu", "/[\\p{L}--[a-z]]/v", "/(?:a|ab)(?:c|bcd)(d*)/", "/\\u{61}/u", "/ß/iu", "/\\w/iu");

	string Array(Scope scope)
	{
		if (Next(5) == 0)
			return Pick("new Uint8Array([1, 300, -1, 2.5])", "new Uint8ClampedArray([1, 300, -1, 2.5, 1.5])", "new Int16Array(3)", "new Float32Array([0.1, NaN, -0])", "new Float64Array([1, 2, 3, 4]).subarray(1, 3)", "Array.from({ length: 3 }, (x, i) => i * i)", "Array(3)", "new Array(2).fill(7)", "[3, 1, 2, 10]", "[\"b\", \"a\", undefined, \"C\", , \"\"]", "[NaN, 0, -0]", "new BigInt64Array([1n, -1n])");

		m_Depth++;
		string text = "[" + string.Join(", ", Enumerable.Range(0, Next(5)).Select(_ => Next(9) == 0 ? "" : (Next(9) == 0 ? "..." + (m_Depth > 5 ? "\"ab\"" : Iterable(scope)) : Expression(scope)))) + "]";
		m_Depth--;
		return text;
	}

	string Object(Scope scope)
	{
		m_Depth++;
		string text = "({ " + string.Join(", ", Enumerable.Range(0, Next(4)).Select(_ => Next(12) switch
		{
			0 => "get " + Pick("a", "b") + "() { return " + Expression(scope.Function(false)) + "; }",
			1 => "set " + Pick("a", "b") + "(x) { log(x); }",
			2 => "...Object(" + Expression(scope) + ")",
			3 => FunctionText(Pick("valueOf", "toString", "[Symbol.toPrimitive]", "toJSON", "m", "*[Symbol.iterator]"), "", scope),
			4 => "[" + Expression(scope) + "]: " + Literal(),
			5 => "__proto__: " + Pick("null", "[1, 2]", "{ a: 5, set b(x) { log([\"proto\", x]); } }", "1"),
			_ => Pick("a", "b", "c", "0", "10", "2", "length", "\"x y\"", "constructor") + ": " + Expression(scope),
		})) + " })";
		m_Depth--;
		return text;
	}

	string Function(Scope scope)
	{
		m_Depth++;
		string p = New("p"), q = New("p");
		Scope inner = scope.Function(false);
		inner.Names.Add(p);
		inner.Names.Add(q);
		string text = Next(4) == 0 ? "(" + FunctionText("function" + (Next(3) == 0 ? "*" : "") + " ", Next(2) == 0 ? "" : New("h"), scope) + ")" : "((" + p + ", " + q + ") => " + Expression(inner) + ")";
		m_Depth--;
		return text;
	}

	string Binary() => Pick("+", "+", "+", "-", "*", "/", "%", "==", "===", "!=", "<", ">", "<=", ">=", "&&", "||", "&", "|", "^", "<<", ">>", ">>>", "instanceof", "in");

	string Expression(Scope scope)
	{
		if (m_Depth > 5)
			return scope.Names.Count > 0 && Next(2) == 0 ? scope.Names[Next(scope.Names.Count)] : Literal();

		m_Depth++;
		string text = Make(scope);
		m_Depth--;
		return text;
	}

	string Arguments(Scope scope, int most = 3) => string.Join(", ", Enumerable.Range(0, Next(most + 1)).Select(_ => Next(3) == 0 ? Expression(scope) : Literal()));

	string Make(Scope scope)
	{
		switch (Next(30))
		{
			case 0: case 1: case 2:
				return Literal();
			case 3: case 4: case 5:
				return scope.Names.Count > 0 ? scope.Names[Next(scope.Names.Count)] : Literal();
			case 6: case 7:
				return "(" + Expression(scope) + " " + Binary() + " " + Expression(scope) + ")";
			case 8:
				return "(" + Pick("-", "+", "~", "!", "typeof ", "void ") + "(" + Expression(scope) + "))";
			case 9:
				return "(" + Expression(scope) + " ? " + Expression(scope) + " : " + Expression(scope) + ")";
			case 10: case 11:
				return Array(scope);
			case 12: case 13:
				return Object(scope);
			case 14:
				return Function(scope);
			case 15:
				return Function(scope) + "(" + Arguments(scope) + ")";
			case 16:
				return "(" + Expression(scope) + ")" + Pick("?.a", "?.[0]", "?.length", ".a", "[1]", ".constructor", "?.m?.(1)", ".b?.c.d", ".x = 5", ".name");
			case 17: case 18: case 19:
				return "(" + String() + ")." + StringCall(scope);
			case 20: case 21: case 22:
				return "(" + Array(scope) + ")." + ArrayCall(scope);
			case 23:
				return "(" + Number() + ")." + Pick("toString()", "toFixed(" + Pick("0", "1", "2", "10", "20") + ")", "toPrecision(" + Pick("", "1", "3", "15", "21") + ")", "toExponential(" + Pick("", "0", "4", "20") + ")");
			case 24:
				return Pick("Number", "String", "Boolean", "parseInt", "parseFloat", "BigInt.asIntN.bind(null, 8, 5n)", "Object", "isNaN", "Number.isInteger", "Number.isSafeInteger", "Array.isArray", "Symbol.for", "encodeURIComponent", "decodeURIComponent", "escape", "Array.of", "String.fromCharCode", "String.fromCodePoint", "Object.is", "Math.max", "Math.min") + "(" + Arguments(scope) + ")";
			case 25:
				return Pick("Math.round", "Math.floor", "Math.ceil", "Math.trunc", "Math.sign", "Math.fround", "Math.abs", "Math.sqrt", "Math.clz32", "Math.imul") + "(" + Expression(scope) + ", 3)";
			case 26:
				return Pick("JSON.stringify(" + Expression(scope) + Pick("", ", null, 2", ", [\"a\", \"b\"]", ", (k, v) => (log(k), v)") + ")", "JSON.parse(" + Pick("'{\"a\":[1,2,{\"b\":null}],\"a\":3}'", "\" [1e5, -0, \\\"\\\\u0041\\\"] \"", "\"01\"", "'{\"__proto__\":1}'", String()) + Pick("", ", function (k, v) { log(k); return v; }") + ")");
			case 27:
				return "Object." + Pick("keys", "entries", "values", "freeze", "getPrototypeOf", "fromEntries", "isFrozen", "seal", "assign", "create") + "(" + Expression(scope) + (Next(4) == 0 ? ", " + Expression(scope) : "") + ")";
			case 28:
				return "new Date(" + Pick("0", "NaN", "2020, 1, 30", "\"2020-02-29\"", "\"2021-02-28T00:00:00Z\"", "\"2020-01-01T10:20:30.123+05:30\"", "Date.UTC(2019, 12, 1)", "8.64e15", "-1", "Date.UTC(99, 0)") + ")." + Pick("toISOString()", "getTime()", "toJSON()", "getUTCDay()", "setUTCMonth(" + Number() + ")", "setUTCDate(31)", "toUTCString()", "getUTCFullYear()", "setUTCHours(25, 61)");
			default:
				return Next(3) switch
				{
					0 => "[..." + Iterable(scope) + "]",
					1 => "Reflect." + Pick("has", "get", "getPrototypeOf", "construct", "apply", "defineProperty", "set", "deleteProperty") + "(" + Expression(scope) + ", " + Literal() + ", " + Expression(scope) + ")",
					_ => "((s, ...x) => [s.raw, s, x])`a\\n${" + Expression(scope) + "}\\x41${" + Literal() + "}`",
				};
		}
	}

	string StringCall(Scope scope) => Next(10) switch
	{
		0 or 1 => Pick("replace", "replaceAll") + "(" + Pick(RegExp(), RegExp(), String()) + ", " + Pick("\"<$1$&$`$'$<x>$$>\"", "(...m) => (log(m), " + Expression(scope) + ")", String()) + ")",
		2 => "match(" + RegExp() + ")",
		3 => "split(" + Pick(RegExp(), String()) + Pick("", ", 2", ", -1") + ")",
		4 => Pick("indexOf", "lastIndexOf", "includes", "startsWith", "endsWith", "localeCompare2", "search").Replace("localeCompare2", "at") + "(" + Pick(String(), Number()) + ", " + Pick("0", "1", "-1", "2.5", "NaN", "7", "-Infinity") + ")",
		5 => Pick("slice", "substring", "substr", "at", "charAt", "charCodeAt", "codePointAt") + "(" + Number() + ", " + Number() + ")",
		6 => Pick("padStart", "padEnd") + "(" + Pick("0", "5", "12", "2.9", "NaN") + ", " + String() + ")",
		7 => Pick("toUpperCase()", "toLowerCase()", "trim()", "trimStart()", "trimEnd()", "normalize(\"NFD\")", "normalize()", "isWellFormed()", "toWellFormed()", "repeat(3)", "repeat(" + Pick("-1", "0", "2.9") + ")"),
		8 => "concat(" + Arguments(scope) + ")",
		_ => Pick("matchAll(" + RegExp() + ").next()", "anchor(\"\\\"\")", "length", "[Symbol.iterator]().next()"),
	};

	string ArrayCall(Scope scope) => Next(8) switch
	{
		0 or 1 => Pick("map", "filter", "some", "every", "find", "findIndex", "findLast", "findLastIndex", "forEach", "flatMap") + "(" + Function(scope) + ")",
		2 => Pick("reduce", "reduceRight") + "(" + Function(scope) + Pick("", ", " + Literal()) + ")",
		3 => Pick("sort", "toSorted") + "(" + Pick("", "(a, b) => a - b", "(a, b) => b > a ? 1 : -1", "() => 0") + ")",
		4 => Pick("slice", "splice", "toSpliced", "copyWithin", "with", "fill", "at", "concat") + "(" + Pick(Number(), "0", "1") + ", " + Pick("1", "2", "0", "-1") + Pick("", ", " + Literal()) + ")",
		5 => Pick("indexOf", "lastIndexOf", "includes", "push", "unshift", "join") + "(" + Literal() + ")",
		6 => Pick("reverse()", "toReversed()", "pop()", "shift()", "flat()", "flat(Infinity)", "keys().next()", "entries().next()", "toString()", "length = 1", "length"),
		_ => Pick("values().map(x => x).toArray()", "values().filter(x => x).take(2).toArray()", "values().take(2).toArray()", "values().flatMap(x => [x, x]).toArray()"),
	};
}
