#if UNITY_EDITOR || !UNITY_5_3_OR_NEWER // a finished game has its files already
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using JsEngine.Parsing;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("JsEngine.Editor")] // the importer of Unity asks for a file

namespace JsEngine
{
	public sealed partial class JsPackages
	{
		/// <summary>
		/// The files of packages that these scripts reach, with their text: all that a game needs of a node_modules, for <c>new JsPackages(files.ContainsKey, path => files[path])</c>.
		/// Nothing runs. It follows import, and import() and require() with a text in quotes; not the half of an <c>if</c> at the top of a file that <see cref="NodeEnv"/> rules out.
		/// </summary>
		/// <param name="engine">One that has run nothing, with the libraries and the ModuleLoader of the game and this <see cref="Library"/>.</param>
		/// <param name="scripts">What the game gives to <see cref="Engine.Import"/>.</param>
		/// <param name="mistakes">Gets a line for each import that finds nothing and each file with a mistake in its syntax.</param>
		public IDictionary<string, string> Collect(Engine engine, IEnumerable<string> scripts, ICollection<string> mistakes)
		{
			if (engine == null || scripts == null || mistakes == null)
				throw new ArgumentNullException(engine == null ? nameof(engine) : scripts == null ? nameof(scripts) : nameof(mistakes));

			Runtime r = engine.Used;
			var own = r.ModuleLoader != null ? r.ModuleLoader.Target as PackageLoader : null;
			var files = new SortedDictionary<string, string>(StringComparer.Ordinal);

			// What is asked for and there is needed, also to find the same file again.
			Func<string, bool> exists = path =>
			{
				bool isThere = m_Exists(path);

				if (isThere && !files.ContainsKey(path))
					files.Add(path, m_Read(path));

				return isThere;
			};

			new PackageCollector(r, new PackageLoader(r, new PackageFiles(r, exists, path => files[path], Conditions), own != null ? own.Host : r.ModuleLoader), NodeEnv, mistakes).Follow(scripts);
			return files;
		}
	}

	sealed class PackageCollector
	{
		// Each comment can be read in one way only, is not tried again and is short: else a file of comments has no end.
		const string Space = @"(?>(?:\s|/\*(?>(?:[^*]|\*(?!/)){0,1000})\*/)*)", InQuotes = Space + @"\(" + Space + @"(['""`])((?:(?!\1)[^\\\n])+)\1" + Space + @"[,)]";
		static readonly Regex s_Import = new Regex(@"(?<![\w$.])import" + InQuotes, RegexOptions.Singleline), s_Require = new Regex(@"\G(?:" + Space + @"\." + Space + "resolve)?" + InQuotes, RegexOptions.Singleline);

		readonly Runtime m_Runtime;
		readonly PackageLoader m_Loader;
		readonly string m_NodeEnv;
		readonly ICollection<string> m_Mistakes;
		readonly List<ModuleSource> m_Open = new List<ModuleSource>();
		readonly HashSet<string> m_Known = new HashSet<string>();

		public PackageCollector(Runtime runtime, PackageLoader loader, string nodeEnv, ICollection<string> mistakes)
		{
			m_Runtime = runtime;
			m_Loader = loader;
			m_NodeEnv = nodeEnv ?? "";
			m_Mistakes = mistakes;
		}

		public void Follow(IEnumerable<string> scripts)
		{
			foreach (string script in scripts)
				Add(script, "", true);

			for (int k = 0; k < m_Open.Count; k++)
			{
				ModuleSource file = m_Open[k];
				m_Open[k] = null;

				if (file.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
					continue;

				try
				{
					if (file.Body != null)
						FollowRequires(file);
					else
					{
						var module = new Module { Name = file.Name };
						Compiler.CompileModule(m_Runtime, module, file.Text, file.IsTypeScript);

						foreach (string specifier in module.Requests)
							Add(specifier, file.Name, true);
					}
				}
				catch (JsError e)
				{
					m_Mistakes.Add(e.Message);
					continue; // it cannot run, so what it would import is not needed
				}
				catch (NotSupportedException e)
				{
					m_Mistakes.Add(e.Message + " (" + file.Name + ")");
				}

				foreach (Match m in s_Import.Matches(file.Text))
					Add(m.Groups[2].Value, file.Name, false);
			}
		}

		// isNeeded: without it the importer cannot run. Else the text can be a comment, or a package does without it.
		void Add(string specifier, string importer, bool isNeeded)
		{
			ModuleSource source = m_Loader.Load(specifier, importer);

			if (source != null && source.Mistake == null)
				Add(source);
			else if (isNeeded)
				m_Mistakes.Add(source != null ? source.Mistake : "Cannot find module '" + specifier + "'" + (importer.Length > 0 ? " imported from " + importer : ""));
		}

		void Add(ModuleSource source)
		{
			if (m_Known.Add(source.Name))
				m_Open.Add(source);
		}

		void FollowRequires(ModuleSource file)
		{
			ParseError error;
			ParserOptions options = Compiler.OptionsFor(m_Runtime, file.Name, false);
			options.Parameters = CommonJs.Parameters;
			Program program = Parser.Parse(file.Text, options, out error);

			if (program == null)
			{
				m_Mistakes.Add(file.Name + ":" + error.Line + ":" + error.Column + ": " + error.Message);
				return;
			}

			var whole = (FunctionNode)((ExpressionStatement)program.Body[0]).Expression;
			var dead = new List<Node>();
			FindDead(((BlockStatement)whole.Body).Body, dead);

			for (int k = 0; k < program.UseCount; k++)
			{
				Identifier use = program.Uses[k];

				if (use.Name != "require" || use.Variable == null || use.Variable.Scope != whole.Scope || use.Variable.Kind != VariableKind.Parameter || dead.Exists(n => use.Start >= n.Start && use.End <= n.End))
					continue;

				Match m = s_Require.Match(file.Text, use.End);
				string path = m.Success ? m_Loader.Files.Find(m.Groups[2].Value, file.Name, true) : null;

				if (path != null)
					Add(m_Loader.SourceOf(path));
			}
		}

		// if (process.env.NODE_ENV === "production") module.exports = require("./production.js"); else ..
		void FindDead(Statement[] body, List<Node> dead)
		{
			foreach (Statement s in body)
			{
				var block = s as BlockStatement;
				var choice = s as IfStatement;

				if (block != null)
					FindDead(block.Body, dead);

				if (choice == null)
					continue;

				bool? holds = Holds(choice.Test);

				if (holds == false)
					dead.Add(choice.Consequent);
				else if (holds == true && choice.Alternate != null)
					dead.Add(choice.Alternate);

				if (holds != false)
					FindDead(new[] { choice.Consequent }, dead);

				if (holds != true && choice.Alternate != null)
					FindDead(new[] { choice.Alternate }, dead);
			}
		}

		// Null: nobody knows before it runs.
		bool? Holds(Expression test)
		{
			var not = test as UnaryExpression;

			if (not != null && not.Operator == Operator.Not)
				return !Holds(not.Argument);

			var compare = test as BinaryExpression;

			if (compare == null)
				return null;

			var text = (compare.Left as StringLiteral) ?? compare.Right as StringLiteral;
			var asked = (compare.Left as MemberExpression) ?? compare.Right as MemberExpression;
			var env = asked != null && asked.Name == "NODE_ENV" ? asked.Object as MemberExpression : null;
			var process = env != null && env.Name == "env" ? env.Object as Identifier : null;

			if (text == null || process == null || process.Name != "process" || process.Variable != null)
				return null;

			switch (compare.Operator)
			{
				case Operator.Equal: case Operator.StrictEqual: return text.Value == m_NodeEnv;
				case Operator.NotEqual: case Operator.StrictNotEqual: return text.Value != m_NodeEnv;
				default: return null;
			}
		}
	}
}
#endif
