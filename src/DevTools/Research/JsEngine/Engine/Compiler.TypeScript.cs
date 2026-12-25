// What TypeScript adds that has code: enum, namespace, import a = N.b. The types are gone when the parser is done; a parameter that is a field is in
// Compiler.Body. The result is that of tsc for ES2022.
using System;
using System.Collections.Generic;
using JsEngine.Parsing;

namespace JsEngine
{
	sealed partial class Compiler
	{
		// What the compilers of one TypeScript file share. Null in JavaScript.
		sealed class TypeScriptFile
		{
			public readonly HashSet<Variable> Made = new HashSet<Variable>(); // enums and namespaces whose object is made
			// The members of the enums so far whose value is known, for `B = A | 2`, and of a const enum for its uses.
			public readonly Dictionary<Variable, Dictionary<string, Cell>> Enums = new Dictionary<Variable, Dictionary<string, Cell>>();
			public readonly HashSet<Variable> ConstEnums = new HashSet<Variable>();
			// const x = "a": an enum member with this value has no way back from the value to its name.
			public readonly Dictionary<Variable, Cell> Constants = new Dictionary<Variable, Cell>();
		}

		TypeScriptFile m_Types;

		void NoteConstant(VariableDeclarator d, Identifier id)
		{
			Value v;

			if (id != null && id.Variable != null && d.Init != null && EnumValue(d.Init, null, out v))
				m_Types.Constants[id.Variable] = new Cell { Value = v };
		}

		static void RefuseForms(Program program, string source, string file)
		{
			foreach (Statement s in program.Body)
			{
				var i = s as TSImportEqualsDeclaration;

				if (s.Kind == NodeKind.TSExportAssignment)
					Refuse("`export =` is of CommonJS, which is not supported: write `export default`", s.Start, source, file);

				if (!program.Module && s.Kind >= NodeKind.ImportDeclaration && s.Kind <= NodeKind.ExportAllDeclaration)
					Refuse("import and export need a module: load the file with ImportModule", s.Start, source, file);

				if (i != null && i.Module != null)
					Refuse("`import " + i.Id.Name + " = require()` is of CommonJS, which is not supported: write `import " + i.Id.Name + " from \"" + i.Module.Value + "\"`", s.Start, source, file);
			}
		}

		static void Refuse(string message, int offset, string source, string file) { throw RefusedAt(message, offset, source, file); }

		public static JsError RefusedAt(string message, int offset, string source, string file)
		{
			var error = new ParseError { Message = message, Offset = offset };
			error.Line = SourceText.LineOf(source, offset, out error.Column);
			return Refused(error, file);
		}

		// import { A, B } from "x" where no code uses A or B: they can be types, and the module is not even loaded, as with tsc.
		static bool ImportsTypesOnly(ImportDeclaration i, Scope scope)
		{
			if (i.Specifiers == null)
				return false;

			foreach (ModuleSpecifier one in i.Specifiers)
				if (((Identifier)one.Local).Variable.Used)
					return false;

			return true;
		}

		// ---- properties of a namespace or enum that code uses like variables ----

		void ReadHeld(Variable v, int to)
		{
			int save = m_Next, o = ReadVariable(v.Holder, Temporary());
			Emit(Op.GetField, to, o, Cache(v.Name));
			m_Next = save;
		}

		void WriteHeld(Variable v, int rk)
		{
			int save = m_Next, o = ReadVariable(v.Holder, Temporary());
			Emit(Op.SetField, o, Cache(v.Name), rk);
			m_Next = save;
		}

		// The object of an enum or a namespace: the one that there is, or a new one. In a register. holder: the namespace that exports it.
		int SharedObject(Identifier id, Variable holder)
		{
			Variable v = id.Variable;
			bool isLet = v.Kind != VariableKind.Class && v.Kind != VariableKind.Function;
			bool isNew = holder == null && m_Types.Made.Add(v) && isLet && v.Scope.Kind != ScopeKind.Script; // another script can have it
			int o = Temporary(), save = m_Next, over = -1;

			if (!isNew)
			{
				if (holder != null && isLet)
					Emit(Op.GetField, o, ReadVariable(holder, Temporary()), Cache(id.Name));
				else
					Read(id, o);

				over = Emit(Op.JmpT, o, 0, 0);
			}

			m_Objects.Add(new ObjectLiteral { Keys = new Name[0] });
			Emit(Op.NewObject, o, 0, m_Objects.Count - 1);

			// Only a new one: a class can have inherited the namespace that is there.
			if (holder != null)
				Emit(Op.SetField, ReadVariable(holder, Temporary()), Cache(id.Name), o);

			if (over >= 0)
				Patch(over, Here);

			if (isLet)
				Write(id, o, true);

			m_Next = save;
			return o;
		}

		// ---- enum ----

		static bool IsTextMember(Expression x, TSEnumDeclaration e, HashSet<string> texts)
		{
			var id = x as Identifier;
			var b = x as BinaryExpression;

			if (b != null && b.Operator == Operator.Add)
				return IsTextMember(b.Left, e, texts) || IsTextMember(b.Right, e, texts);

			return id != null ? id.Variable != null && id.Variable.Holder == e.Object && texts.Contains(id.Name) : IsText(x);
		}

		void Enum(TSEnumDeclaration e, Variable holder = null)
		{
			int o = SharedObject(e.Id, holder);
			Dictionary<string, Cell> known = null;

			if (!m_Types.Enums.TryGetValue(e.Id.Variable, out known))
				m_Types.Enums.Add(e.Id.Variable, known = new Dictionary<string, Cell>());

			if (e.Const)
				m_Types.ConstEnums.Add(e.Id.Variable);

			EnterScope(e.Scope);
			WriteVariable(e.Object, o, true);
			var texts = new HashSet<string>(); // the members that are texts by the look of it, which have no way back from the value to the name
			Value next = Value.Of(0.0); // of a member without a value; undefined after one that is no known number

			foreach (TSEnumMember m in e.Members)
			{
				string name = KeyText(m.Key);
				Value value = next;
				bool isKnown = m.Initializer == null || EnumValue(m.Initializer, e, out value);
				int save = m_Next, rk = isKnown ? ~Constant(value) : Operand(m.Initializer);
				next = isKnown && value.IsNumber ? Value.Of(value.Number + 1) : Value.Undefined;

				if (isKnown)
					known[name] = new Cell { Value = value };
				else
					known.Remove(name);

				Emit(Op.DefineElem, o, ~Constant(Value.Of(name)), rk);

				if (isKnown ? value.IsText : IsTextMember(m.Initializer, e, texts))
					texts.Add(name);
				else
					Emit(Op.DefineElem, o, rk, ~Constant(Value.Of(name)));

				m_Next = save;
			}
		}

		const int LongestKnown = 10000; // a longer text is made when the script runs, where limits count it

		// What TypeScript computes while it compiles. inside: the enum whose members are names here.
		bool EnumValue(Node e, TSEnumDeclaration inside, out Value v)
		{
			switch (e.Kind)
			{
				case NodeKind.NumericLiteral: v = Value.Of(((NumericLiteral)e).Value); return true;
				case NodeKind.StringLiteral: v = Value.Of(((StringLiteral)e).Value); return true;
				case NodeKind.Identifier:
					{
						var id = (Identifier)e;
						v = Value.Undefined;

						if (id.Variable == null)
						{
							v = Value.Of(id.Name == "NaN" ? double.NaN : double.PositiveInfinity);
							return id.Name == "NaN" || id.Name == "Infinity";
						}

						if (inside != null && id.Variable.Holder == inside.Object)
							return Known(m_Types.Enums[inside.Id.Variable], id.Name, out v);

						return Known(m_Types.Constants, id.Variable, out v);
					}
				case NodeKind.MemberExpression: return IsEnumMember((MemberExpression)e, false, out v);
				case NodeKind.TemplateLiteral:
					{
						var t = (TemplateLiteral)e;
						string text = t.Cooked[0];
						v = Value.Undefined;

						for (int k = 0; k < t.Expressions.Length; k++)
						{
							if (!EnumValue(t.Expressions[k], inside, out v))
								return false;

							text += m_Runtime.TextOf(v) + t.Cooked[k + 1];

							if (text.Length > LongestKnown)
								return false;
						}

						v = Value.Of(text);
						return true;
					}
				case NodeKind.UnaryExpression:
					{
						var u = (UnaryExpression)e;

						if (!EnumValue(u.Argument, inside, out v) || !v.IsNumber)
							return false;

						switch (u.Operator)
						{
							case Operator.Plus: return true;
							case Operator.Minus: v = Value.Of(-v.Number); return true;
							case Operator.BitNot: v = Value.Of((double)~Runtime.ToInt32(v.Number)); return true;
						}

						return false;
					}
				case NodeKind.BinaryExpression:
					{
						var b = (BinaryExpression)e;
						Value r;

						if (!EnumValue(b.Left, inside, out v) || !EnumValue(b.Right, inside, out r))
							return false;

						if (!v.IsNumber || !r.IsNumber)
						{
							if (b.Operator != Operator.Add)
								return false;

							string text = m_Runtime.TextOf(v) + m_Runtime.TextOf(r);
							v = Value.Of(text);
							return text.Length <= LongestKnown;
						}

						return Calculate(b.Operator, v.Number, r.Number, out v);
					}
			}

			v = Value.Undefined;
			return false;
		}

		static bool Known<T>(Dictionary<T, Cell> values, T key, out Value v) where T : class
		{
			Cell cell;
			bool isThere = values.TryGetValue(key, out cell);
			v = isThere ? cell.Value : Value.Undefined;
			return isThere;
		}

		static bool Calculate(Operator o, double x, double y, out Value v)
		{
			int i = Runtime.ToInt32(x), n = Runtime.ToInt32(y);
			v = Value.Undefined;

			switch (o)
			{
				case Operator.Add: v = Value.Of(x + y); return true;
				case Operator.Subtract: v = Value.Of(x - y); return true;
				case Operator.Multiply: v = Value.Of(x * y); return true;
				case Operator.Divide: v = Value.Of(x / y); return true;
				case Operator.BitOr: v = Value.Of((double)(i | n)); return true;
				case Operator.BitAnd: v = Value.Of((double)(i & n)); return true;
				case Operator.BitXor: v = Value.Of((double)(i ^ n)); return true;
				case Operator.ShiftLeft: v = Value.Of((double)(i << (n & 31))); return true;
				case Operator.ShiftRight: v = Value.Of((double)(i >> (n & 31))); return true;
				case Operator.ShiftRightUnsigned: v = Value.Of((double)((uint)i >> (n & 31))); return true;
			}

			return false; // % and ** give a number when they run, which is enough
		}

		// E.A or E["A"] of an enum that was compiled before this place.
		bool IsEnumMember(MemberExpression m, bool onlyConst, out Value v)
		{
			var id = m.Object as Identifier;
			var text = m.Property as StringLiteral;
			Dictionary<string, Cell> known;
			v = Value.Undefined;

			return id != null && id.Variable != null && !m.Optional && (m.Name != null || text != null) && (!onlyConst || m_Types.ConstEnums.Contains(id.Variable))
				&& m_Types.Enums.TryGetValue(id.Variable, out known) && Known(known, m.Name ?? text.Value, out v);
		}

		bool IsConstEnumMember(MemberExpression m, out Value v)
		{
			v = Value.Undefined;
			return m_Types != null && IsEnumMember(m, true, out v);
		}

		// ---- namespace ----

		// namespace N { .. } is a function that is called with the object of N. Without code in it there is no N either.
		void Namespace(TSModuleDeclaration n, Variable holder = null)
		{
			int o = SharedObject(n.Id, holder), f = Temporary(3);
			var inner = new Compiler(m_Runtime, this, n.Scope, FunctionKind.Function) { m_Position = n.Start };
			int target = inner.Temporary();

			for (int k = 0; k < n.Scope.Count; k++)
				n.Scope.Variables[k].Slot = -1;

			// The functions in it are made before the object has its register: they cannot take it by value.
			n.Object.NeedsCheck |= n.Object.Captured;
			inner.Prologue(n.Scope);
			inner.WriteVariable(n.Object, target, true);

			foreach (Statement s in n.Body)
			{
				var e = s as ExportNamedDeclaration;
				Statement d = e != null ? e.Declaration : s;
				int save = inner.m_Next;
				Scope scope = inner.m_Scope;

				if (e == null || d is VariableDeclaration)
					inner.Statement(d); // an exported variable is a property from the start
				else if (d is TSEnumDeclaration)
					inner.Enum((TSEnumDeclaration)d, n.Object);
				else if (d is TSModuleDeclaration)
					inner.Namespace((TSModuleDeclaration)d, n.Object);
				else if (d is DeclarationStatement)
				{
					inner.Statement(d);
					Expression one = ((DeclarationStatement)d).Declaration;
					Identifier id = one is ClassNode ? ((ClassNode)one).Id : ((FunctionNode)one).Id;
					inner.Emit(Op.SetField, target, inner.Cache(id.Name), inner.Read(id, -1));
				}

				inner.m_Next = save;
				inner.m_Scope = scope;
			}

			inner.Emit(Op.Ret, ~inner.Constant(Value.Undefined), 0, 0);
			m_Functions.Add(inner.Finish(n.Id.Name, 1, false));
			Emit(Op.Closure, f, m_Functions.Count - 1, 0);
			Move(f + 2, o);
			Emit(Op.Call, f, f, 1, 1);
		}

		// import a = N.b.c: a constant. When N has only types there is none, and no code can use it.
		void Alias(TSImportEqualsDeclaration a)
		{
			// It can stand for a type.
			if (a.IsType || !a.Id.Variable.Used && !a.Export)
				return;

			int save = m_Next;
			Write(a.Id, Operand(a.Reference), true);
			m_Next = save;
		}
	}
}
