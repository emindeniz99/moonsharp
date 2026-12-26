#if !JSENGINE_NO_EVAL // a tick of a Unity game: LeftOut.cs
using System;
using System.Collections.Generic;
using JsEngine.Parsing;

namespace JsEngine
{
	// What a call of eval(..) by its name keeps of the code around it: the parser's scopes, and where the cells of their variables are while it runs.
	sealed class EvalSite
	{
		public Scope Scope;
		public EvalPlace Place;
		public Dictionary<string, Name> Private;
		public string File; // of a module, for import()
		public ClassNode Class; // whose fields super() in the text makes, or null
		public Dictionary<PropertyDefinition, Variable> FieldKeys;
		public bool HasArguments;
		public readonly Many<Variable> Variables = new Many<Variable>();
		public readonly Rows<Capture> Cells = new Rows<Capture>(); // of each: Cell, a register, or Cells, one of the function

		public EvalSite With(Dictionary<Name, Name> names)
		{
			if (Private == null)
				return this;

			var site = (EvalSite)MemberwiseClone();
			site.Private = new Dictionary<string, Name>();

			foreach (KeyValuePair<string, Name> one in Private)
				site.Private[one.Key] = names.ContainsKey(one.Value) ? names[one.Value] : one.Value;

			return site;
		}
	}

	// eval and with. The text of a direct eval is parsed with the scopes around the call as its parents and compiled like an arrow function there, whose cells
	// come from the site. Variables that such a text can name are in cells (Scope.OpenToEval).
	//
	// A name that a `with` or a var of such a text may answer first (Identifier.Dynamic) is looked for in the objects between its use and its variable: FindName
	// leaves the first that has it in a register, the holder. Code without eval and with has none of this.
	sealed partial class Compiler
	{
		readonly Many<EvalSite> m_Sites = new Many<EvalSite>();
		EvalSite m_Site; // of a text of eval: where it runs

		// ---- names that an object may have ----

		// The register with the object that has the name when the code runs, or undefined; -1 if none can.
		int Holder(Identifier id)
		{
			if (!id.Dynamic)
				return -1;

			int holder = -1, at = id.Start;
			var found = new Rows<int>();

			for (Scope s = m_Scope; s != null; s = s.Parent)
			{
				if (s.BodyDynamic != null && at >= s.BodyStart)
					LookInto(s.BodyDynamic, id, found, ref holder);

				if (id.Variable != null && id.Variable.Scope == s && s.Kind != ScopeKind.With && id.Variable.Kind != VariableKind.FunctionName)
					break;

				// The variable of a function in a block is that of the function around, whatever a `with` between them has.
				if (s.Dynamic != null && !(id.PassesCatch && s.Kind == ScopeKind.With))
					LookInto(s.Dynamic, id, found, ref holder);

				if (id.Variable != null && id.Variable.Scope == s && s.Kind != ScopeKind.With)
					break;

				if (s.IsEval)
					at = s.EvalAt;
			}

			Patch(found, Here);
			return holder;
		}

		void LookInto(Variable dynamic, Identifier id, Rows<int> found, ref int holder)
		{
			if (holder < 0)
				holder = Temporary();
			else
				found.Add(Emit(Op.JmpT, holder, 0, 0));

			int save = m_Next;
			Emit(Op.FindName, holder, InCell(dynamic) || !IsOwn(dynamic) ? ReadVariable(dynamic, Temporary()) : dynamic.Slot, Cache(id.Name));
			m_Next = save;
		}

		int ReadFrom(int holder, Identifier id, int to, bool orUndefined = false)
		{
			if (holder < 0)
				return ReadPlain(id, to, orUndefined);

			if (to < 0)
				to = Temporary();

			int none = Emit(Op.JmpF, holder, 0, 0);
			Emit(Op.GetHeld, to, holder, Cache(id.Name), orUndefined ? 1 : 0);
			int over = Emit(Op.Jmp, 0, 0, 0);
			Patch(none, Here);
			ReadPlain(id, to, orUndefined);
			Patch(over, Here);
			return to;
		}

		void WriteTo(int holder, Identifier id, int rk, bool declares)
		{
			if (holder < 0)
			{
				WritePlain(id, rk, declares);
				return;
			}

			int none = Emit(Op.JmpF, holder, 0, 0);
			Emit(Op.SetHeld, holder, Cache(id.Name), rk);
			int over = Emit(Op.Jmp, 0, 0, 0);
			Patch(none, Here);
			WritePlain(id, rk, declares);
			Patch(over, Here);
		}

		// The holder is found before the right side runs, which can change who has the name.
		int DynamicAssignment(AssignmentExpression a, Identifier id, Operator o, int to)
		{
			int made = Temporary(), holder = Holder(id);
			string name = id.Parenthesized ? null : id.Name;

			if (o == Operator.And || o == Operator.Or || o == Operator.Nullish)
			{
				ReadFrom(holder, id, made);
				int over = Emit(Op.OrJmp, made, made, 0, ShortCut(o));
				Named(a.Right, name, made);
				WriteTo(holder, id, made, false);
				Patch(over, Here);
			}
			else
			{
				if (o != Operator.None)
				{
					ReadFrom(holder, id, made);
					Compute(o, made, made, a.Right);
				}
				else
					Named(a.Right, name, made);

				WriteTo(holder, id, made, false);
			}

			return to < 0 ? made : Move(to, made);
		}

		void DeleteDynamic(Identifier id, int to)
		{
			int made = Temporary(), holder = Holder(id);

			if (holder < 0)
				Emit(Op.LoadK, holder = made, Constant(Value.Undefined), 0);

			if (Of(id) == null && (id.Name != "arguments" || !HasArguments()))
			{
				int none = Emit(Op.JmpT, holder, 0, 0);
				Emit(Op.LoadK, holder, Constant(Value.Of(m_Runtime.Global)), 0);
				Patch(none, Here);
				Emit(Op.Delete, made, holder, ~Constant(Value.Of(id.Name)));
			}
			else
			{
				int found = Emit(Op.JmpT, holder, 0, 0);
				Emit(Op.LoadK, made, Constant(Value.Of(false)), 0);
				int over = Emit(Op.Jmp, 0, 0, 0);
				Patch(found, Here);
				Emit(Op.Delete, made, holder, ~Constant(Value.Of(id.Name)));
				Patch(over, Here);
			}

			Move(to, made);
		}

		// The function f() and its this, which is the object of a with that has f.
		void DynamicCallee(Identifier id, int f)
		{
			int save = m_Next, holder = Holder(id);
			ReadFrom(holder, id, f);

			if (holder < 0)
				Emit(Op.LoadK, f + 1, Constant(Value.Undefined), 0);
			else
				Emit(Op.HeldThis, f + 1, holder, 0);

			m_Next = save;
		}

		// ---- with ----

		void With(WithStatement w)
		{
			int o = Expr(w.Object, Temporary());
			Emit(Op.ToObject, o, 0, 0);

			if (w.Scope != null)
			{
				w.Scope.Dynamic = w.Scope.Dynamic ?? new Variable { Name = "the object of a with", Kind = VariableKind.Const, Scope = w.Scope, Captured = true, Assigned = w.Scope.HasEval, Writes = w.Scope.HasEval ? 2 : 0 };
				NewVariable(w.Scope.Dynamic);
				WriteVariable(w.Scope.Dynamic, o, true);
				m_Scope = w.Scope;
			}

			Statement(w.Body);
		}

		// ---- eval ----

		// The object for the variables that a text of eval declares in this function.
		void OpenToEval(Scope scope)
		{
			if (!scope.DeclaresByEval || scope.Kind > ScopeKind.Arrow || scope.Kind < ScopeKind.Function)
				return;

			scope.Dynamic = EvalVariables(scope, scope.Dynamic);
		}

		// before: the condition of a loop is compiled twice, and what is in both finds the same one.
		Variable EvalVariables(Scope scope, Variable before = null)
		{
			Variable made = before ?? new Variable { Name = "the variables of eval", Kind = VariableKind.Const, Scope = scope, Captured = true, Assigned = true, Writes = 2 };
			NewVariable(made);
			int save = m_Next, o = Temporary();
			Emit(Op.EvalVariables, o, 0, 0);
			WriteVariable(made, o, true);
			m_Next = save;
			return made;
		}

		// eval(..) with the function in f and the arguments after f + 1. If it is no longer the eval of the language it is a call like any other, which follows.
		int DirectEval(EvalPlace place, int f, int special, int to, int count)
		{
			var site = new EvalSite { Scope = m_Scope, Place = place, Private = m_Private, File = m_File };
			int save = m_Next;
			Emit(Op.IsEval, special, f, 0);
			int other = Emit(Op.JmpF, special, 0, 0);

			if (count == 0)
				Emit(Op.LoadK, f + 2, Constant(Value.Undefined), 0);

			// this, arguments, new.target; `this` that super() has not made yet is a cell.
			Compiler owner = this;

			while (owner.m_Kind == FunctionKind.Arrow && owner.m_Parent != null)
				owner = owner.m_Parent;

			if (ThisIsInCell())
				Add(site, s_This, m_Kind == FunctionKind.Arrow ? new Capture { Index = CaptureOf(s_This) } : new Capture { From = CaptureFrom.Cell, Index = m_ThisCell });
			else
				This(special + 1);

			if (HasArguments())
			{
				site.HasArguments = true;
				ReadArguments(special + 2);
			}

			if (place.InClassField)
				Emit(Op.LoadK, special + 3, Constant(Value.Undefined), 0);
			else if (place.NewTarget && m_Kind != FunctionKind.Arrow)
				Emit(Op.GetNewTarget, special + 3, 0, 0);
			else if (place.NewTarget && (owner.m_NewTarget >= 0 || owner.m_Site != null))
				Emit(Op.GetUp, special + 3, CaptureOf(s_NewTarget), 0);
			else
				Emit(Op.LoadK, special + 3, Constant(Value.Undefined), 0);

			for (Scope s = m_Scope; s != null; s = s.Parent)
			{
				for (int k = 0; k < s.Count; k++)
					Add(site, s.Variables[k]);

				if (s.Dynamic != null)
					Add(site, s.Dynamic);

				if (s.BodyDynamic != null)
					Add(site, s.BodyDynamic);
			}

			if (place.SuperCall)
			{
				site.Class = owner.m_Class;
				site.FieldKeys = m_FieldKeys;

				// Those of classes before this one are gone.
				foreach (Node n in owner.m_Class.Body)
				{
					var p = n as PropertyDefinition;
					Variable key;

					if (p != null && m_FieldKeys != null && m_FieldKeys.TryGetValue(p, out key))
						Add(site, key);
				}

				if (m_Kind != FunctionKind.Arrow)
					Emit(Op.Callee, special + 4, 0, 0);
				else
					Emit(Op.GetUp, special + 4, CaptureOf(s_Callee), 0);
			}

			m_Sites.Add(site);
			Emit(Op.DirectEval, to, f + 2, special + 1, count < 0 && ~count == 0 ? 1 : 0);
			Emit(Op.Site, m_Sites.Count - 1, 0, 0);
			int over = Emit(Op.Jmp, 0, 0, 0);
			Patch(other, Here);
			m_Next = save;
			return over;
		}

		void Add(EvalSite site, Variable v)
		{
			if (v.Holder != null || v.IsOutside || v.IsGlobal)
				return;

			if (!IsOwn(v))
				Add(site, v, new Capture { Index = CaptureOf(v) });
			else if (v.Slot >= 0 && InCell(v))
				Add(site, v, new Capture { From = CaptureFrom.Cell, Index = v.Slot });
		}

		static void Add(EvalSite site, Variable v, Capture c)
		{
			site.Variables.Add(v);
			site.Cells.Add(c);
		}

		int ReadArguments(int to)
		{
			if (m_Kind != FunctionKind.Arrow && m_Arguments >= 0)
				return to < 0 ? m_Arguments : Move(to, m_Arguments);

			if (m_Kind != FunctionKind.Arrow && m_ArgumentsStay)
			{
				Emit(Op.MakeArguments, to = to < 0 ? Temporary() : to, 0, 0);
				return to;
			}

			if (to < 0)
				to = Temporary();

			Emit(Op.GetUp, to, CaptureOf(s_Arguments), 0);
			return to;
		}

		// The function of a text of eval, and the variables whose cells it wants, in their order. refused: what is wrong with the text, as in CompileScript.
		public static FunctionCode CompileEval(Runtime runtime, string source, EvalSite site, out Many<Variable> captured, out Dictionary<Variable, ScriptVariable> bindings, out JsError refused)
		{
			captured = null;
			bindings = null;
			refused = null;
			const string file = "<anonymous>";
			ParseError error;
			Program program = Parser.Parse(source, new ParserOptions { GoesOn = runtime.CompilesOn, Outer = site.Scope, Place = site.Place, Names = site.Place.Names, PrivateNames = site.Private != null ? site.Private.Keys : null, IsTaken = name => IsTaken(runtime, site, name) }, out error);

			if (program == null)
			{
				refused = Refused(error, file);
				return null;
			}

			RefuseForms(program, source, file);
			Scope own = program.Scope, around = Around(site);

			bool isGlobal = around.Kind == ScopeKind.Script && !around.IsEval;
			var c = new Compiler(runtime, null, own, FunctionKind.Arrow, null) { m_Source = source, m_SourceName = file, m_Private = site.Private, m_Site = site, m_File = site.File, m_Class = site.Class, m_FieldKeys = site.FieldKeys };

			c.m_Completion = c.Temporary();
			c.Emit(Op.LoadK, c.m_Completion, c.Constant(Value.Undefined), 0);

			if (isGlobal && !own.Strict)
				c.CheckFunctions(own);

			for (int k = 0; k < own.Count; k++)
			{
				Variable v = own.Variables[k];

				if (!v.IsOutside)
					continue;

				// A var cannot pass a let of the same name on its way out.
				if (IsTaken(site, v.Name, around))
					refused = Refused(new ParseError { Message = "Identifier '" + v.Name + "' has already been declared", Line = 1, Column = 1 }, file);

				if (refused != null || isGlobal && (refused = runtime.CheckDeclaration(v.Name, true)) != null)
					return null;

				if (isGlobal)
				{
					if (v.Kind == VariableKind.Var)
						c.Emit(Op.DeclareGlobal, 0, c.Cache(v.Name), 0);
				}
				else if (c.KnownAround(v.Name, around) == null && v.Kind == VariableKind.Var)
					c.DeclareIn(around, v.Name, -1);
			}

			c.m_Around = isGlobal ? null : around;
			c.Prologue(own);
			c.Statements(program.Body);
			c.Emit(Op.Ret, c.m_Completion, 0, 0);

			if ((refused = c.m_Refused) != null)
				return null;

			FunctionCode code = c.Finish("", 0, false);
			code.Eval = true;
			SetSource(code, source, file);
			code.IsTop = true;
			captured = c.m_Captured;
			bindings = c.m_Bindings;
			return code;
		}

		static Scope Around(EvalSite site)
		{
			Scope around = site.Scope.Function;

			while (around.IsEval && !around.Strict)
				around = around.Parent.Function; // a text in a text that is not strict

			return around;
		}

		static bool IsTaken(Runtime runtime, EvalSite site, string name)
		{
			Scope around = Around(site);
			return IsTaken(site, name, around) || around.Kind == ScopeKind.Script && !around.IsEval && runtime.IsLexical(name);
		}

		Scope m_Around; // the function around the call of eval, or null for a script

		static bool IsTaken(EvalSite site, string name, Scope around)
		{
			// In a default the parameters are such names too.
			bool inDefault = site.Place.At < around.BodyStart && !site.Scope.IsEval;

			for (Scope s = site.Scope; ; s = s.Parent)
			{
				Variable v = s.FindHere(name);

				if (s == around && inDefault && (v != null && v.Kind == VariableKind.Parameter || name == "arguments" && s.Kind == ScopeKind.Function) || v != null && !v.IsOutside && !(s == around && inDefault) && (v.Kind == VariableKind.Let || v.Kind == VariableKind.Const || v.Kind == VariableKind.Class || v.Kind == VariableKind.Import || v.Kind == VariableKind.Function && s != around))
					return true;

				if (s == around)
					return false;
			}
		}

		Variable KnownAround(string name, Scope around)
		{
			Variable v = around.FindHere(name);

			// What the body declares is not there yet for a text in a default.
			if (v != null && v.Kind != VariableKind.Parameter && InDefault(around))
				return null;

			// A var of the body is another variable than the parameter.
			return v == null || v.Body == null && (v.Kind == VariableKind.FunctionName || v.Kind == VariableKind.Parameter && around.BodyDynamic != null && !InDefault(around)) ? null : v.Body ?? v;
		}

		bool InDefault(Scope around) { return m_Site.Place.At < around.BodyStart && !m_Site.Scope.IsEval; }

		// value -1: a var, which leaves alone what is there.
		void DeclareIn(Scope around, string name, int value)
		{
			Variable dynamic = InDefault(around) ? around.Dynamic : around.BodyDynamic ?? around.Dynamic;

			if (dynamic == null)
				throw NotYet("a var in an eval at this place");

			int save = m_Next;
			bool isArguments = value < 0 && name == "arguments" && around.Kind == ScopeKind.Function && HasArguments(); // a var of this name is the object that is there
			Emit(Op.DeclareIn, ReadVariable(dynamic, Temporary()), Cache(name), isArguments ? ReadArguments(Temporary()) : value < 0 ? 0 : value, isArguments ? 2 : value < 0 ? 0 : 1);
			m_Next = save;
		}

		// A function at the top of a text of eval.
		void DeclareOutside(FunctionNode f, int value)
		{
			Variable known = m_Around != null ? KnownAround(f.Id.Name, m_Around) : null;

			if (known != null)
				WriteVariable(known, value, true);
			else if (m_Around != null)
				DeclareIn(m_Around, f.Id.Name, value);
			else
				Emit(Op.DeclareGlobal, 0, Cache(f.Id.Name), value, 1);
		}
	}

	sealed partial class Runtime
	{
		// The object with the variables that eval declared in a function: never the `this` of a call.
		sealed class EvalVariables { }

		JsFunction m_Eval;
		bool CanEvaluate() { return true; }

		// this, arguments, new.target and for super() the constructor are in Stack[special] .. isList: eval(...all), whose arguments begin at the register `argument`.
		bool DirectEval(EvalSite site, int bp, Value text, bool isList, int argument, int special, int to)
		{
			if (isList && m_Frames[m_FrameCount - 1].Open <= m_Frames[m_FrameCount - 1].Base + argument)
				text = Value.Undefined;

			if (!text.IsText)
				return Return(to, text);

			string source = Rope.TextOf(text.Object);
			JsFunction self = m_Frames[m_FrameCount - 1].Function;
			Many<Variable> captured;
			Dictionary<Variable, ScriptVariable> bindings;
			FunctionCode code;
			JsError refused;

			if (!MayCompile(source))
				return false;

			try
			{
				code = Compiler.CompileEval(this, source, site, out captured, out bindings, out refused);
			}
			catch (JsError e)
			{
				code = null;
				captured = null;
				bindings = null;
				refused = e;
			}
			catch (NotSupportedException e)
			{
				return Fail("SyntaxError", e.Message);
			}

			if (refused != null)
				return !m_Stopped && Fail("SyntaxError", refused.Text != null && refused.Text.StartsWith("SyntaxError: ") ? refused.Text.Substring(13) : refused.Message);

			var cells = new Cell[captured.Count];
			Charge(JsFunction.Bytes + 48 * cells.Length);

			for (int k = 0; k < cells.Length; k++)
			{
				Variable v = captured[k];
				ScriptVariable of;
				int at = site.Variables.IndexOf(v);

				if (at >= 0)
					cells[k] = site.Cells.Items[at].From == CaptureFrom.Cell ? Stack[bp + site.Cells.Items[at].Index].Object as Cell : self.Cells[site.Cells.Items[at].Index];
				else if (bindings.TryGetValue(v, out of))
					cells[k] = of.Cell;
				else if (v.Scope == null)
					cells[k] = new Cell { Value = v.Name == "this" ? Stack[special] : v.Name == "arguments" ? Stack[special + 1] : v.Name == "new.target" ? Stack[special + 2] : v.Name == "the constructor" ? Stack[special + 3] : Value.Undefined };

				cells[k] = cells[k] ?? new Cell { Value = Value.Of(Tag.Hole, null) };
			}

			return CallWith(new JsFunction { Code = code, Cells = cells, Name = "", Home = self.Home }, Value.Undefined, 0, default(Value), to);
		}

		// Whether an object answers a name: of a with not those of its Symbol.unscopables.
		bool FindName(Value of, Name name, int to)
		{
			var o = (JsObject)ObjectOf(ref of);
			bool found;

			if (!HasKey(o, -1, name, out found))
				return false;

			if (found && !(o.Data is EvalVariables))
			{
				int own, before;

				if (!Hold(1, out own, out before))
					return false;

				bool ok = Get(ref of, SymbolUnscopables, own);

				if (ok && Stack[own].HasProperties)
				{
					Value not = Stack[own];
					ok = Get(ref not, name, own);
					found = !Stack[own].Truthy;
				}

				m_NativeTop = before;

				if (!ok)
					return false;
			}

			return Return(to, found ? of : Value.Undefined);
		}

		// orUndefined: for typeof. It can be gone since FindName.
		bool GetHeld(Value holder, Name name, bool orUndefined, int to)
		{
			bool found;

			if (!HasKey(ObjectOf(ref holder), -1, name, out found))
				return false;

			if (!found && !orUndefined && m_Frames[m_FrameCount - 1].Function.Code.Strict)
				return Fail("ReferenceError", LeftOut.NotDefined(name.ToString()));

			return found ? Get(ref holder, name, to) : Return(to, Value.Undefined);
		}

		bool SetHeld(Value holder, Name name, Value value)
		{
			bool found;

			if (!HasKey(ObjectOf(ref holder), -1, name, out found))
				return false;

			if (!found && m_Frames[m_FrameCount - 1].Function.Code.Strict)
				return Fail("ReferenceError", LeftOut.NotDefined(name.ToString()));

			return Put(ref holder, name, ref value);
		}
	}
}
#else // left out
using System.Collections.Generic;
using JsEngine.Parsing;

namespace JsEngine
{
	sealed class EvalSite
	{
		public readonly Dictionary<string, Name> Private = null;
		public EvalSite With(Dictionary<Name, Name> names) { throw LeftOut.Never(); }
	}

	// The parser marks no call and no name for it: ParserOptions.HasEval.
	sealed partial class Compiler
	{
		static readonly Many<EvalSite> m_Sites = new Many<EvalSite>();
		readonly EvalSiteOfText m_Site = null;
		sealed class EvalSiteOfText { public readonly bool HasArguments = false; }

		int Holder(Identifier id) { return -1; }
		int ReadFrom(int holder, Identifier id, int to, bool orUndefined = false) { return ReadPlain(id, to, orUndefined); }
		void WriteTo(int holder, Identifier id, int rk, bool declares) { WritePlain(id, rk, declares); }
		int DynamicAssignment(AssignmentExpression a, Identifier id, Operator o, int to) { throw LeftOut.Never(); }
		void DeleteDynamic(Identifier id, int to) { throw LeftOut.Never(); }
		void DynamicCallee(Identifier id, int f) { throw LeftOut.Never(); }
		void With(WithStatement w) { throw LeftOut.Never(); }
		Variable EvalVariables(Scope scope, Variable before) { throw LeftOut.Never(); }
		void OpenToEval(Scope scope) { throw LeftOut.Never(); }
		int DirectEval(EvalPlace place, int f, int special, int to, int count) { throw LeftOut.Never(); }
		void DeclareOutside(FunctionNode f, int value) { throw LeftOut.Never(); }

		int ReadArguments(int to)
		{
			if (m_Kind != FunctionKind.Arrow && m_Arguments >= 0)
				return to < 0 ? m_Arguments : Move(to, m_Arguments);

			if (m_Kind != FunctionKind.Arrow && m_ArgumentsStay)
			{
				Emit(Op.MakeArguments, to = to < 0 ? Temporary() : to, 0, 0);
				return to;
			}

			if (to < 0)
				to = Temporary();

			Emit(Op.GetUp, to, CaptureOf(s_Arguments), 0);
			return to;
		}
	}

	sealed partial class Runtime
	{
		sealed class EvalVariables { }
		JsFunction m_Eval;
		bool CanEvaluate() { return Fail("EvalError", LeftOut.Why("Code from a text (eval, new Function)", LeftOut.Eval)); }
		bool FindName(Value of, Name name, int to) { throw LeftOut.InFile("with", LeftOut.Eval); }
		bool GetHeld(Value holder, Name name, bool orUndefined, int to) { throw LeftOut.InFile("with", LeftOut.Eval); }
		bool SetHeld(Value holder, Name name, Value value) { throw LeftOut.InFile("with", LeftOut.Eval); }
		bool DirectEval(EvalSite site, int bp, Value text, bool isList, int argument, int special, int to) { throw LeftOut.Never(); }
	}
}
#endif
