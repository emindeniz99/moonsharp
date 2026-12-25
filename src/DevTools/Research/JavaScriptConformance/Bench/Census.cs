using Acornima;
using Acornima.Ast;

namespace JavaScriptConformance;

/// <summary>
/// What a test needs from an engine: the constructs in its text and in the harness files that it includes, and the globals of the
/// library that they name. Read with Acornima, the parser of Jint. The front matter names only what came after ES5.
/// </summary>
sealed class Census
{
	// The globals of the standard, each with all that hangs on it. What is no global of a test's own.
	static readonly HashSet<string> s_Globals = new(("AggregateError Array ArrayBuffer AsyncDisposableStack Atomics BigInt BigInt64Array BigUint64Array Boolean DataView Date DisposableStack Error EvalError " +
		"FinalizationRegistry Float16Array Float32Array Float64Array Function Int16Array Int32Array Int8Array Intl Iterator JSON Map Math Number Object Promise Proxy RangeError " +
		"ReferenceError Reflect RegExp Set ShadowRealm SharedArrayBuffer String SuppressedError Symbol SyntaxError Temporal TypeError URIError Uint16Array Uint32Array Uint8Array " +
		"Uint8ClampedArray WeakMap WeakRef WeakSet decodeURI decodeURIComponent encodeURI encodeURIComponent escape eval globalThis isFinite isNaN parseFloat parseInt unescape").Split(' '));

	readonly ITestFiles m_Files;
	readonly Dictionary<string, HashSet<string>> m_Harness = new();

	public Census(ITestFiles files) { m_Files = files; }

	/// <summary>Null when the test cannot be read, as it should be for a syntax error.</summary>
	public SortedSet<string> Needs(TestFile test)
	{
		var needs = new SortedSet<string>(StringComparer.Ordinal);

		if (!test.IsRaw)
			foreach (string name in new[] { "assert.js", "sta.js" }.Concat(test.IsAsync ? new[] { "doneprintHandle.js" } : Array.Empty<string>()).Concat(test.Includes))
				needs.UnionWith(Harness(name));

		return Read(test.Source, test.IsModule, needs) ? needs : null;
	}

	/// <summary>What assert.js and sta.js need: without it no test runs.</summary>
	public IEnumerable<string> Base() => Harness("assert.js").Concat(Harness("sta.js")).Distinct().OrderBy(x => x, StringComparer.Ordinal);

	HashSet<string> Harness(string name)
	{
		if (!m_Harness.TryGetValue(name, out var needs))
			Read(m_Files.ReadText("harness/" + name) ?? "", false, m_Harness[name] = needs = new());

		return needs;
	}

	static bool Read(string source, bool module, ISet<string> needs)
	{
		try
		{
			var parser = new Parser(new ParserOptions { Tolerant = false, EcmaVersion = EcmaVersion.Latest, ExperimentalESFeatures = ExperimentalESFeatures.All, RegExpParseMode = RegExpParseMode.Skip, AllowReturnOutsideFunction = false });
			Visit(module ? parser.ParseModule(source) : parser.ParseScript(source), needs);

			if (module)
				needs.Add("modules");

			return true;
		}
		catch (ParseErrorException)
		{
			return false;
		}
	}

	static void Visit(Node node, ISet<string> needs)
	{
		// Without recursion: some tests nest deep.
		var stack = new Stack<Node>();
		stack.Push(node);

		while (stack.Count > 0)
		{
			node = stack.Pop();

			foreach (string name in Names(node))
				needs.Add(name);

			foreach (Node child in node.ChildNodes)
				if (child != null)
					stack.Push(child);
		}
	}

	static IEnumerable<string> Names(Node node)
	{
		switch (node)
		{
			case VariableDeclaration v:
				yield return v.Kind switch { VariableDeclarationKind.Var => "var", VariableDeclarationKind.Let or VariableDeclarationKind.Const => "let and const", _ => "using" };
				break;
			case ArrowFunctionExpression f:
				yield return "arrow functions";
				if (f.Async) yield return "async functions";
				if (f.Params.Any(x => x is not Identifier)) yield return "parameters: defaults, rest, patterns";
				break;
			case IFunction f:
				yield return f is FunctionDeclaration ? "function declarations" : "function expressions";
				if (f.Async && f.Generator) yield return "async generators";
				else if (f.Async) yield return "async functions";
				else if (f.Generator) yield return "generators";
				if (f.Params.Any(x => x is not Identifier)) yield return "parameters: defaults, rest, patterns";
				break;
			case IClass:
				yield return "classes";
				break;
			case MethodDefinition m:
				if (m.Computed) yield return "computed names";
				if (m.Kind is PropertyKind.Get or PropertyKind.Set) yield return "getters and setters";
				break;
			case PropertyDefinition p:
				yield return p.Static ? "class static fields" : "class fields";
				if (p.Computed) yield return "computed names";
				break;
			case PrivateIdentifier: yield return "private names"; break;
			case StaticBlock: yield return "class static blocks"; break;
			case Decorator: yield return "decorators"; break;
			case Super: yield return "super"; break;
			case ObjectPattern or ArrayPattern: yield return "destructuring"; break;
			case SpreadElement: yield return "spread"; break;
			case TemplateLiteral: yield return "templates"; break;
			case TaggedTemplateExpression: yield return "tagged templates"; break;
			case YieldExpression y: yield return y.Delegate ? "yield*" : "generators"; break;
			case ForOfStatement f: yield return f.Await ? "for await" : "for-of"; break;
			case ForInStatement: yield return "for-in"; break;
			case ForStatement or WhileStatement or DoWhileStatement: yield return "loops"; break;
			case SwitchStatement: yield return "switch"; break;
			case TryStatement or ThrowStatement: yield return "try and throw"; break;
			case LabeledStatement: yield return "labels"; break;
			case WithStatement: yield return "with"; break;
			case IfStatement or ConditionalExpression: yield return "if and ?:"; break;
			case ChainExpression: yield return "?."; break;
			case AwaitExpression: yield return "await"; break;
			case ImportExpression: yield return "import()"; break;
			case MetaProperty m: yield return m.Meta.Name == "new" ? "new.target" : "import.meta"; break;
			case ImportDeclaration i: yield return i.Attributes.Count > 0 ? "import attributes" : "modules"; break;
			case NewExpression: yield return "new"; break;
			case SequenceExpression: yield return "comma operator"; break;
			case ObjectExpression: yield return "object literals"; break;
			case ArrayExpression: yield return "array literals"; break;
			case Property p:
				if (p.Computed) yield return "computed names";
				if (p.Kind is PropertyKind.Get or PropertyKind.Set) yield return "getters and setters";
				if (p.Shorthand || p is ObjectProperty { Method: true }) yield return "short object literals";
				break;
			case BigIntLiteral: yield return "BigInt"; break;
			case RegExpLiteral: yield return "RegExp"; break;
			case UpdateExpression: yield return "++ and --"; break;
			case AssignmentExpression a:
				if (a.Operator is Operator.LogicalAndAssignment or Operator.LogicalOrAssignment or Operator.NullishCoalescingAssignment) yield return "&&= ||= ??=";
				else if (a.Operator != Operator.Assignment) yield return a.Operator == Operator.ExponentiationAssignment ? "**" : "compound assignment";
				break;
			case BinaryExpression b:
				yield return b.Operator switch
				{
					Operator.Exponentiation => "**", Operator.NullishCoalescing => "??", Operator.InstanceOf => "instanceof and in", Operator.In => "instanceof and in",
					Operator.BitwiseAnd or Operator.BitwiseOr or Operator.BitwiseXor or Operator.LeftShift or Operator.RightShift or Operator.UnsignedRightShift => "bitwise operators", _ => "arithmetic and comparison",
				};
				break;
			case UnaryExpression u:
				yield return u.Operator switch { Operator.TypeOf => "typeof", Operator.Delete => "delete", Operator.Void => "void", Operator.BitwiseNot => "bitwise operators", _ => "arithmetic and comparison" };
				break;
			case Identifier i:
				if (i.Name == "arguments") yield return "arguments";
				else if (i.Name == "$262") yield return "$262";
				else if (s_Globals.Contains(i.Name)) yield return "library " + i.Name;
				break;
		}
	}
}
