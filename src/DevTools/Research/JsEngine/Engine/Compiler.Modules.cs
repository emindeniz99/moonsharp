using System.Collections.Generic;
using JsEngine.Parsing;

namespace JsEngine
{
	// A module as a function without parameters. Its imports, what it exports and import.meta are in cells that come from outside, like the variables that a
	// closure captures: Modules.cs links them before it runs. So an import reads the exporting module's own variable.
	sealed partial class Compiler
	{
		static readonly Variable s_Meta = new Variable { Name = "import.meta", Kind = VariableKind.Const };

		string m_File; // the name of the module, for import()

		public static void CompileModule(Runtime runtime, Module module, string source, bool typeScript, Reloading reload = null)
		{
			JsError refused = TryCompileModule(runtime, module, source, typeScript, reload);

			if (refused != null)
				throw refused;
		}

		// Null, or what is wrong with the text, as in CompileScript: a script can catch the error of import(..).
		public static JsError TryCompileModule(Runtime runtime, Module module, string source, bool typeScript, Reloading reload = null)
		{
			ParseError error;
			var options = new ParserOptions { TypeScript = typeScript, Module = true, GoesOn = runtime.CompilesOn, Late = runtime.Debugger == null && runtime.HasMuchText(source), Names = new NameTable() };
#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD
			options.Late &= reload == null && !runtime.HotReload; // what is new is compared with the whole of what was there
#endif
			options.Room = options.Late ? runtime.TakeParserRoom() : null;
			Program program = Parser.Parse(source, options, out error);

			if (program == null)
				return Refused(error, module.Name);

			RefuseForms(program, source, module.Name);
			var c = new Compiler(runtime, null, program.Scope, FunctionKind.Function, program, module.Name, runtime.Debugger != null) { m_Source = source, m_IsAsync = program.ContainsAwait, m_Types = typeScript ? new TypeScriptFile() : null, m_LateFile = options.Late ? new LateFile(source, module.Name, module.Name, options) : null };
#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD
			c.m_Reload = reload ?? (runtime.HotReload ? new Reloading() : null);
#endif
			c.External(s_Meta);
			var links = new Dictionary<Variable, ModuleImport>();

			foreach (Statement s in program.Body)
				c.Declare(s, program.Scope, module, links);

#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD
			if (c.m_Reload != null)
			{
				c.m_Reload.Program = program;

				for (int k = 0; k < program.Scope.Count; k++)
					if (program.Scope.Variables[k].Kind != VariableKind.Import && program.Scope.Variables[k].Holder == null)
						c.CaptureOf(c.External(program.Scope.Variables[k]));
			}
#endif

			// The first call makes the functions and stops: in a cycle another module can call them before this one runs.
			c.m_Generator = c.Temporary();
			c.Prologue(program.Scope);

			foreach (Statement s in program.Body)
				if (IsNamelessFunction(s))
					c.Unless(s, () => c.DefaultFunction((ExportDefaultDeclaration)s));

			c.Emit(Op.StartGenerator, 1, 0, 0);

			if (c.m_IsAsync)
				c.Emit(Op.StartAsync, 0, 0, 0);

			int start = c.Here;
			c.Statements(program.Body, c.ModuleStatement);

			c.Emit(c.m_IsAsync ? Op.AsyncReturn : Op.Ret, ~c.Constant(Value.Undefined), 0, 0);

			if (c.m_IsAsync)
			{
				int failed = c.Temporary();
				c.m_Handlers.Add(new Handler { From = start, To = c.Here, Target = c.Here, Register = failed });
				c.Emit(Op.AsyncFail, failed, 0, 0);
			}

			if (c.m_Refused != null)
				return c.m_Refused;

			FunctionCode code = c.Finish(module.Name, 0, false);
			SetSource(code, source, module.Name);
			code.IsTop = true;
			module.Code = code;

			if (code.Debug != null && reload == null)
				runtime.Debugger.Loaded(code);

			LetGoOfTree(code);

			if (options.Room != null)
				runtime.GiveBack(options.Room);

			options.Room = null;
			module.Cells = new ModuleImport[c.m_Captured.Count];

			for (int k = 0; k < module.Cells.Length; k++)
			{
				ModuleImport link;

				// A variable of the module itself is its own export; the linker makes the cell.
				if (!links.TryGetValue(c.m_Captured[k], out link))
					link = new ModuleImport { Own = c.m_Captured[k].Name, IsMeta = c.m_Captured[k] == s_Meta, StartsEmpty = c.m_Captured[k].Kind == VariableKind.Var || c.m_Captured[k].Kind == VariableKind.Function };

				module.Cells[k] = link;
			}

			// TypeScript drops an import that no code uses: it can be a type. In JavaScript it has to exist.
			if (!typeScript)
				foreach (ModuleImport link in links.Values)
					module.Checks.Add(link);

			return null;
		}

		Variable External(Variable v)
		{
			v.Captured = true;
			v.IsExternal = true;
			return v;
		}

		static string NameOf(Node n) { return n.Kind == NodeKind.StringLiteral ? ((StringLiteral)n).Value : ((Identifier)n).Name; }

		static string TypeOf(ImportAttribute[] attributes, Module module)
		{
			string type = null;

			foreach (ImportAttribute a in attributes ?? new ImportAttribute[0])
			{
				if (NameOf(a.Key) != "type")
					throw new JsError(module.Name + ": SyntaxError: Import attribute '" + NameOf(a.Key) + "' is not supported");

				type = a.Value.Value;
			}

			return type;
		}

		// What it imports and exports, before any of it is compiled.
		void Declare(Statement s, Scope scope, Module module, Dictionary<Variable, ModuleImport> links)
		{
			switch (s.Kind)
			{
				case NodeKind.ImportDeclaration:
					{
						var i = (ImportDeclaration)s;

						if (m_Types != null && ImportsTypesOnly(i, scope))
							break;

						int from = module.Request(i.Source.Value, TypeOf(i.Attributes, module));

						foreach (ModuleSpecifier one in i.Specifiers ?? new ModuleSpecifier[0])
						{
							Variable v = ((Identifier)one.Local).Variable;
							External(v);
							links[v] = new ModuleImport { From = from, Name = one.Kind == NodeKind.ImportNamespaceSpecifier ? null : one.Kind == NodeKind.ImportDefaultSpecifier ? "default" : NameOf(one.Imported ?? one.Local), At = one.Start };
						}
					}
					break;
				case NodeKind.ExportNamedDeclaration:
					{
						var e = (ExportNamedDeclaration)s;
						int from = e.Source != null ? module.Request(e.Source.Value, TypeOf(e.Attributes, module)) : -1;

						if (e.Declaration != null)
							foreach (Identifier id in Declared(e.Declaration))
								module.Exports[id.Name] = OwnExport(External(id.Variable));

						foreach (ModuleSpecifier one in e.Specifiers ?? new ModuleSpecifier[0])
						{
							string local = NameOf(one.Local), name = NameOf(one.Exported ?? one.Local);

							if (from >= 0)
							{
								module.Exports[name] = new ModuleImport { From = from, Name = local };
								continue;
							}

							Variable v = scope.FindHere(local);
							ModuleImport link;

							if (v == null && m_Types != null)
								continue; // a type: the parser asked

							if (v == null)
								Refuse("Export '" + local + "' is not defined in module", one.Start, m_Source, module.Name);

							module.Exports[name] = links.TryGetValue(v, out link) ? link : OwnExport(External(v));
						}
					}
					break;
				case NodeKind.ExportAllDeclaration:
					{
						var e = (ExportAllDeclaration)s;
						int from = module.Request(e.Source.Value, TypeOf(e.Attributes, module));

						if (e.Exported != null)
							module.Exports[NameOf(e.Exported)] = new ModuleImport { From = from };
						else
							module.Stars.Add(from);
					}
					break;
				case NodeKind.TSImportEqualsDeclaration:
					if (((TSImportEqualsDeclaration)s).Export && !((TSImportEqualsDeclaration)s).IsType)
						module.Exports[((TSImportEqualsDeclaration)s).Id.Name] = OwnExport(External(((TSImportEqualsDeclaration)s).Id.Variable));

					break;
				case NodeKind.ExportDefaultDeclaration:
					if (!((ExportDefaultDeclaration)s).IsType)
					{
						Identifier id = DefaultName((ExportDefaultDeclaration)s);
						module.Exports["default"] = OwnExport(id != null ? External(id.Variable) : External(m_Default));
					}
					break;
			}
		}

		readonly Variable m_Default = new Variable { Name = "default", Kind = VariableKind.Const };

		ModuleImport OwnExport(Variable v)
		{
			CaptureOf(v); // so that it has a cell although no code may use it
			return new ModuleImport { From = -1, Own = v.Name };
		}

		// The name of an exported function or class that is a declaration.
		static Identifier DefaultName(ExportDefaultDeclaration e)
		{
			Expression d = e.Declaration;
			return d.Kind == NodeKind.FunctionDeclaration ? ((FunctionNode)d).Id : d.Kind == NodeKind.ClassDeclaration ? ((ClassNode)d).Id : null;
		}

		public static string[] NamesIn(Node n)
		{
			var all = new List<Identifier>();

			if (n is Statement)
				all = Declared((Statement)n);
			else
				Names(n, all);

			return all.ConvertAll(id => id.Name).ToArray();
		}

		static List<Identifier> Declared(Statement s)
		{
			var all = new List<Identifier>();

			switch (s.Kind)
			{
				case NodeKind.VariableDeclaration:
					foreach (VariableDeclarator d in ((VariableDeclaration)s).Declarations)
						Names(d.Id, all);

					break;
				case NodeKind.DeclarationStatement:
					{
						Expression d = ((DeclarationStatement)s).Declaration;
						all.Add(d is ClassNode ? ((ClassNode)d).Id : ((FunctionNode)d).Id);
					}
					break;
				case NodeKind.TSEnumDeclaration:
					all.Add(((TSEnumDeclaration)s).Id);
					break;
				case NodeKind.TSModuleDeclaration:
					all.Add(((TSModuleDeclaration)s).Id);
					break;
			}

			return all;
		}

		static void Names(Node pattern, List<Identifier> all)
		{
			switch (pattern == null ? NodeKind.Error : pattern.Kind)
			{
				case NodeKind.Identifier:
					all.Add((Identifier)pattern);
					break;
				case NodeKind.AssignmentPattern:
					Names(((AssignmentPattern)pattern).Left, all);
					break;
				case NodeKind.RestElement:
					Names(((SpreadElement)pattern).Argument, all);
					break;
				case NodeKind.Property:
					Names(((Property)pattern).Value, all);
					break;
				case NodeKind.ArrayPattern:
					foreach (Node n in ((ArrayPattern)pattern).Elements)
						Names(n, all);

					break;
				case NodeKind.ObjectPattern:
					foreach (Node n in ((ObjectPattern)pattern).Properties)
						Names(n, all);

					break;
			}
		}

		void ModuleStatement(Statement s) { Unless(s, () => RunStatement(s)); }

		// export default function () { }
		static bool IsNamelessFunction(Statement s)
		{
			return s.Kind == NodeKind.ExportDefaultDeclaration && !((ExportDefaultDeclaration)s).IsType && ((ExportDefaultDeclaration)s).Declaration.Kind == NodeKind.FunctionDeclaration && DefaultName((ExportDefaultDeclaration)s) == null;
		}

		void DefaultFunction(ExportDefaultDeclaration s)
		{
			int save = m_Next, value = Temporary();
			Note(s.Start);
			Emit(Op.Closure, value, Function((FunctionNode)s.Declaration, "default"), 0);
			WriteVariable(m_Default, value, true);
			m_Next = save;
		}

		// A new text of a module jumps over what is as before.
		void Unless(Statement s, System.Action run)
		{
			int kept = m_Reload != null && m_Reload.Skips.Contains(s.Start) ? Emit(Op.Jmp, 0, 0, 0) : -1;
			run();

			if (kept >= 0)
				Patch(kept, Here);
		}

		void RunStatement(Statement s)
		{
			switch (s.Kind)
			{
				case NodeKind.ImportDeclaration:
				case NodeKind.ExportAllDeclaration:
					break;
				case NodeKind.ExportNamedDeclaration:
					if (((ExportNamedDeclaration)s).Declaration != null)
						Statement(((ExportNamedDeclaration)s).Declaration);

					break;
				case NodeKind.ExportDefaultDeclaration:
					if (!((ExportDefaultDeclaration)s).IsType && !IsNamelessFunction(s))
					{
						Expression d = ((ExportDefaultDeclaration)s).Declaration;
						Identifier id = DefaultName((ExportDefaultDeclaration)s);

						if (id != null)
						{
							Statement(new DeclarationStatement(d));
							break;
						}

						int save = m_Next, value;
						Note(s.Start);

						if (d is FunctionNode)
							Emit(Op.Closure, value = Temporary(), Function((FunctionNode)d, ((FunctionNode)d).Id != null ? ((FunctionNode)d).Id.Name : "default"), 0);
						else if (d is ClassNode)
							Class((ClassNode)d, ((ClassNode)d).Id != null ? ((ClassNode)d).Id.Name : "default", value = Temporary());
						else
							value = Operand(d);

						WriteVariable(m_Default, value, true);
						m_Next = save;
					}
					break;
				default:
					Statement(s);
					break;
			}
		}
	}
}
