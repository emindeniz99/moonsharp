// The tree of the engine's parser in the form of ESTree, as JSON, so that it can be laid next to Acornima's.
using System.Text.Json.Nodes;
using JsEngine.Parsing;

namespace JsParserCheck
{
	static class Dump
	{
		static readonly string[] s_Ops =
		{
			"", "==", "!=", "===", "!==", "<", "<=", ">", ">=", "<<", ">>", ">>>", "+", "-", "*", "/", "%", "**", "|", "^", "&", "in", "instanceof",
			"&&", "||", "??", "-", "+", "!", "~", "typeof", "void", "delete", "++", "--",
		};

		static string OpText(Operator op) { return op >= Operator.Assign ? s_Ops[op - Operator.Assign] + "=" : s_Ops[(int)op]; }

		static JsonObject Obj(Node n, string type)
		{
			var o = new JsonObject { ["type"] = type };

			if (n != null)
				o["range"] = new JsonArray(n.Start, n.End);

			return o;
		}

		static JsonArray List(Node[] nodes)
		{
			var a = new JsonArray();

			if (nodes != null)
			{
				foreach (Node n in nodes)
					a.Add(Of(n));
			}

			return a;
		}

		static JsonNode Function(FunctionNode f)
		{
			JsonObject o = Obj(f, f.Kind.ToString());
			o["id"] = Of(f.Id);
			o["params"] = List(f.Params);
			o["body"] = Of(f.Body);
			o["generator"] = f.Generator;
			o["async"] = f.Async;

			if (f.Kind == NodeKind.ArrowFunctionExpression)
				o["expression"] = f.Body.Kind != NodeKind.BlockStatement;

			return o;
		}

		public static JsonNode Of(Node n)
		{
			if (n == null)
				return null;

			JsonObject o;

			switch (n)
			{
				case Program p:
					o = Obj(n, "Program");
					o["body"] = List(p.Body);
					o["sourceType"] = p.Module ? "module" : "script";
					return o;
				case DeclarationStatement d:
					return Of(d.Declaration);
				case ExpressionStatement e:
					o = Obj(n, "ExpressionStatement");
					o["expression"] = Of(e.Expression);

					if (e.Directive != null)
						o["directive"] = e.Directive;

					return o;
				case BlockStatement b when b.Body.Length == 1 && b.Body[0] is DeclarationStatement && b.Body[0].Start == b.Start:
					return Of(b.Body[0]); // if (a) function f() {}: the tree has the block that the function behaves in
				case BlockStatement b:
					o = Obj(n, "BlockStatement");
					o["body"] = List(b.Body);
					return o;
				case EmptyStatement:
				case DebuggerStatement:
				case ThisExpression:
				case Super:
					return Obj(n, n.Kind.ToString());
				case WithStatement w:
					o = Obj(n, "WithStatement");
					o["object"] = Of(w.Object);
					o["body"] = Of(w.Body);
					return o;
				case ReturnStatement r:
					o = Obj(n, "ReturnStatement");
					o["argument"] = Of(r.Argument);
					return o;
				case ThrowStatement t:
					o = Obj(n, "ThrowStatement");
					o["argument"] = Of(t.Argument);
					return o;
				case LabeledStatement l:
					o = Obj(n, "LabeledStatement");
					o["label"] = Of(l.Label);
					o["body"] = Of(l.Body);
					return o;
				case JumpStatement j:
					o = Obj(n, n.Kind.ToString());
					o["label"] = Of(j.Label);
					return o;
				case IfStatement i:
					o = Obj(n, "IfStatement");
					o["test"] = Of(i.Test);
					o["consequent"] = Of(i.Consequent);
					o["alternate"] = Of(i.Alternate);
					return o;
				case SwitchStatement s:
					o = Obj(n, "SwitchStatement");
					o["discriminant"] = Of(s.Discriminant);
					o["cases"] = List(s.Cases);
					return o;
				case SwitchCase c:
					o = Obj(n, "SwitchCase");
					o["test"] = Of(c.Test);
					o["consequent"] = List(c.Consequent);
					return o;
				case TryStatement t:
					o = Obj(n, "TryStatement");
					o["block"] = Of(t.Block);
					o["handler"] = Of(t.Handler);
					o["finalizer"] = Of(t.Finalizer);
					return o;
				case CatchClause c:
					o = Obj(n, "CatchClause");
					o["param"] = Of(c.Param);
					o["body"] = Of(c.Body);
					return o;
				case WhileStatement w:
					o = Obj(n, n.Kind.ToString());
					o["test"] = Of(w.Test);
					o["body"] = Of(w.Body);
					return o;
				case ForStatement f:
					o = Obj(n, "ForStatement");
					o["init"] = Of(f.Init);
					o["test"] = Of(f.Test);
					o["update"] = Of(f.Update);
					o["body"] = Of(f.Body);
					return o;
				case ForEachStatement f:
					o = Obj(n, n.Kind.ToString());
					o["left"] = Of(f.Left);
					o["right"] = Of(f.Right);
					o["body"] = Of(f.Body);

					if (n.Kind == NodeKind.ForOfStatement)
						o["await"] = f.Await;

					return o;
				case VariableDeclaration v:
					o = Obj(n, "VariableDeclaration");
					o["declarations"] = List(v.Declarations);
					o["kind"] = v.DeclarationKind == DeclarationKind.Var ? "var" : v.DeclarationKind == DeclarationKind.Let ? "let" : "const";
					return o;
				case VariableDeclarator v:
					o = Obj(n, "VariableDeclarator");
					o["id"] = Of(v.Id);
					o["init"] = Of(v.Init);
					return o;
				case ImportDeclaration i:
					o = Obj(n, "ImportDeclaration");
					o["specifiers"] = List(i.Specifiers);
					o["source"] = Of(i.Source);
					return o;
				case ModuleSpecifier m:
					o = Obj(n, n.Kind.ToString());

					if (n.Kind != NodeKind.ExportSpecifier)
						o["local"] = Of(m.Local);
					else
						o["local"] = Of(m.Local);

					if (n.Kind == NodeKind.ImportSpecifier)
						o["imported"] = Of(m.Imported);

					if (n.Kind == NodeKind.ExportSpecifier)
						o["exported"] = Of(m.Exported);

					return o;
				case ExportNamedDeclaration e:
					o = Obj(n, "ExportNamedDeclaration");
					o["declaration"] = Of(e.Declaration);
					o["specifiers"] = List(e.Specifiers);
					o["source"] = Of(e.Source);
					return o;
				case ExportDefaultDeclaration e:
					o = Obj(n, "ExportDefaultDeclaration");
					o["declaration"] = Of(e.Declaration);
					return o;
				case ExportAllDeclaration e:
					o = Obj(n, "ExportAllDeclaration");
					o["exported"] = Of(e.Exported);
					o["source"] = Of(e.Source);
					return o;
				case Identifier i:
					o = Obj(n, "Identifier");
					o["name"] = i.Name;
					return o;
				case PrivateIdentifier i:
					o = Obj(n, "PrivateIdentifier");
					o["name"] = i.Name;
					return o;
				case NumericLiteral l:
					o = Obj(n, "Literal");
					o["value"] = double.IsFinite(l.Value) ? l.Value : "Infinity";
					return o;
				case BigIntLiteral l:
					o = Obj(n, "Literal");
					return o;
				case StringLiteral l:
					o = Obj(n, "Literal");
					o["value"] = l.Value;
					return o;
				case BooleanLiteral l:
					o = Obj(n, "Literal");
					o["value"] = l.Value;
					return o;
				case NullLiteral:
					o = Obj(n, "Literal");
					o["value"] = null;
					return o;
				case RegExpLiteral r:
					o = Obj(n, "Literal");
					o["regex"] = new JsonObject { ["pattern"] = r.Pattern, ["flags"] = r.Flags };
					return o;
				case TemplateLiteral t:
					{
						o = Obj(n, "TemplateLiteral");
						var quasis = new JsonArray();

						for (int i = 0; i < t.Raw.Length; i++)
						{
							quasis.Add(new JsonObject
							{
								["type"] = "TemplateElement",
								["value"] = new JsonObject { ["raw"] = t.Raw[i], ["cooked"] = t.Cooked[i] },
								["tail"] = i == t.Raw.Length - 1,
							});
						}

						o["quasis"] = quasis;
						o["expressions"] = List(t.Expressions);
						return o;
					}
				case TaggedTemplateExpression t:
					o = Obj(n, "TaggedTemplateExpression");
					o["tag"] = Of(t.Tag);
					o["quasi"] = Of(t.Quasi);
					return o;
				case ArrayExpression a:
					o = Obj(n, "ArrayExpression");
					o["elements"] = List(a.Elements);
					return o;
				case ObjectExpression x:
					o = Obj(n, "ObjectExpression");
					o["properties"] = List(x.Properties);
					return o;
				case Property p:
					o = Obj(n, "Property");
					o["key"] = Of(p.Key);
					o["computed"] = p.Computed;
					o["value"] = Of(p.Value);

					// {a: b = 1} read as a pattern: acorn lets the value start at the key, we at b
					if (p.Value is AssignmentPattern && !p.Shorthand)
						((JsonObject)o["value"]).Remove("range");

					o["kind"] = p.PropertyKind == PropertyKind.Get ? "get" : p.PropertyKind == PropertyKind.Set ? "set" : "init";
					o["shorthand"] = p.Shorthand;
					o["method"] = p.Method;
					return o;
				case FunctionNode f:
					return Function(f);
				case ClassNode c:
					o = Obj(n, n.Kind.ToString());
					o["id"] = Of(c.Id);
					o["superClass"] = Of(c.SuperClass);
					o["body"] = new JsonObject { ["type"] = "ClassBody", ["body"] = List(c.Body) };
					return o;
				case MethodDefinition m:
					o = Obj(n, "MethodDefinition");
					o["key"] = Of(m.Key);
					o["computed"] = m.Computed;
					o["value"] = Of(m.Value);
					o["kind"] = m.MethodKind.ToString().ToLowerInvariant();
					o["static"] = m.Static;
					return o;
				case PropertyDefinition p:
					o = Obj(n, p.Accessor ? "AccessorProperty" : "PropertyDefinition");
					o["key"] = Of(p.Key);
					o["computed"] = p.Computed;
					o["value"] = Of(p.Value);
					o["static"] = p.Static;
					return o;
				case StaticBlock s:
					o = Obj(n, "StaticBlock");
					o["body"] = List(s.Body);
					return o;
				case Decorator d:
					o = Obj(n, "Decorator");
					o["expression"] = Of(d.Expression);
					return o;
				case UnaryExpression u:
					o = Obj(n, n.Kind.ToString());
					o["operator"] = OpText(u.Operator);
					o["prefix"] = u.Prefix;
					o["argument"] = Of(u.Argument);
					return o;
				case BinaryExpression b:
					o = Obj(n, n.Kind.ToString());
					o["operator"] = OpText(b.Operator);
					o["left"] = Of(b.Left);
					o["right"] = Of(b.Right);
					return o;
				case AssignmentExpression a:
					o = Obj(n, "AssignmentExpression");
					o["operator"] = OpText(a.Operator);
					o["left"] = Of(a.Left);
					o["right"] = Of(a.Right);
					return o;
				case ConditionalExpression c:
					o = Obj(n, "ConditionalExpression");
					o["test"] = Of(c.Test);
					o["consequent"] = Of(c.Consequent);
					o["alternate"] = Of(c.Alternate);
					return o;
				case CallExpression c:
					o = Obj(n, n.Kind.ToString());
					o["callee"] = Of(c.Callee);
					o["arguments"] = List(c.Arguments);

					if (n.Kind == NodeKind.CallExpression)
						o["optional"] = c.Optional;

					return o;
				case MemberExpression m:
					o = Obj(n, "MemberExpression");
					o["object"] = Of(m.Object);
					o["property"] = m.Property != null ? Of(m.Property) : new JsonObject { ["type"] = "Identifier", ["range"] = new JsonArray(m.NameStart, m.End), ["name"] = m.Name };
					o["computed"] = m.Computed;
					o["optional"] = m.Optional;
					return o;
				case ChainExpression c:
					o = Obj(n, "ChainExpression");
					o["expression"] = Of(c.Expression);
					return o;
				case SequenceExpression s:
					o = Obj(n, "SequenceExpression");
					o["expressions"] = List(s.Expressions);
					return o;
				case SpreadElement s:
					o = Obj(n, n.Kind.ToString());
					o["argument"] = Of(s.Argument);
					return o;
				case YieldExpression y:
					o = Obj(n, n.Kind.ToString());
					o["argument"] = Of(y.Argument);

					if (n.Kind == NodeKind.YieldExpression)
						o["delegate"] = y.Delegate;

					return o;
				case MetaProperty m:
					o = Obj(n, "MetaProperty");
					o["meta"] = new JsonObject { ["type"] = "Identifier", ["name"] = m.Meta };
					o["property"] = new JsonObject { ["type"] = "Identifier", ["name"] = m.Property };
					return o;
				case ImportExpression i:
					o = Obj(n, "ImportExpression");
					o["source"] = Of(i.Source);
					return o;
				case ObjectPattern p:
					o = Obj(n, "ObjectPattern");
					o["properties"] = List(p.Properties);
					return o;
				case ArrayPattern p:
					o = Obj(n, "ArrayPattern");
					o["elements"] = List(p.Elements);
					return o;
				case AssignmentPattern p:
					o = Obj(n, "AssignmentPattern");
					o["left"] = Of(p.Left);
					o["right"] = Of(p.Right);
					return o;
			}

			return Obj(n, n.Kind.ToString());
		}

		/// <summary>Null when everything that `mine` says is in `theirs` too; otherwise where the first difference is.</summary>
		public static string Difference(JsonNode mine, JsonNode theirs, string path)
		{
			if (mine == null)
				return theirs == null ? null : path + ": null, theirs " + Short(theirs);

			if (theirs == null)
				return path + ": " + Short(mine) + ", theirs null";

			if (mine is JsonObject mo)
			{
				if (theirs is not JsonObject to)
					return path + ": an object, theirs " + Short(theirs);

				// the type first: it says most
				string type = Difference(mo["type"], to["type"], path + ".type");

				if (type != null)
					return type;

				foreach (var pair in mo)
				{
					string d = Difference(pair.Value, to[pair.Key], path + "." + pair.Key);

					if (d != null)
						return d;
				}

				return null;
			}

			if (mine is JsonArray ma)
			{
				if (theirs is not JsonArray ta)
					return path + ": a list, theirs " + Short(theirs);

				if (ma.Count != ta.Count)
					return path + ": " + ma.Count + " items, theirs " + ta.Count;

				for (int i = 0; i < ma.Count; i++)
				{
					string d = Difference(ma[i], ta[i], path + "[" + i + "]");

					if (d != null)
						return d;
				}

				return null;
			}

			// a text may hold half of a surrogate pair, which JSON cannot write
			if (mine is JsonValue mv && mv.TryGetValue(out string ms))
				return theirs is JsonValue tv && tv.TryGetValue(out string ts) && string.Equals(ms, ts, System.StringComparison.Ordinal) ? null : path + ": a text, theirs another";

			string a = mine.ToJsonString(), b = theirs.ToJsonString();

			if (a == b)
				return null;

			if (double.TryParse(a, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double x)
				&& double.TryParse(b, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double y) && x == y)
				return null;

			return path + ": " + Short(mine) + ", theirs " + Short(theirs);
		}

		static string Short(JsonNode n)
		{
			string s = n.ToJsonString();
			return s.Length > 80 ? s.Substring(0, 80) + "…" : s;
		}
	}
}
