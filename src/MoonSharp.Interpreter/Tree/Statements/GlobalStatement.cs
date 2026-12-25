using System.Collections.Generic;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Execution.VM;
using MoonSharp.Interpreter.Tree.Expressions;

namespace MoonSharp.Interpreter.Tree.Statements
{
	/// <summary>
	/// The global declarations of Lua 5.5: 'global x, y', 'global &lt;const&gt; *', 'global x = 1' and
	/// 'global function f'. A declaration changes how the names after it in its block are looked up
	/// (<see cref="BuildTimeScope.DeclareGlobal"/>); with a value it also defines the global, which has to be
	/// nil before.
	/// </summary>
	class GlobalStatement : Statement
	{
		internal List<SymbolRef> m_Names = new List<SymbolRef>();
		internal List<Expression> m_Values;
		internal FunctionDefinitionStatement m_Function;
		internal int[] Addresses; // for each name: of its load, its check and its store
		SourceRef m_Ref;

		/// <summary>
		/// Whether a statement starts with a global declaration: 'global' is a name unless an attribute, a
		/// name, '*' or 'function' follows it (lparser.c, statement, LUA_COMPAT_GLOBAL).
		/// </summary>
		internal static bool StartsAt(ScriptLoadingContext lcontext, Token current)
		{
			if (current.Type != TokenType.Name || current.Text != "global" || !lcontext.Script.Lua55)
				return false;

			TokenType next = lcontext.Lexer.PeekNext().Type;
			return next == TokenType.Op_LessThan || next == TokenType.Name || next == TokenType.Op_Mul || next == TokenType.Function;
		}

		public GlobalStatement(ScriptLoadingContext lcontext)
			: base(lcontext)
		{
			Token first = lcontext.Lexer.Current;
			lcontext.Lexer.Next();

			if (lcontext.Lexer.Current.Type == TokenType.Function)
			{
				Token name = lcontext.Lexer.PeekNext();

				// The function sees its own name as the global.
				if (name.Type == TokenType.Name)
					Declare(lcontext, name, false);

				m_Function = new FunctionDefinitionStatement(lcontext, false, default(Token));

				if (m_Function.AfterName != null)
					throw new SyntaxErrorException(name, "'(' expected near '{0}'", m_Function.AfterName);

				m_Names.Add(lcontext.Scope.Find(name));
				m_Ref = first.GetSourceRef(name);
			}
			else
			{
				string forAll = Attribute(lcontext);

				if (lcontext.Lexer.Current.Type == TokenType.Op_Mul)
				{
					lcontext.Scope.DeclareGlobal(null, forAll != null);
					m_Ref = first.GetSourceRef(lcontext.Lexer.Current);
					lcontext.Lexer.Next();
				}
				else
				{
					var names = new DataStructs.GrowingArray<Token>();
					var constant = new DataStructs.GrowingArray<bool>();

					while (true)
					{
						names.Add(CheckTokenType(lcontext, TokenType.Name));
						constant.Add((Attribute(lcontext) ?? forAll) != null);

						if (lcontext.Lexer.Current.Type != TokenType.Comma)
							break;

						lcontext.Lexer.Next();
					}

					m_Ref = first.GetSourceRef(names[names.Count - 1]);

					// The values are read before the names are declared, as those of a local statement are.
					if (lcontext.Lexer.Current.Type == TokenType.Op_Assignment)
					{
						lcontext.Lexer.Next();
						m_Values = Expression.ExprList(lcontext);
					}

					for (int i = 0; i < names.Count; i++)
					{
						Declare(lcontext, names[i], constant[i]);
						m_Names.Add(lcontext.Scope.Find(names[i]));
					}
				}
			}

			lcontext.Source.Refs.Add(m_Ref);
		}

		static string Attribute(ScriptLoadingContext lcontext)
		{
			Token at = lcontext.Lexer.Current;
			string attribute = AssignmentStatement.Attribute(lcontext);

			if (attribute == "close")
				throw new SyntaxErrorException(at, "global variables cannot be to-be-closed");

			return attribute;
		}

		static void Declare(ScriptLoadingContext lcontext, Token name, bool isConst)
		{
			// Every global is a field of _ENV, so _ENV itself cannot be one.
			if (name.Text == WellKnownSymbols.ENV)
				throw new SyntaxErrorException(name, "{0} is global when accessing variable '{0}'", name.Text);

			lcontext.Scope.DeclareGlobal(name.Text, isConst);
		}

		public override void Compile(ByteCode bc)
		{
			if (m_Function == null && m_Values == null)
				return;

			Addresses = new int[3 * m_Names.Count];

			using (bc.EnterSource(m_Ref))
			{
				if (m_Function != null)
				{
					Check(bc, 0);
					m_Function.Compile(bc);
					return;
				}

				foreach (Expression value in m_Values)
					value.Compile(bc);

				// As in Lua, the last name is checked and set first.
				for (int i = m_Names.Count - 1; i >= 0; i--)
				{
					Check(bc, i);
					bc.Emit_Store(m_Names[i], System.Math.Max(m_Values.Count - 1 - i, 0), i - System.Math.Min(i, m_Values.Count - 1));
					Addresses[3 * i + 2] = bc.GetJumpPointForLastInstruction();
				}

				bc.Emit_Pop(m_Values.Count);
			}
		}

		void Check(ByteCode bc, int name)
		{
			bc.Emit_Load(m_Names[name]);
			Addresses[3 * name] = bc.GetJumpPointForLastInstruction();
			Addresses[3 * name + 1] = bc.Emit_GlobalDef(m_Names[name].i_Name);
		}
	}
}
