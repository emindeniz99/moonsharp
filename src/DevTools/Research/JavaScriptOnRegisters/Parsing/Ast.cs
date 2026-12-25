// The tree that the parser gives the compiler: the border between the two.
//
// The names are ESTree's, so that code written against Acornima's tree reads the same. What differs:
// - every node has a Kind (a byte) for a switch without type tests, and Start and End, offsets into the text of the
//   file that the author wrote (line and column: SourceText.LineOf);
// - children are fields and plain arrays, null where ESTree has null; there is no list type and no enumerator;
// - one class for the three kinds of function and one for the two kinds of class, told apart by Kind;
// - parentheses leave no node; a node that was written in parentheses has Parenthesized set;
// - the scopes are made while parsing: a function and a block that declares something have a Scope, and an
//   Identifier that is a use of a variable has that Variable after the parse (null: a global, or a property name);
// - a name is one string per engine (NameTable): two Identifiers of the same name have the same reference;
// - a.b has no Identifier for b: MemberExpression.Name and NameStart;
// - no node points at its parent, so the tree of a function can be dropped when the function is compiled;
// - a type of TypeScript leaves no node.
//
// What the compiler may rely on:
// - Variable.NeedsCheck false is a promise: no read of the variable can come before its declaration ran. True is
//   said whenever the parser cannot see that (a read in a function declaration, which can be called earlier; in a
//   function made before the declaration; a variable of a switch; a read in the variable's own initializer).
// - Identifier.Dynamic: a `with` or a direct eval of code that is not strict stands between the use and the
//   declaration and may answer the name first when the script runs; Variable is then the answer if they do not.
//   In a scope with HasEval the evaluated code reads and writes every variable around it by name.
// - Scope.UsesThis, UsesArguments, UsesNewTarget and UsesSuper are set on the function that owns them and on every
//   arrow function between the use and that function, which must capture them.
// - Uses are resolved when the whole file is read, because a declaration may follow its use: there is one tree per
//   file, and it can be dropped when the file is compiled. Variable.Slot is the compiler's: a tree is compiled once.
//
// Not yet here: the second variable that a function declared in a block has in code that is not strict (Annex B),
// the statement that a break or continue leaves, and the member that a #name names.
using System.Collections.Generic;

namespace JsEngine.Parsing
{
	internal enum NodeKind : byte
	{
		Error,

		// statements
		Program, ExpressionStatement, BlockStatement, EmptyStatement, DebuggerStatement, WithStatement, ReturnStatement,
		LabeledStatement, BreakStatement, ContinueStatement, IfStatement, SwitchStatement, SwitchCase, ThrowStatement,
		TryStatement, CatchClause, WhileStatement, DoWhileStatement, ForStatement, ForInStatement, ForOfStatement,
		VariableDeclaration, VariableDeclarator, FunctionDeclaration, ClassDeclaration, DeclarationStatement,

		// modules
		ImportDeclaration, ImportSpecifier, ImportDefaultSpecifier, ImportNamespaceSpecifier, ExportNamedDeclaration,
		ExportSpecifier, ExportDefaultDeclaration, ExportAllDeclaration, ImportAttribute,

		// expressions
		Identifier, PrivateIdentifier, NumericLiteral, BigIntLiteral, StringLiteral, BooleanLiteral, NullLiteral, RegExpLiteral,
		TemplateLiteral, TaggedTemplateExpression, ThisExpression, Super, ArrayExpression, ObjectExpression, Property,
		FunctionExpression, ArrowFunctionExpression, ClassExpression, MethodDefinition, PropertyDefinition, StaticBlock,
		UnaryExpression, UpdateExpression, BinaryExpression, LogicalExpression, AssignmentExpression, ConditionalExpression,
		CallExpression, NewExpression, MemberExpression, ChainExpression, SequenceExpression, SpreadElement, YieldExpression,
		AwaitExpression, MetaProperty, ImportExpression, Decorator,

		// patterns
		ObjectPattern, ArrayPattern, RestElement, AssignmentPattern,

		// TypeScript that is code
		TSEnumDeclaration, TSEnumMember, TSModuleDeclaration, TSParameterProperty, TSImportEqualsDeclaration, TSExportAssignment,
	}

	/// <summary>The operator of a unary, update, binary, logical or assignment expression.</summary>
	internal enum Operator : byte
	{
		None,

		// binary
		Equal, NotEqual, StrictEqual, StrictNotEqual, Less, LessEqual, Greater, GreaterEqual, ShiftLeft, ShiftRight,
		ShiftRightUnsigned, Add, Subtract, Multiply, Divide, Remainder, Exponent, BitOr, BitXor, BitAnd, In, InstanceOf,

		// logical
		And, Or, Nullish,

		// unary
		Minus, Plus, Not, BitNot, TypeOf, Void, Delete,

		// update
		Increment, Decrement,

		// assignment: Assign, or Assign + the binary or logical operator (AssignAdd = Assign + Add)
		Assign = 64,
	}

	internal abstract class Node
	{
		public NodeKind Kind;
		public int Start, End;

		protected Node(NodeKind kind) { Kind = kind; }
	}

	internal abstract class Expression : Node
	{
		/// <summary>The expression stood in parentheses: (a, b), (a) = 1, (function () {})().</summary>
		public bool Parenthesized;
		// Of an Identifier. Here they fill the 8 bytes of Parenthesized; there they would be 8 bytes more for the most frequent node.
		/// <summary>The parser's note that this use is the target of an assignment, until the variable is known.</summary>
		internal bool Written;
		/// <summary>A with or a direct eval may answer this name first when the script runs.</summary>
		public bool Dynamic;
		/// <summary>The parser's: the variable outside that a function of a block gives its value to, which is never the parameter of a catch.</summary>
		internal bool PassesCatch;
		/// <summary>The parser's: it is a use in LateFunction.Uses, and no node of a tree.</summary>
		internal bool IsKept;

		protected Expression(NodeKind kind) : base(kind) { }
	}

	internal abstract class Statement : Node
	{
		protected Statement(NodeKind kind) : base(kind) { }
	}

	/// <summary>What the parser gives where the text was wrong; the parse has failed and the tree is not used.</summary>
	internal sealed class ErrorNode : Expression
	{
		public ErrorNode() : base(NodeKind.Error) { }
	}

	// ---------------------------------------------------------------------------------------------------------------
	// Scopes
	// ---------------------------------------------------------------------------------------------------------------

	internal enum VariableKind : byte { Var, Let, Const, Function, Parameter, Class, CatchParameter, Import, FunctionName }

	internal sealed class Variable
	{
		public string Name;
		public VariableKind Kind;
		/// <summary>The scope that holds it, and through it the function.</summary>
		public Scope Scope;
		/// <summary>The offset after which let, const and class can be read: the end of the declarator.</summary>
		public int Declared;
		/// <summary>A function inside the declaring one uses it.</summary>
		public bool Captured;
		/// <summary>Something assigns to it after its declaration.</summary>
		public bool Assigned;
		/// <summary>How many places in the text assign to it.</summary>
		public int Writes;
		/// <summary>For the compiler: only the i++ of its for loop assigns to it, so for a closure of one round it has one value.</summary>
		public bool PerRound;
		/// <summary>
		/// A read may come before the declaration ran (let, const, class, a parameter beside defaults), and must ask.
		/// False is a promise; see the head of this file.
		/// </summary>
		public bool NeedsCheck;
		/// <summary>Some code names it. TypeScript drops an import that has no use: it can be a type.</summary>
		public bool Used;
		/// <summary>TypeScript: import or import a = N.b, which can stand for a type and then stands beside a value of its name.</summary>
		internal bool IsImport;
		/// <summary>For the compiler: it is in a cell that a script, a module or a debugger holds; or a property of the global object.</summary>
		public bool IsExternal, IsGlobal;
		/// <summary>TypeScript: it is a property of the object in this variable: what a namespace exports, a member of an enum.</summary>
		public Variable Holder;
		/// <summary>For the compiler: a register, or the place in a cell.</summary>
		public int Slot = -1;
		/// <summary>The parser's: where the last var of this name stands, and whether a plain function declared it.</summary>
		internal int LastVar = -1;
		internal bool PlainFunction;
		/// <summary>
		/// For a var of the body with the name of a parameter that a function in a default holds: it is another variable, and this is the parameter
		/// whose value it starts with. StartsAsArguments: the same for `arguments`.
		/// </summary>
		public Variable StartsAs;
		public bool StartsAsArguments;
		/// <summary>A var or function of a text of eval: it is one of the function around the call, or of the global object, and no name finds it here.</summary>
		public bool IsOutside;
		internal Variable Body; // of a parameter: the one that has it in StartsAs

		/// <summary>As a new one.</summary>
		internal void Clear()
		{
			Declared = Writes = 0;
			Captured = Assigned = PerRound = NeedsCheck = Used = IsImport = IsExternal = IsGlobal = PlainFunction = StartsAsArguments = IsOutside = false;
			Holder = StartsAs = Body = null;
			Slot = LastVar = -1;
		}
	}

	/// <summary>Names are one string each, so two names are equal when they are the same object.</summary>
	internal sealed class NameComparer : IEqualityComparer<string>
	{
		public static readonly NameComparer Instance = new NameComparer();
		public bool Equals(string a, string b) { return (object)a == b; }
		public int GetHashCode(string s) { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(s); }
	}

	internal enum ScopeKind : byte { Script, Module, Function, Arrow, Block, Catch, Class, ClassStaticBlock, For, Switch, With }

	internal sealed class Scope
	{
		public ScopeKind Kind;
		public Scope Parent;
		/// <summary>The nearest scope where var lands: a function, an arrow function, a static block, the script or the module.</summary>
		public Scope Function;
		/// <summary>The parser's: where the scope begins in the text; the function is a declaration, which exists before its place in the text; it is a member of a class.</summary>
		internal int Start;
		internal bool Hoisted, ClassMember;
		/// <summary>Around a function that is parsed late: what the names mean that it takes from outside. No name is looked for further out.</summary>
		internal bool IsAroundLate;
		/// <summary>The declarations, in the order of the text. Count says how many.</summary>
		public Variable[] Variables;
		public int Count;
		/// <summary>The function declarations of this scope, which are made before its first statement runs.</summary>
		public FunctionNode[] Functions;
		public int FunctionCount;
		/// <summary>A direct call of eval inside, here or deeper: names cannot be resolved ahead.</summary>
		public bool HasEval;
		/// <summary>Function scopes: a direct eval of code that is not strict, in the function itself, can add variables to it.</summary>
		public bool DeclaresByEval;
		/// <summary>The scope of a text that a direct eval runs: its Parent is a scope of the code with the call, and EvalAt the place there.</summary>
		public bool IsEval;
		public int EvalAt;
		/// <summary>For the compiler: what a `with` looks into, or the object with the variables that an eval added to a function.</summary>
		public Variable Dynamic;
		/// <summary>The second one of a function with defaults or patterns: for an eval in the body, whose variables the parameters do not see.</summary>
		public Variable BodyDynamic;
		/// <summary>Function scopes: `arguments`, `this`, `new.target` or `super` is used here or in an arrow function inside; an arrow function has them set when it must capture them.</summary>
		public bool UsesArguments, UsesThis, UsesNewTarget, UsesSuper;
		/// <summary>Function scopes: how often `arguments` is used other than to read arguments[i] and arguments.length or to pass it on with apply, call or `...`: who has it can write to it.</summary>
		public int ArgumentsGoOut;
		/// <summary>Function scopes: an arrow function inside uses `arguments`.</summary>
		public bool ArrowsUseArguments;
		/// <summary>Function scopes with defaults or patterns: where the body begins, whose names the parameters do not see; else 0.</summary>
		public int BodyStart;
		/// <summary>On the function that owns them: an arrow function inside uses this, new.target or super.</summary>
		public bool ArrowsUseThis;
		public bool Strict;

		Dictionary<string, Variable> m_ByName; // from the ninth variable on

		/// <summary>The variable of the body beside a parameter of the same name. No name finds it: the parser gives it to the uses in the body.</summary>
		internal void OpenToEval()
		{
			for (int i = 0; i < Count; i++)
				OpenToEval(Variables[i]);
		}

		// A text can read and write it at any time.
		internal static void OpenToEval(Variable v)
		{
			v.Captured = v.Assigned = v.Used = true;
			v.Writes = 2;
			v.NeedsCheck |= v.Kind == VariableKind.Let || v.Kind == VariableKind.Const || v.Kind == VariableKind.Class;
		}

		internal Variable Split(Variable parameter)
		{
			var v = new Variable { Name = parameter.Name, Kind = VariableKind.Var, Scope = this, Captured = true, Assigned = true, Writes = 2, StartsAs = parameter };
			parameter.Body = v;

			if (Count == Variables.Length)
				System.Array.Resize(ref Variables, Count * 2);

			Variables[Count++] = v;
			return v;
		}

		internal void Hold(Variable[] variables)
		{
			Variables = variables;
			Count = variables.Length;

			if (Count > 8)
				MakeNames();
		}

		public Variable FindHere(string name)
		{
			if (m_ByName != null)
			{
				Variable v;
				return m_ByName.TryGetValue(name, out v) ? v : null;
			}

			for (int i = 0; i < Count; i++)
			{
				if ((object)Variables[i].Name == name)
					return Variables[i];
			}

			return null;
		}

		public Variable Find(string name)
		{
			for (Scope s = this; s != null; s = s.Parent)
			{
				Variable v = s.FindHere(name);

				if (v != null)
					return v;
			}

			return null;
		}

		internal Variable Add(string name, VariableKind kind, int declared) { return Add(new Variable { Name = name, Kind = kind, Declared = declared }); }

		/// <summary>As a new one, but with the arrays that it has.</summary>
		internal void Clear()
		{
			Count = FunctionCount = Start = EvalAt = ArgumentsGoOut = BodyStart = 0;
			Hoisted = ClassMember = IsAroundLate = HasEval = DeclaresByEval = IsEval = UsesArguments = UsesThis = UsesNewTarget = UsesSuper = ArrowsUseThis = ArrowsUseArguments = false;
			Dynamic = BodyDynamic = null;
			m_ByName = null;
		}

		/// <summary>Of a checked function: its variables are those of other scopes now.</summary>
		internal void Forget()
		{
			Count = FunctionCount = 0;
			m_ByName = null;
		}

		internal Variable Add(Variable v)
		{
			string name = v.Name;
			v.Scope = this;

			if (Variables == null)
				Variables = new Variable[4];
			else if (Count == Variables.Length)
				System.Array.Resize(ref Variables, Count * 2);

			Variables[Count++] = v;

			if (m_ByName != null)
			{
				m_ByName[name] = v;
			}
			else if (Count > 8)
			{
				MakeNames();
			}

			return v;
		}

		void MakeNames()
		{
			m_ByName = new Dictionary<string, Variable>(32, NameComparer.Instance);

			// The first one of a name, as above: the variable of the body beside a parameter comes after it.
			for (int i = Count - 1; i >= 0; i--)
				m_ByName[Variables[i].Name] = Variables[i];
		}

		internal void Replace(Variable old, Variable v)
		{
			Variables[System.Array.IndexOf(Variables, old)] = v;

			if (m_ByName != null)
				m_ByName[v.Name] = v;
		}

		internal void RemoveLast()
		{
			Variable v = Variables[--Count];
			Variables[Count] = null;

			if (m_ByName != null)
				m_ByName.Remove(v.Name);
		}

		internal void AddFunction(FunctionNode f)
		{
			if (Functions == null)
				Functions = new FunctionNode[4];
			else if (FunctionCount == Functions.Length)
				System.Array.Resize(ref Functions, FunctionCount * 2);

			Functions[FunctionCount++] = f;
		}
	}

	// ---------------------------------------------------------------------------------------------------------------
	// Statements
	// ---------------------------------------------------------------------------------------------------------------

	internal sealed class Program : Node
	{
		public Statement[] Body;
		public bool Module;
		/// <summary>A module with await at its top level.</summary>
		public bool ContainsAwait;
		public Scope Scope;
		/// <summary>The uses of names, in the order of the text, and the scope that each stands in. UseCount says how many.</summary>
		public Identifier[] Uses;
		public Scope[] UsedIn;
		public int UseCount;
		public Program() : base(NodeKind.Program) { }
	}

	internal sealed class ExpressionStatement : Statement
	{
		public Expression Expression;
		/// <summary>"use strict" and its like at the start of a body: the text between the quotes as written.</summary>
		public string Directive;
		public ExpressionStatement() : base(NodeKind.ExpressionStatement) { }
	}

	internal sealed class BlockStatement : Statement
	{
		public Statement[] Body;
		/// <summary>Null when the block declares nothing.</summary>
		public Scope Scope;
		public BlockStatement() : base(NodeKind.BlockStatement) { }
	}

	internal sealed class EmptyStatement : Statement
	{
		/// <summary>TypeScript: it was an interface, a type or an import of types. A namespace of nothing else makes no object.</summary>
		public bool IsType;
		public EmptyStatement() : base(NodeKind.EmptyStatement) { }
	}
	internal sealed class DebuggerStatement : Statement { public DebuggerStatement() : base(NodeKind.DebuggerStatement) { } }

	internal sealed class WithStatement : Statement
	{
		public Expression Object;
		public Statement Body;
		public Scope Scope;
		public WithStatement() : base(NodeKind.WithStatement) { }
	}

	internal sealed class ReturnStatement : Statement
	{
		public Expression Argument;
		public ReturnStatement() : base(NodeKind.ReturnStatement) { }
	}

	internal sealed class LabeledStatement : Statement
	{
		public Identifier Label;
		public Statement Body;
		public LabeledStatement() : base(NodeKind.LabeledStatement) { }
	}

	/// <summary>break and continue.</summary>
	internal sealed class JumpStatement : Statement
	{
		public Identifier Label;
		public JumpStatement(NodeKind kind) : base(kind) { }
	}

	internal sealed class IfStatement : Statement
	{
		public Expression Test;
		public Statement Consequent, Alternate;
		public IfStatement() : base(NodeKind.IfStatement) { }
	}

	internal sealed class SwitchStatement : Statement
	{
		public Expression Discriminant;
		public SwitchCase[] Cases;
		public Scope Scope;
		public SwitchStatement() : base(NodeKind.SwitchStatement) { }
	}

	internal sealed class SwitchCase : Node
	{
		/// <summary>Null for default.</summary>
		public Expression Test;
		public Statement[] Consequent;
		public SwitchCase() : base(NodeKind.SwitchCase) { }
	}

	internal sealed class ThrowStatement : Statement
	{
		public Expression Argument;
		public ThrowStatement() : base(NodeKind.ThrowStatement) { }
	}

	internal sealed class TryStatement : Statement
	{
		public BlockStatement Block, Finalizer;
		public CatchClause Handler;
		public TryStatement() : base(NodeKind.TryStatement) { }
	}

	internal sealed class CatchClause : Node
	{
		/// <summary>An Identifier or a pattern; null for catch without a parameter.</summary>
		public Node Param;
		public BlockStatement Body;
		public Scope Scope;
		public CatchClause() : base(NodeKind.CatchClause) { }
	}

	/// <summary>while and do-while.</summary>
	internal sealed class WhileStatement : Statement
	{
		public Expression Test;
		public Statement Body;
		public WhileStatement(NodeKind kind) : base(kind) { }
	}

	internal sealed class ForStatement : Statement
	{
		/// <summary>A VariableDeclaration, an Expression or null.</summary>
		public Node Init;
		public Expression Test, Update;
		public Statement Body;
		/// <summary>Null when Init declares no let or const.</summary>
		public Scope Scope;
		public ForStatement() : base(NodeKind.ForStatement) { }
	}

	/// <summary>for-in and for-of.</summary>
	internal sealed class ForEachStatement : Statement
	{
		/// <summary>A VariableDeclaration with one declarator, or the target: an Identifier, a MemberExpression or a pattern.</summary>
		public Node Left;
		public Expression Right;
		public Statement Body;
		public bool Await;
		public Scope Scope;
		public ForEachStatement(NodeKind kind) : base(kind) { }
	}

	internal enum DeclarationKind : byte { Var, Let, Const, Using, AwaitUsing }

	internal sealed class VariableDeclaration : Statement
	{
		public DeclarationKind DeclarationKind;
		public VariableDeclarator[] Declarations;
		public VariableDeclaration() : base(NodeKind.VariableDeclaration) { }
	}

	internal sealed class VariableDeclarator : Node
	{
		/// <summary>An Identifier or a pattern.</summary>
		public Node Id;
		public Expression Init;
		public VariableDeclarator() : base(NodeKind.VariableDeclarator) { }
	}

	/// <summary>
	/// A statement that is a function or a class declaration: the declaration is an expression node of the kind
	/// FunctionDeclaration or ClassDeclaration, so that one class serves both places.
	/// </summary>
	internal sealed class DeclarationStatement : Statement
	{
		public Expression Declaration;
		public DeclarationStatement(Expression declaration) : base(NodeKind.DeclarationStatement) { Declaration = declaration; Start = declaration.Start; End = declaration.End; }
	}

	// ---------------------------------------------------------------------------------------------------------------
	// Modules
	// ---------------------------------------------------------------------------------------------------------------

	/// <summary>Specifiers is null for import "x", and empty for import { } from "x".</summary>
	internal sealed class ImportDeclaration : Statement
	{
		public ModuleSpecifier[] Specifiers;
		public StringLiteral Source;
		public ImportAttribute[] Attributes;
		public ImportDeclaration() : base(NodeKind.ImportDeclaration) { }
	}

	/// <summary>
	/// import { Imported as Local }, import Local, import * as Local, export { Local as Exported }.
	/// A name is an Identifier or, for "string names", a StringLiteral.
	/// </summary>
	internal sealed class ModuleSpecifier : Node
	{
		public Node Local, Imported, Exported;
		public ModuleSpecifier(NodeKind kind) : base(kind) { }
	}

	internal sealed class ImportAttribute : Node
	{
		public Node Key;
		public StringLiteral Value;
		public ImportAttribute() : base(NodeKind.ImportAttribute) { }
	}

	internal sealed class ExportNamedDeclaration : Statement
	{
		/// <summary>A VariableDeclaration or a DeclarationStatement, or null with Specifiers.</summary>
		public Statement Declaration;
		public ModuleSpecifier[] Specifiers;
		public StringLiteral Source;
		public ImportAttribute[] Attributes;
		public ExportNamedDeclaration() : base(NodeKind.ExportNamedDeclaration) { }
	}

	internal sealed class ExportDefaultDeclaration : Statement
	{
		/// <summary>An expression; a function or a class with or without a name has the kind of a declaration.</summary>
		public Expression Declaration;
		/// <summary>TypeScript: the name of something that is only a type.</summary>
		public bool IsType;
		public ExportDefaultDeclaration() : base(NodeKind.ExportDefaultDeclaration) { }
	}

	internal sealed class ExportAllDeclaration : Statement
	{
		/// <summary>export * as Exported from: an Identifier or a StringLiteral, or null.</summary>
		public Node Exported;
		public StringLiteral Source;
		public ImportAttribute[] Attributes;
		public ExportAllDeclaration() : base(NodeKind.ExportAllDeclaration) { }
	}

	// ---------------------------------------------------------------------------------------------------------------
	// Expressions
	// ---------------------------------------------------------------------------------------------------------------

	internal sealed class Identifier : Expression
	{
		public string Name;
		/// <summary>After the parse: the variable that a use or a declaration names. Null: a global, a property name or a label.</summary>
		public Variable Variable;
		public Identifier() : base(NodeKind.Identifier) { }
	}

	internal sealed class PrivateIdentifier : Expression
	{
		/// <summary>Without the #.</summary>
		public string Name;
		public PrivateIdentifier() : base(NodeKind.PrivateIdentifier) { }
	}

	internal sealed class NumericLiteral : Expression
	{
		public double Value;
		public NumericLiteral() : base(NodeKind.NumericLiteral) { }
	}

	internal sealed class BigIntLiteral : Expression
	{
		/// <summary>The digits as written, with the prefix of the base and without separators and the n.</summary>
		public string Digits;
		public BigIntLiteral() : base(NodeKind.BigIntLiteral) { }
	}

	internal sealed class StringLiteral : Expression
	{
		public string Value;
		/// <summary>The parser's: written with an octal escape or \8, \9, which strict code refuses.</summary>
		internal bool LegacyOctal;
		public StringLiteral() : base(NodeKind.StringLiteral) { }
	}

	internal sealed class BooleanLiteral : Expression
	{
		public bool Value;
		public BooleanLiteral() : base(NodeKind.BooleanLiteral) { }
	}

	internal sealed class NullLiteral : Expression { public NullLiteral() : base(NodeKind.NullLiteral) { } }

	internal sealed class RegExpLiteral : Expression
	{
		public string Pattern, Flags;
		public RegExpLiteral() : base(NodeKind.RegExpLiteral) { }
	}

	internal sealed class TemplateLiteral : Expression
	{
		/// <summary>One more than Expressions. Cooked is null where an escape is wrong, which only a tagged template allows.</summary>
		public string[] Cooked, Raw;
		public Expression[] Expressions;
		public TemplateLiteral() : base(NodeKind.TemplateLiteral) { }
	}

	internal sealed class TaggedTemplateExpression : Expression
	{
		public Expression Tag;
		public TemplateLiteral Quasi;
		public TaggedTemplateExpression() : base(NodeKind.TaggedTemplateExpression) { }
	}

	internal sealed class ThisExpression : Expression { public ThisExpression() : base(NodeKind.ThisExpression) { } }
	internal sealed class Super : Expression { public Super() : base(NodeKind.Super) { } }

	internal sealed class ArrayExpression : Expression
	{
		/// <summary>Null for a hole.</summary>
		public Expression[] Elements;
		/// <summary>The parser's: where a comma follows a spread, which a pattern does not allow. -1: nowhere.</summary>
		internal int CommaAfterSpread = -1;
		public ArrayExpression() : base(NodeKind.ArrayExpression) { }
	}

	internal sealed class ObjectExpression : Expression
	{
		internal int CommaAfterSpread = -1;
		/// <summary>Property or SpreadElement.</summary>
		public Node[] Properties;
		public ObjectExpression() : base(NodeKind.ObjectExpression) { }
	}

	internal enum PropertyKind : byte { Init, Get, Set, Method, Constructor }

	/// <summary>A property of an object literal or of an object pattern.</summary>
	internal sealed class Property : Node
	{
		/// <summary>An Identifier, a StringLiteral, a NumericLiteral or a BigIntLiteral; any expression when Computed.</summary>
		public Expression Key;
		/// <summary>The value; in a pattern the target: an Identifier, a MemberExpression, a pattern or an AssignmentPattern.</summary>
		public Node Value;
		public PropertyKind PropertyKind;
		public bool Computed, Shorthand, Method;
		public Property() : base(NodeKind.Property) { }
	}

	internal enum FunctionKind : byte
	{
		Function, Arrow,
		/// <summary>Of a class or an object: it has a home object, so super.x is allowed in it.</summary>
		Method, Getter, Setter,
		/// <summary>Of a class without extends, and of a class with: there `this` cannot be read before super() ran.</summary>
		Constructor, DerivedConstructor,
	}

	/// <summary>A function declaration, a function expression or an arrow function.</summary>
	internal sealed class FunctionNode : Expression
	{
		public Identifier Id;
		/// <summary>Identifier, pattern, AssignmentPattern, RestElement or TSParameterProperty.</summary>
		public Node[] Params;
		/// <summary>A BlockStatement; for an arrow function without braces the Expression.</summary>
		public Node Body;
		public FunctionKind FunctionKind;
		/// <summary>Strict or not: Scope.Strict.</summary>
		public bool Async, Generator;
		/// <summary>No parameter has a default, a pattern or a rest.</summary>
		public bool SimpleParameters;
		/// <summary>TypeScript: where a decorator of a parameter stands, or 0. Only the older decorators have that.</summary>
		public int DecoratorAt;
		/// <summary>A yield or an await stands in the body, not counting functions inside: the function can be suspended.</summary>
		public bool ContainsYield, ContainsAwait;
		public Scope Scope;
		/// <summary>For a function declared in a block of code that is not strict: the var of the function around it that gets it too, when the declaration is reached.</summary>
		public Identifier Outer;
		/// <summary>Not null: the function is compiled at its first call. It has no Body then, and after another function's late parse no Params.</summary>
		public LateFunction Late;
		public FunctionNode(NodeKind kind) : base(kind) { }
	}

	/// <summary>A class declaration or a class expression.</summary>
	internal sealed class ClassNode : Expression
	{
		public Identifier Id;
		public Expression SuperClass;
		/// <summary>MethodDefinition, PropertyDefinition or StaticBlock.</summary>
		public Node[] Body;
		public Decorator[] Decorators;
		/// <summary>Holds the name of the class as its body sees it.</summary>
		public Scope Scope;
		public ClassNode(NodeKind kind) : base(kind) { }
	}

	internal sealed class MethodDefinition : Node
	{
		/// <summary>As Property.Key, or a PrivateIdentifier.</summary>
		public Expression Key;
		public FunctionNode Value;
		public PropertyKind MethodKind;
		public bool Computed, Static;
		public Decorator[] Decorators;
		/// <summary>Where the member begins without `static`: its toString starts there.</summary>
		public int NameStart;
		public MethodDefinition() : base(NodeKind.MethodDefinition) { }
	}

	/// <summary>A field of a class.</summary>
	internal sealed class PropertyDefinition : Node
	{
		public Expression Key;
		/// <summary>The initializer or null. It runs as a method of its own: Scope is that method's scope.</summary>
		public Expression Value;
		public bool Computed, Static, Accessor;
		public Decorator[] Decorators;
		/// <summary>The compiler's, for the field behind `accessor x`: its name in the source, and the variable that gets it if it is computed.</summary>
		public Expression AccessorKey;
		public Variable AccessorName;
		public Scope Scope;
		public PropertyDefinition() : base(NodeKind.PropertyDefinition) { }
	}

	internal sealed class StaticBlock : Node
	{
		public Statement[] Body;
		public Scope Scope;
		public StaticBlock() : base(NodeKind.StaticBlock) { }
	}

	internal sealed class Decorator : Node
	{
		public Expression Expression;
		public Decorator() : base(NodeKind.Decorator) { }
	}

	/// <summary>A unary or an update expression.</summary>
	internal sealed class UnaryExpression : Expression
	{
		public Operator Operator;
		public Expression Argument;
		/// <summary>Update expressions: ++x and not x++.</summary>
		public bool Prefix;
		public UnaryExpression(NodeKind kind) : base(kind) { }
	}

	/// <summary>A binary or a logical expression.</summary>
	internal sealed class BinaryExpression : Expression
	{
		public Operator Operator;
		/// <summary>A PrivateIdentifier for `#x in o`.</summary>
		public Expression Left;
		public Expression Right;
		public BinaryExpression(NodeKind kind) : base(kind) { }
	}

	internal sealed class AssignmentExpression : Expression
	{
		/// <summary>Operator.Assign, or Operator.Assign + the operator: (Operator)(Operator - Operator.Assign) is Add for +=.</summary>
		public Operator Operator;
		/// <summary>An Identifier, a MemberExpression or, with Operator.Assign, a pattern.</summary>
		public Node Left;
		public Expression Right;
		public AssignmentExpression() : base(NodeKind.AssignmentExpression) { }
	}

	internal sealed class ConditionalExpression : Expression
	{
		public Expression Test, Consequent, Alternate;
		public ConditionalExpression() : base(NodeKind.ConditionalExpression) { }
	}

	/// <summary>A call or a new expression.</summary>
	internal sealed class CallExpression : Expression
	{
		public Expression Callee;
		/// <summary>Expressions and SpreadElements.</summary>
		public Expression[] Arguments;
		/// <summary>f?.()</summary>
		public bool Optional;
		/// <summary>Of eval(..), called by its name; else null.</summary>
		public EvalPlace Eval;
		public CallExpression(NodeKind kind) : base(kind) { }
	}

	internal sealed class MemberExpression : Expression
	{
		public Expression Object;
		/// <summary>a.b: the name, and where it stands. Property is null then.</summary>
		public string Name;
		public int NameStart;
		/// <summary>a[b]: any expression, with Computed; a.#b: a PrivateIdentifier.</summary>
		public Expression Property;
		public bool Computed;
		/// <summary>a?.b</summary>
		public bool Optional;
		public MemberExpression() : base(NodeKind.MemberExpression) { }
	}

	/// <summary>Around a chain that has a ?. in it: where the chain ends when the left of a ?. is null or undefined.</summary>
	internal sealed class ChainExpression : Expression
	{
		public Expression Expression;
		public ChainExpression() : base(NodeKind.ChainExpression) { }
	}

	internal sealed class SequenceExpression : Expression
	{
		public Expression[] Expressions;
		public SequenceExpression() : base(NodeKind.SequenceExpression) { }
	}

	/// <summary>...x in a call, an array or an object literal; in a pattern it is a RestElement.</summary>
	internal sealed class SpreadElement : Expression
	{
		/// <summary>The expression; in a RestElement the target.</summary>
		public Node Argument;
		public SpreadElement(NodeKind kind) : base(kind) { }
	}

	/// <summary>yield, yield* and await.</summary>
	internal sealed class YieldExpression : Expression
	{
		public Expression Argument;
		public bool Delegate;
		public YieldExpression(NodeKind kind) : base(kind) { }
	}

	/// <summary>new.target and import.meta.</summary>
	internal sealed class MetaProperty : Expression
	{
		public string Meta, Property;
		public MetaProperty() : base(NodeKind.MetaProperty) { }
	}

	/// <summary>import(source, options)</summary>
	/// <summary>What a direct eval has to know of the place where it stands.</summary>
	internal sealed class EvalPlace
	{
		public int At;
		public bool InClassField, NewTarget, SuperProperty, SuperCall;
		public NameTable Names;
	}

	internal sealed class ImportExpression : Expression
	{
		public Expression Source, Options;
		public ImportExpression() : base(NodeKind.ImportExpression) { }
	}

	// ---------------------------------------------------------------------------------------------------------------
	// Patterns
	// ---------------------------------------------------------------------------------------------------------------

	internal sealed class ObjectPattern : Expression
	{
		/// <summary>Property, and a RestElement (a SpreadElement node of that kind) at the end.</summary>
		public Node[] Properties;
		public ObjectPattern() : base(NodeKind.ObjectPattern) { }
	}

	internal sealed class ArrayPattern : Expression
	{
		/// <summary>Null for a hole.</summary>
		public Node[] Elements;
		public ArrayPattern() : base(NodeKind.ArrayPattern) { }
	}

	/// <summary>target = default</summary>
	internal sealed class AssignmentPattern : Expression
	{
		public Node Left;
		public Expression Right;
		public AssignmentPattern() : base(NodeKind.AssignmentPattern) { }
	}

	// ---------------------------------------------------------------------------------------------------------------
	// TypeScript: what has code. A type has no node.
	// ---------------------------------------------------------------------------------------------------------------

	/// <summary>enum E { A, B = 2 }. The members are constants of Scope, so that `B = A + 1` finds A.</summary>
	internal sealed class TSEnumDeclaration : Statement
	{
		public Identifier Id;
		public TSEnumMember[] Members;
		public bool Const;
		public Scope Scope;
		/// <summary>A variable of Scope for the object of the enum.</summary>
		public Variable Object;
		public TSEnumDeclaration() : base(NodeKind.TSEnumDeclaration) { }
	}

	internal sealed class TSEnumMember : Node
	{
		/// <summary>Identifier or StringLiteral.</summary>
		public Expression Key;
		public Expression Initializer;
		public TSEnumMember() : base(NodeKind.TSEnumMember) { }
	}

	/// <summary>
	/// namespace N { … }. N.M { … } is a namespace N whose body is the exported namespace M. An export in the body is a
	/// property of the namespace's object. Scope is a function's scope: the body runs as one.
	/// </summary>
	internal sealed class TSModuleDeclaration : Statement
	{
		public Identifier Id;
		public Statement[] Body;
		public Scope Scope;
		/// <summary>A variable of Scope for the object of the namespace.</summary>
		public Variable Object;
		internal TSModuleDeclaration Outer; // the namespace that exports it
		internal bool HasCode;
		public TSModuleDeclaration() : base(NodeKind.TSModuleDeclaration) { }
	}

	/// <summary>constructor(private x: number): the parameter is a field of the object too.</summary>
	internal sealed class TSParameterProperty : Node
	{
		/// <summary>Identifier or AssignmentPattern.</summary>
		public Node Parameter;
		public TSParameterProperty() : base(NodeKind.TSParameterProperty) { }
	}

	/// <summary>import a = require("m") and import a = N.M.</summary>
	internal sealed class TSImportEqualsDeclaration : Statement
	{
		public Identifier Id;
		/// <summary>The module of require(…), or null.</summary>
		public StringLiteral Module;
		/// <summary>Identifier or MemberExpression, or null.</summary>
		public Expression Reference;
		public bool Export;
		/// <summary>It names something that is only a type.</summary>
		public bool IsType;
		public TSImportEqualsDeclaration() : base(NodeKind.TSImportEqualsDeclaration) { }
	}

	/// <summary>export = value</summary>
	internal sealed class TSExportAssignment : Statement
	{
		public Expression Expression;
		public TSExportAssignment() : base(NodeKind.TSExportAssignment) { }
	}
}
