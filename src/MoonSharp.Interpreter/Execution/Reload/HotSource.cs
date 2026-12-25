#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || MOONSHARP_HOT_RELOAD // see NoReload.cs
using System.Collections.Generic;
using System.Text;
using MoonSharp.Interpreter.DataStructs;
using MoonSharp.Interpreter.Execution.VM;
using MoonSharp.Interpreter.Tree;
using MoonSharp.Interpreter.Tree.Expressions;
using MoonSharp.Interpreter.Tree.Statements;

namespace MoonSharp.Interpreter.Execution.Reload
{
	/// <summary>A function of a text.</summary>
	internal sealed class HotFunction
	{
		public HotSource Source;
		public HotFunction Parent; // null when it stands at the top
		public string Name; // as the text writes it, "Enemy.hit", or null
		public int From, To; // its tokens, from the '(' on
		// What it was in the text before, and what it is in the text after.
		public HotFunction Old, Next;
		public HotSource PairedIn; // the text after, that found what this has become
		public readonly List<HotFunction> Functions = new List<HotFunction>(); // right inside it
		public bool Changed; // its own text, without that of the functions in it

		public RegisterProto Code;
		public int Address;
		public SymbolRef[] Upvalues; // what each is in the function around it

		public int Line { get { return Source.Tokens[From].FromLine; } }

		public HotFunction Newest
		{
			get
			{
				HotFunction f = this;

				while (f.Next != null)
					f = f.Next;

				return f;
			}
		}

		/// <summary>
		/// The name of the variable at the top of the file that an upvalue is, as HotSource.Cells has it, or null for a variable of a
		/// function or a block.
		/// </summary>
		public string CellOf(int upvalue)
		{
			HotFunction f = this;
			SymbolRef symbol = Upvalues[upvalue];

			for (; f.Parent != null && symbol.i_Type == SymbolRefType.Upvalue; f = f.Parent)
				symbol = f.Parent.Upvalues[symbol.i_Index];

			return symbol.i_Type == SymbolRefType.Upvalue ? Source.Cells[symbol.i_Index] : null;
		}
	}

	/// <summary>A place that a statement writes to: a variable, or a field of one whose keys are all written out.</summary>
	internal sealed class HotTarget
	{
		public string Cell; // of a variable at the top, or null for a global
		public string Variable;
		public DynValue[] Keys;
		public string Path; // "Enemy.range"; null when a key is no name
	}

	/// <summary>A field of a table that is written out.</summary>
	internal sealed class HotField
	{
		public string Name; // the same for the same key
		public DynValue Constant; // the key, or null when it is computed
		public Expression Key, Value;
		public string Identifier; // the key, when it is a string
		public int From, To; // the tokens of the value
		public HotTable Table; // when the value is a table that is written out
		public bool Many; // all the values of a call, or '...'
	}

	internal sealed class HotTable
	{
		public readonly List<HotField> Fields = new List<HotField>();

		/// <summary>Lets go of the syntax tree. A later text asks for the names, and for keys that are constants.</summary>
		public void Release()
		{
			foreach (HotField f in Fields)
			{
				f.Value = null;

				if (f.Table != null)
					f.Table.Release();
			}
		}

		public HotField Find(string name)
		{
			foreach (HotField f in Fields)
				if (f.Name == name)
					return f;

			return null;
		}
	}

	/// <summary>A field that a reload can set in a table that is there.</summary>
	internal sealed class HotStep
	{
		public readonly List<Expression> Keys = new List<Expression>();
		public string Path;
		public string Identifier;
		public Expression Value;
		public bool Changed; // else it is set only when it is computed from something that changed
		public int From, To;
		public bool OfMetatable, IsMetatable;
	}

	/// <summary>A statement at the top of a text.</summary>
	internal sealed class HotStatement
	{
		public Statement Statement;
		public int From, To;
		public string Key; // what it is for: the same for the same variable or field
		public bool HasTarget; // Key names one
		public readonly List<HotTarget> Targets = new List<HotTarget>();
		public HotTable Table, Metatable; // 'x = { ... }', 'x = setmetatable({ ... }, { ... })'
		public Expression MetatableValue;
		public int MetatableFrom, MetatableTo;
		public HotStatement Old;
		public bool Same; // but for the bodies of functions
		public List<HotStep> Steps; // null when the table cannot be filled in place
		public bool Found; // the text after this one has it too
		public bool IsReturn, IsLocal, DefinesGlobals;
		public readonly List<HotFunction> Functions = new List<HotFunction>(); // right inside it
		public HotFunction Function; // the one that a target gets: 'function a.b()', 'a.b = function()'
		public bool Computed; // has a value that calls nothing, and nothing else sets the target
	}

	/// <summary>
	/// A text that can be exchanged while the script lives: its tokens, the statements at its top, its functions, and how they follow from
	/// those of the text before. docs/script-reload.md has the rules.
	/// </summary>
	internal sealed class HotSource
	{
		// The first upvalues of a chunk: _ENV, and what the code that this class adds calls.
		internal const int Keep = 1, Run = 2, Field = 3, Set = 4, FirstCell = 5;

		public readonly HotFile File;
		public string Text { get; private set; }
		public HotSource Before { get; private set; }
		public GrowingArray<Token> Tokens;
		public readonly List<HotStatement> Statements = new List<HotStatement>();
		public readonly List<HotFunction> Functions = new List<HotFunction>();
		public readonly List<string> Cells = new List<string>(); // "speed#1", by the index of the upvalue
		public readonly HotFunction Main; // the chunk
		public ByteCode Chunk;
		public readonly List<string> Notes = new List<string>();
		/// <summary>Why this text cannot be exchanged, or null.</summary>
		public string Refused;

		// How often the text assigns to a variable, and to a field under ".name".
		readonly Dictionary<string, int> m_Assigned = new Dictionary<string, int>();
		// While the text is loaded.
		List<SymbolRef> m_CellSymbols = new List<SymbolRef>();
		readonly Dictionary<string, int> m_Defined = new Dictionary<string, int>();
		Dictionary<FunctionDefinitionExpression, HotFunction> m_Definitions = new Dictionary<FunctionDefinitionExpression, HotFunction>();
		List<HotFunction> m_Compiled = new List<HotFunction>();
		List<int> m_Addresses = new List<int>();
		readonly List<HotFunction> m_Outermost = new List<HotFunction>(); // of the statement that is parsed
		int[] m_FunctionEnds; // for the first token of a function, the one after its last

		public HotSource(HotFile file, string text, HotSource before)
		{
			File = file;
			Text = text;
			Before = before;
			Main = new HotFunction() { Source = this, Upvalues = NoItems<SymbolRef>.Array };

			foreach (string name in new[] { WellKnownSymbols.ENV, "(keep)", "(run)", "(field)", "(set)" })
				Cells.Add(name);
		}

		// ---- what the parser says ----

		public int At
		{
			get { return Tokens.Count - 1; }
		}

		/// <summary>A local at the top becomes a variable around the chunk.</summary>
		public void Define(SymbolRef symbol)
		{
			int number;
			m_Defined.TryGetValue(symbol.i_Name, out number);
			m_Defined[symbol.i_Name] = ++number;
			symbol.i_Type = SymbolRefType.Upvalue;
			m_CellSymbols.Add(symbol);
			Cells.Add(symbol.i_Name + "#" + number.ToString());
		}

		public void Assigned(Expression target)
		{
			string name = null;

			if (target is SymbolRefExpression)
				name = ((SymbolRefExpression)target).m_VarName;
			else if (target is IndexExpression && RegisterCompiler.IsFieldName((IndexExpression)target))
				name = "." + RegisterCompiler.FieldName((IndexExpression)target);

			if (name != null)
			{
				int count;
				m_Assigned.TryGetValue(name, out count);
				m_Assigned[name] = count + 1;
			}
		}

		public void Function(FunctionDefinitionExpression definition, int from)
		{
			HotFunction f = new HotFunction() { Source = this, From = from, To = At, Name = NameBefore(from) };
			m_Definitions.Add(definition, f);

			// Those inside it are complete already.
			while (m_Outermost.Count > 0 && m_Outermost[m_Outermost.Count - 1].From > from)
			{
				HotFunction inner = m_Outermost[m_Outermost.Count - 1];
				inner.Parent = f;
				f.Functions.Insert(0, inner);
				m_Outermost.RemoveAt(m_Outermost.Count - 1);
			}

			m_Outermost.Add(f);
			Functions.Add(f);
		}

		// 'function a.b:c(', 'local function f(', 'a.b = function(', '{ b = function('
		string NameBefore(int at)
		{
			at--;

			if (at >= 1 && Tokens[at].Type == TokenType.Function && Tokens[at - 1].Type == TokenType.Op_Assignment)
				at -= 2;

			if (at < 0 || Tokens[at].Type != TokenType.Name)
				return null;

			int first = at;

			while (first >= 2 && (Tokens[first - 1].Type == TokenType.Dot || Tokens[first - 1].Type == TokenType.Colon) && Tokens[first - 2].Type == TokenType.Name)
				first -= 2;

			StringBuilder name = new StringBuilder(Tokens[first].Text);

			for (int k = first + 2; k <= at; k += 2)
				name.Append('.').Append(Tokens[k].Text);

			return name.ToString();
		}

		public void Add(ScriptLoadingContext lcontext, Statement s, int from)
		{
			if (s is LabelStatement)
				Refused = "a label at the top of the file";
			else if (s is AssignmentStatement && ((AssignmentStatement)s).m_IsLocal && HasClose((AssignmentStatement)s))
				Refused = "a <close> variable at the top of the file";

			HotStatement statement = new HotStatement() { Statement = s, From = from, To = At };
			statement.Functions.AddRange(m_Outermost);
			m_Outermost.Clear();
			Statements.Add(statement);
			ReturnStatement r = s as ReturnStatement;

			// The value of the file is what its next text fills or replaces.
			if (r != null && r.m_Expression != null)
				r.m_Expression = new ExprListExpression(new Expression[] { Call(lcontext, r.m_Ref, Keep, ((ExprListExpression)r.m_Expression).Expressions) }, lcontext);
		}

		static bool HasClose(AssignmentStatement s)
		{
			foreach (IVariable v in s.m_LValues)
				if (((SymbolRefExpression)v).ToClose)
					return true;

			return false;
		}

		static FunctionCallExpression Call(ScriptLoadingContext lcontext, Debugging.SourceRef place, int cell, params Expression[] arguments)
		{
			return new FunctionCallExpression(lcontext, new SymbolRefExpression(lcontext, SymbolRef.Upvalue("(reload)", cell)), arguments, place);
		}

		/// <summary>The top of the file is parsed: the statements to compile.</summary>
		public Statement[] End(ScriptLoadingContext lcontext)
		{
			m_FunctionEnds = new int[Tokens.Count + 1];

			NumberVariables();

			foreach (HotFunction f in Functions)
				m_FunctionEnds[f.From] = f.To;

			foreach (HotStatement s in Statements)
				Describe(s);

			if (Before != null)
				Compare();

			var code = new List<Statement>();

			for (int k = 0; k < Statements.Count; k++)
			{
				HotStatement s = Statements[k];

				if (Before == null || s.Statement is EmptyStatement || s.Statement.Place == null)
				{
					code.Add(s.Statement);
					continue;
				}

				Expression number = Number(lcontext, k);
				code.Add(new IfStatement(lcontext, Call(lcontext, s.Statement.Place, Run, number), new CompositeStatement(lcontext, s.Statement), s.Statement.Place));

				for (int j = 0; s.Steps != null && j < s.Steps.Count; j++)
				{
					HotStep step = s.Steps[j];
					var arguments = new List<Expression>() { number, Number(lcontext, j), new AdjustmentExpression(lcontext, step.Value) };
					arguments.AddRange(step.Keys);
					code.Add(new IfStatement(lcontext, Call(lcontext, s.Statement.Place, Field, number, Number(lcontext, j)),
						new CompositeStatement(lcontext, new FunctionCallStatement(lcontext, Call(lcontext, s.Statement.Place, Set, arguments.ToArray()))),
						s.Statement.Place));
				}
			}

			return code.ToArray();
		}

		/// <summary>Again when the chunk's scope has ended, which gives each local a register.</summary>
		public void NumberVariables()
		{
			for (int k = 0; k < m_CellSymbols.Count; k++)
				m_CellSymbols[k].i_Index = FirstCell + k;
		}

		static Expression Number(ScriptLoadingContext lcontext, int number)
		{
			return new LiteralExpression(lcontext, DynValue.NewNumber(number));
		}

		/// <summary>The compiler has met a function, more than once when a statement and a step have it.</summary>
		public void Compiled(FunctionDefinitionExpression definition, int address)
		{
			HotFunction f = m_Definitions[definition];
			f.Upvalues = f.Upvalues ?? definition.Upvalues();
			m_Compiled.Add(f);
			m_Addresses.Add(address);
		}

		/// <summary>The text is compiled: its functions get their code, and nothing holds the syntax tree any more.</summary>
		public void Compiled(ByteCode chunk, int address)
		{
			Chunk = chunk;
			Main.Address = address;
			Main.Code = chunk.RegisterCodeAt(address);
			File.Functions[Main.Code] = Main;

			for (int k = 0; k < m_Compiled.Count; k++)
			{
				HotFunction f = m_Compiled[k];
				f.Address = m_Addresses[k];
				f.Code = chunk.RegisterCodeAt(f.Address);
				File.Functions[f.Code] = f;
			}

			m_Definitions = null;
			m_Compiled = null;
			m_Addresses = null;
			m_CellSymbols = null;

			foreach (HotStatement s in Statements)
			{
				s.Statement = null;
				s.MetatableValue = null;

				if (s.Table != null)
					s.Table.Release();

				if (s.Metatable != null)
					s.Metatable.Release();

				for (int k = 0; s.Steps != null && k < s.Steps.Count; k++)
				{
					s.Steps[k].Value = null;
					s.Steps[k].Keys.Clear();
				}
			}
		}

		/// <summary>
		/// The text after this one is in its place. Of this one stays what a function needs that still has its code.
		/// </summary>
		public void LetGo()
		{
			Text = null;
			Tokens = null;
			Chunk = null;
			Statements.Clear();
			Functions.Clear();
			m_FunctionEnds = null;
		}

		/// <summary>A reload has ended: nothing compares with the text before any more.</summary>
		public void Settle()
		{
			Before.LetGo();
			Before = null;
			Notes.Clear();
		}

		// ---- the statements ----

		void Describe(HotStatement s)
		{
			AssignmentStatement assignment = s.Statement as AssignmentStatement;
			FunctionDefinitionStatement function = s.Statement as FunctionDefinitionStatement;
			GlobalStatement global = s.Statement as GlobalStatement;
			Expression value = null;
			int at = -1; // where the value starts

			if (assignment != null && !assignment.m_CompoundOperator.HasValue)
			{
				foreach (IVariable v in assignment.m_LValues)
					s.Targets.Add(TargetOf((Expression)v));

				if (assignment.m_LValues.Length == 1 && assignment.m_RValues.Length == 1)
				{
					value = assignment.m_RValues[0];

					for (at = s.From; at < s.To && Tokens[at].Type != TokenType.Op_Assignment; at++)
						;

					at++;
				}
			}
			else if (function != null)
			{
				s.Targets.Add(TargetOf(function));
			}
			else if (global != null)
			{
				foreach (SymbolRef name in global.m_Names)
					s.Targets.Add(new HotTarget() { Variable = name.i_Name, Keys = new DynValue[0], Path = name.i_Name });
			}
			else if (s.Statement is ReturnStatement && ((ReturnStatement)s.Statement).m_Expression != null)
			{
				Expression[] values = ((FunctionCallExpression)((ExprListExpression)((ReturnStatement)s.Statement).m_Expression).Expressions[0]).m_Arguments;
				value = values.Length == 1 ? values[0] : null;
				at = s.From + 1;
			}

			s.IsReturn = s.Statement is ReturnStatement;
			s.IsLocal = (assignment != null && assignment.m_IsLocal) || (function != null && function.m_Local);
			s.DefinesGlobals = global != null;
			s.HasTarget = s.Targets.Count > 0 || s.IsReturn;

			if (function != null || (global != null && global.m_Function != null) || value is FunctionDefinitionExpression)
				s.Function = s.Functions[0];

			foreach (HotTarget t in s.Targets)
				s.HasTarget &= t != null && t.Path != null;

			var key = new StringBuilder();

			if (s.IsReturn)
				key.Append("return");
			else if (s.HasTarget)
				foreach (HotTarget t in s.Targets)
					key.Append(t.Path).Append(',');
			else
				AppendText(key, s.From, s.To);

			s.Key = s.Statement is EmptyStatement || s.Statement.Place == null ? "" : key.ToString();

			if (value != null && (s.IsReturn || (s.HasTarget && s.Targets.Count == 1)))
				DescribeTable(s, RegisterCompiler.Unwrap(value), at);
		}

		HotTarget TargetOf(FunctionDefinitionStatement s)
		{
			HotTarget t = new HotTarget() { Variable = s.m_FuncSymbol.i_Name, Path = s.m_FuncSymbol.i_Name };
			var keys = new List<DynValue>();
			Root(t, s.m_FuncSymbol);

			if (s.m_TableAccessors != null)
				foreach (string name in s.m_TableAccessors)
					keys.Add(DynValue.NewString(name));

			if (s.m_MethodName != null)
				keys.Add(DynValue.NewString(s.m_MethodName));

			StringBuilder path = new StringBuilder(t.Path);

			foreach (DynValue key in keys)
				path.Append('.').Append(key.String);

			t.Path = path.ToString();
			t.Keys = keys.ToArray();
			return t;
		}

		void Root(HotTarget t, SymbolRef symbol)
		{
			if (symbol.i_Type != SymbolRefType.Global)
				t.Cell = Cells[symbol.i_Index];
		}

		// Null when a key is computed.
		HotTarget TargetOf(Expression e)
		{
			var keys = new List<DynValue>();

			for (; e is IndexExpression; e = RegisterCompiler.Unwrap(((IndexExpression)e).m_BaseExp))
			{
				IndexExpression index = (IndexExpression)e;
				LiteralExpression literal = index.m_IndexExp as LiteralExpression;

				if (index.m_Name == null && literal == null)
					return null;

				DynValue key = index.m_Name != null ? DynValue.NewString(index.m_Name) : literal.Value;
				keys.Add(key);
			}

			keys.Reverse();
			StringBuilder path = new StringBuilder();

			foreach (DynValue key in keys)
			{
				if (key.Type == DataType.String)
					path.Append('.').Append(key.String);
				else
					path.Append('[').Append(key.ToPrintString()).Append(']');
			}

			SymbolRefExpression variable = e as SymbolRefExpression;

			if (variable == null || variable.m_Ref.i_Type == SymbolRefType.Local)
				return null;

			HotTarget t = new HotTarget() { Variable = variable.m_Ref.i_Name, Keys = keys.ToArray(), Path = variable.m_Ref.i_Name + path };
			Root(t, variable.m_Ref);
			return t;
		}

		// The tokens from the '{' at 'at' on, or those of setmetatable({ ... }, ...).
		void DescribeTable(HotStatement s, Expression value, int at)
		{
			FunctionCallExpression call = value as FunctionCallExpression;

			if (value is TableConstructor)
			{
				s.Table = TableAt((TableConstructor)value, at, s.To);
				return;
			}

			SymbolRefExpression function = call != null ? call.m_Function as SymbolRefExpression : null;

			if (function == null || function.m_VarName != "setmetatable" || function.m_Ref.i_Type != SymbolRefType.Global || call.m_Arguments.Length != 2
				|| !(call.m_Arguments[0] is TableConstructor) || Tokens[at + 1].Type != TokenType.Brk_Open_Round)
				return;

			int end = EndOf(at + 2);
			s.MetatableFrom = end + 1;
			s.MetatableTo = EndOf(at + 1) - 1;

			if (Tokens[end].Type != TokenType.Comma || s.MetatableTo >= s.To || (s.Table = TableAt((TableConstructor)call.m_Arguments[0], at + 2, end)) == null)
				return;

			s.MetatableValue = call.m_Arguments[1];

			if (s.MetatableValue is TableConstructor)
				s.Metatable = TableAt((TableConstructor)s.MetatableValue, s.MetatableFrom, s.MetatableTo);
		}

		static bool Opens(TokenType type)
		{
			return type == TokenType.Brk_Open_Curly || type == TokenType.Brk_Open_Curly_Shared || type == TokenType.Brk_Open_Round || type == TokenType.Brk_Open_Square
				|| type == TokenType.String_InterpolatedPart;
		}

		static bool Closes(TokenType type)
		{
			return type == TokenType.Brk_Close_Curly || type == TokenType.Brk_Close_Round || type == TokenType.Brk_Close_Square;
		}

		// After the bracket that closes the one at 'at'.
		int EndOf(int at)
		{
			int depth = 0;

			for (; at < Tokens.Count; at = Next(at))
			{
				if (Opens(Tokens[at].Type))
					depth++;
				else if (Closes(Tokens[at].Type) && --depth == 0)
					return at + 1;
			}

			return at;
		}

		int Next(int at)
		{
			return m_FunctionEnds[at] != 0 ? m_FunctionEnds[at] : at + 1;
		}

		// Null when the tokens are not what they seem, or a key is there twice.
		HotTable TableAt(TableConstructor e, int from, int to)
		{
			TokenType open = Tokens[from].Type;

			if ((open != TokenType.Brk_Open_Curly && open != TokenType.Brk_Open_Curly_Shared) || EndOf(from) != to)
				return null;

			HotTable table = new HotTable();
			int positional = 0, named = 0, start = from + 1, depth = 0;

			for (int at = from + 1; at < to; at = Next(at))
			{
				TokenType type = Tokens[at].Type;
				bool ends = depth == 0 && (type == TokenType.Comma || type == TokenType.SemiColon || at == to - 1);

				if (Opens(type))
					depth++;
				else if (Closes(type))
					depth--;

				if (!ends)
					continue;

				if (at > start)
				{
					HotField f = new HotField() { From = start, To = at };

					if (Tokens[start].Type == TokenType.Brk_Open_Square)
						f.From = EndOf(start) + 1;
					else if (Tokens[start].Type == TokenType.Name && Tokens[start + 1].Type == TokenType.Op_Assignment)
						f.From = start + 2;

					if (f.From > start)
					{
						f.Key = e.m_Fields[named].Key;
						f.Value = e.m_Fields[named++].Value;
						f.Constant = f.Key is LiteralExpression ? ((LiteralExpression)f.Key).Value : null;
					}
					else
					{
						f.Value = e.m_PositionalValues[positional++];
						f.Constant = DynValue.NewNumber(positional);
						f.Many = positional == e.m_PositionalValues.Length && RegisterCompiler.IsMulti(f.Value);
					}

					if (f.Constant != null)
					{
						f.Identifier = f.Constant.Type == DataType.String ? f.Constant.String : null;
						f.Name = f.Constant.Type.ToString() + f.Constant.ToPrintString();
					}
					else
					{
						StringBuilder name = new StringBuilder("[");
						AppendText(name, start, f.From);
						f.Name = name.ToString();
					}

					if (table.Find(f.Name) != null)
						return null;

					if (RegisterCompiler.Unwrap(f.Value) is TableConstructor)
						f.Table = TableAt((TableConstructor)RegisterCompiler.Unwrap(f.Value), f.From, f.To);

					table.Fields.Add(f);
				}

				start = at + 1;
			}

			return table;
		}

		// ---- the text before ----

		// The tokens, with each function as one.
		void AppendText(StringBuilder text, int from, int to)
		{
			for (int at = from; at < to; at = Next(at))
			{
				if (m_FunctionEnds[at] != 0)
					text.Append("() ");
				else
					text.Append((int)Tokens[at].Type).Append(Tokens[at].Text).Append(' ');
			}
		}

		static bool IsSame(HotSource a, int fromA, int toA, HotSource b, int fromB, int toB, bool whole = false)
		{
			while (fromA < toA && fromB < toB)
			{
				bool function = !whole && a.m_FunctionEnds[fromA] != 0;

				if (function != (!whole && b.m_FunctionEnds[fromB] != 0))
					return false;

				if (!function && (a.Tokens[fromA].Type != b.Tokens[fromB].Type || a.Tokens[fromA].Text != b.Tokens[fromB].Text))
					return false;

				fromA = whole ? fromA + 1 : a.Next(fromA);
				fromB = whole ? fromB + 1 : b.Next(fromB);
			}

			return fromA == toA && fromB == toB;
		}

		void Compare()
		{
			var before = new Dictionary<string, List<HotStatement>>();

			foreach (HotStatement s in Before.Statements)
			{
				List<HotStatement> same;

				if (!before.TryGetValue(s.Key, out same))
					before.Add(s.Key, same = new List<HotStatement>());

				same.Add(s);
			}

			// Those with the same text first: 'x = 1 x = 2' can lose either.
			foreach (HotStatement s in Statements)
			{
				List<HotStatement> old;

				if (before.TryGetValue(s.Key, out old) && (s.Old = old.Find(o => IsSame(this, s.From, s.To, Before, o.From, o.To))) != null)
				{
					s.Same = true;
					old.Remove(s.Old);
				}
			}

			foreach (HotStatement s in Statements)
			{
				List<HotStatement> old;

				if (s.Old == null && before.TryGetValue(s.Key, out old) && old.Count > 0)
				{
					s.Old = old[0];
					old.RemoveAt(0);
				}

				if (s.Old != null)
				{
					Pair(new List<HotFunction>(s.Functions), new List<HotFunction>(s.Old.Functions));
					Compare(s);
				}

				if (s.Targets.Count == 1 && s.HasTarget && !s.IsReturn)
				{
					HotTarget t = s.Targets[0];
					s.Computed = !s.DefinesGlobals && s.Function == null && IsQuiet(s.From, s.To)
						&& Assignments(t.Keys.Length == 0 ? t.Variable : "." + t.Keys[t.Keys.Length - 1].ToPrintString()) <= (s.IsLocal ? 0 : 1);
				}
			}

			// A function that has gone from one statement to another.
			var left = new List<HotFunction>();
			var leftBefore = new List<HotFunction>();

			foreach (HotFunction f in Functions)
				if (f.Parent == null && f.Old == null)
					left.Add(f);

			foreach (HotFunction f in Before.Functions)
				if (f.Parent == null && f.PairedIn != this)
					leftBefore.Add(f);

			Pair(left, leftBefore, false);
		}

		int Assignments(string name)
		{
			int count;
			m_Assigned.TryGetValue(name, out count);
			return count;
		}

		void Pair(List<HotFunction> now, List<HotFunction> before, bool byPlace = true)
		{
			Pair(now, before, (a, b) => a.Name == b.Name && IsSame(this, a.From, a.To, Before, b.From, b.To, true), false);
			Pair(now, before, (a, b) => a.Name != null && a.Name == b.Name, true);
			Pair(now, before, (a, b) => IsSame(this, a.From, a.To, Before, b.From, b.To, true), false);

			if (byPlace)
				Pair(now, before, (a, b) => a.Name == null || b.Name == null || now.Count == 1, true);
		}

		// With 'all', only when as many of the one kind are there on both sides: else nobody knows which is which.
		void Pair(List<HotFunction> now, List<HotFunction> before, System.Func<HotFunction, HotFunction, bool> fits, bool all)
		{
			for (int k = 0; k < now.Count; k++)
			{
				HotFunction f = now[k];
				HotFunction old = before.Find(b => fits(f, b));

				if (old == null || (all && before.FindAll(b => fits(f, b)).Count != now.FindAll(a => fits(a, old)).Count))
					continue;

				now.RemoveAt(k--);
				before.Remove(old);
				old.PairedIn = this;
				f.Old = old;
				f.Changed = !IsSame(this, f.From + 1, f.To, Before, old.From + 1, old.To);
				Pair(new List<HotFunction>(f.Functions), new List<HotFunction>(old.Functions));
			}
		}

		// ---- the steps that fill a table ----

		void Compare(HotStatement s)
		{
			HotStatement old = s.Old;

			if (s.Table == null || old.Table == null)
				return;

			var steps = new List<HotStep>();
			string path = s.IsReturn ? null : s.Targets[0].Path;

			if ((s.MetatableValue != null) != (old.MetatableTo != 0) || !Compare(old.Table, s.Table, new List<Expression>(), path, false, steps))
				return;

			if (s.MetatableValue != null)
			{
				if (s.Metatable != null && old.Metatable != null)
				{
					if (!Compare(old.Metatable, s.Metatable, new List<Expression>(), null, true, steps))
						return;
				}
				else
				{
					steps.Add(new HotStep() { IsMetatable = true, Value = s.MetatableValue, From = s.MetatableFrom, To = s.MetatableTo,
						Changed = !IsSame(this, s.MetatableFrom, s.MetatableTo, Before, old.MetatableFrom, old.MetatableTo) });
				}
			}

			s.Steps = steps;
		}

		bool Compare(HotTable old, HotTable table, List<Expression> keys, string path, bool ofMetatable, List<HotStep> steps)
		{
			foreach (HotField f in table.Fields)
			{
				HotField before = old.Find(f.Name);
				string fieldPath = path != null && f.Identifier != null ? path + "." + f.Identifier : null;
				var fieldKeys = new List<Expression>(keys);
				fieldKeys.Add(f.Key ?? new LiteralExpression(null, f.Constant));

				if (before != null && before.Table != null && f.Table != null)
				{
					if (!Compare(before.Table, f.Table, fieldKeys, fieldPath, ofMetatable, steps))
						return false;

					continue;
				}

				bool same = before != null && IsSame(this, f.From, f.To, Before, before.From, before.To);

				if ((f.Many || (before != null && before.Many)) && !same)
					return false;

				if (same && (f.Many || !HasName(f.From, f.To)))
					continue;

				HotStep step = new HotStep() { Path = fieldPath, Identifier = f.Identifier, Value = f.Value, Changed = !same, From = f.From, To = f.To, OfMetatable = ofMetatable };
				step.Keys.AddRange(fieldKeys);
				steps.Add(step);
			}

			foreach (HotField f in old.Fields)
			{
				if (table.Find(f.Name) != null)
					continue;

				if (f.Many)
					return false;

				if (f.Constant == null)
				{
					Notes.Add(Before.LineOf(f.From) + "a field with a computed key is gone from the text: it stays in the table");
					continue;
				}

				HotStep step = new HotStep() { Path = path != null && f.Identifier != null ? path + "." + f.Identifier : null, Identifier = f.Identifier,
					Value = new LiteralExpression(null, DynValue.Nil), Changed = true, OfMetatable = ofMetatable };
				step.Keys.AddRange(keys);
				step.Keys.Add(new LiteralExpression(null, f.Constant));
				steps.Add(step);
			}

			return true;
		}

		// ---- what a piece of the text reads ----

		public string LineOf(int token)
		{
			return File.Name + ":" + Tokens[token].FromLine.ToString() + ": ";
		}

		bool HasName(int from, int to)
		{
			for (int at = from; at < to; at = Next(at))
				if (Tokens[at].Type == TokenType.Name && m_FunctionEnds[at] == 0)
					return true;

			return false;
		}

		/// <summary>Calls nothing, and makes no table and no function.</summary>
		public bool IsQuiet(int from, int to)
		{
			for (int at = from; at < to; at++)
			{
				TokenType type = Tokens[at].Type, before = at > from ? Tokens[at - 1].Type : TokenType.Eof;

				if (type == TokenType.Function || m_FunctionEnds[at] != 0 || type == TokenType.Brk_Open_Curly || type == TokenType.Brk_Open_Curly_Shared || type == TokenType.VarArgs
					|| type == TokenType.Colon)
					return false;

				bool afterValue = before == TokenType.Name || before == TokenType.Brk_Close_Round || before == TokenType.Brk_Close_Square || before == TokenType.String;

				if (afterValue && (type == TokenType.Brk_Open_Round || type == TokenType.String || type == TokenType.String_Long || type == TokenType.String_Interpolated
					|| type == TokenType.String_InterpolatedPart))
					return false;
			}

			return true;
		}

		/// <summary>Nothing else in the text sets a field of this name.</summary>
		public bool IsOnlySetHere(HotStep step)
		{
			return step.Identifier == null || Assignments("." + step.Identifier) == 0;
		}

		/// <summary>
		/// Whether the tokens name one of the variables or fields, "Enemy" or "Enemy.speed", outside of functions and not to set it.
		/// </summary>
		public bool Reads(int from, int to, List<string> paths)
		{
			if (paths.Count == 0)
				return false;

			for (int at = from; at < to; at = Next(at))
			{
				if (m_FunctionEnds[at] != 0 || Tokens[at].Type != TokenType.Name || (at > from && (Tokens[at - 1].Type == TokenType.Dot || Tokens[at - 1].Type == TokenType.Colon)))
					continue;

				string path = null;

				for (int k = at; k < to && Tokens[k].Type == TokenType.Name; k += 2)
				{
					path = path == null ? Tokens[k].Text : path + "." + Tokens[k].Text;
					TokenType after = k + 1 < to ? Tokens[k + 1].Type : TokenType.Eof;

					if (after != TokenType.Op_Assignment && (k + 1 >= m_FunctionEnds.Length || m_FunctionEnds[k + 1] == 0) && paths.Contains(path))
						return true;

					if (after != TokenType.Dot && after != TokenType.Colon)
						break;
				}
			}

			return false;
		}
	}
}
#endif
