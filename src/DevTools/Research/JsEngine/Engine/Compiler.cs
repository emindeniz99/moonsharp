#pragma warning disable 0162 // m_Reload is a constant in a finished game
using System;
using System.Collections.Generic;
using JsEngine.Parsing;

namespace JsEngine
{
	// Register code from the parser's tree. What is not there yet raises NotSupportedException here, before anything runs.
	//
	// A variable is in a register. One that another function uses, or that may be read before its declaration ran, is in a cell in that register.
	sealed partial class Compiler
	{
		// What a break or a return leaves: a loop, a switch, a statement with a label, or a try with a finally.
		sealed class Loop
		{
			public readonly Rows<int> Breaks = new Rows<int>(), Continues = new Rows<int>();
			public bool IsLoop, IsSwitch;
			public List<string> Labels;

			// For a finally: the register that says how it was entered (Kind), the one after it with the value, the jumps to it, and what goes on after it.
			public bool IsFinally;
			public int Kind;
			public Rows<int> Entries;
			public Rows<Exit> Exits;

			// For for-of: the register of the iterator, which has to be closed when the loop is left early.
			public int Iterator = -1;
			public bool IsAsync;
		}

		// What a compiler collects before Finish copies it: the function after it takes the same lists, which have their size by then.
		sealed class Lists
		{
			public readonly Many<Scope> Scopes = new Many<Scope>();
			public readonly Rows<Instr> Code = new Rows<Instr>();
			public readonly Rows<Value> K = new Rows<Value>();
			public readonly Many<Name> Names = new Many<Name>();
			public readonly Many<FunctionCode> Functions = new Many<FunctionCode>();
			public readonly Rows<Capture> Captures = new Rows<Capture>();
			public readonly Many<Variable> Captured = new Many<Variable>();
			public readonly Rows<Capture> Taken = new Rows<Capture>();
			public readonly Many<Variable> TakenVariables = new Many<Variable>();
			public readonly Many<ObjectLiteral> Objects = new Many<ObjectLiteral>();
			public readonly Many<PatternCode> Patterns = new Many<PatternCode>();
			public readonly Many<ClassCode> Classes = new Many<ClassCode>();
			public readonly Many<Loop> Loops = new Many<Loop>();
			public readonly Rows<Handler> Handlers = new Rows<Handler>();
			public readonly Rows<int> Positions = new Rows<int>();
			public readonly Many<Identifier> ParameterFields = new Many<Identifier>();
			public readonly Many<Variable> InRegisters = new Many<Variable>();
			public readonly Many<Variable> Held = new Many<Variable>();
			public Dictionary<string, int> Constants; // null until a function has more than Searched

			public void Clear()
			{
				Scopes.Clear();
				Code.Clear();
				K.Clear();
				Names.Clear();
				Functions.Clear();
				Captures.Clear();
				Captured.Clear();
				Taken.Clear();
				TakenVariables.Clear();
				Objects.Clear();
				Patterns.Clear();
				Classes.Clear();
				Loops.Clear();
				Handlers.Clear();
				Positions.Clear();
				ParameterFields.Clear();
				InRegisters.Clear();
				Held.Clear();

				if (Constants != null)
					Constants.Clear();
			}
		}

		enum ExitKind { Break, Continue, Return }

		struct Exit
		{
			public ExitKind Kind;
			public Loop Loop;
		}

		// How a finally is entered when it was not one of its Exits, whose numbers begin at 2.
		public const int EnteredAtEnd = 0, EnteredByError = 1;

		// What an arrow function takes from the function around it by value, since nobody can assign to it.
		public static Variable ThisVariable { get { return s_This; } }
		static readonly Variable s_This = new Variable { Name = "this" }, s_Arguments = new Variable { Name = "arguments" }, s_NewTarget = new Variable { Name = "new.target" },
			s_Callee = new Variable { Name = "the constructor" };

#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD
		Reloading m_Reload; // for a module that can get another text while it runs, else null
#else
		const Reloading m_Reload = null; // and the C# compiler leaves out what asks for it
#endif
		readonly Runtime m_Runtime; // for its table of names
		readonly Compiler m_Parent;
		readonly FunctionKind m_Kind;
		// The function's scope, and those of the class fields that are compiled into it.
		readonly Many<Scope> m_Scopes;
		ClassNode m_Class; // of a constructor: its fields
		Dictionary<string, Name> m_Private; // the #names of the class that this function stands in
		// Computed names of fields are evaluated once, with the class: each in a variable that no script sees.
		Dictionary<PropertyDefinition, Variable> m_FieldKeys; // null until a class has one
		readonly bool m_Strict;
		Rows<int> m_StrictPlaces;
		Scope m_Scope;
		readonly Rows<Instr> m_Code;
		readonly Rows<Value> m_K;
		const int Searched = 16; // so many constants are looked through; those after them are in a dictionary
		// Lists.Constants: a text, or BitsOf a number: a dictionary of double would be 20 KB of machine code
		readonly Lists m_Lists;
		readonly Stack<Lists> m_Free; // for the next function
		readonly Many<Name> m_Names;
		Dictionary<string, int> m_GlobalCaches; // null in a function of ordinary length
		bool m_JumpsTooFar;
		readonly Many<FunctionCode> m_Functions;
		readonly Rows<Capture> m_Captures;
		readonly Many<Variable> m_Captured;
		readonly Rows<Capture> m_Taken;
		readonly Many<Variable> m_TakenVariables;
		readonly Many<ObjectLiteral> m_Objects;
		readonly Many<PatternCode> m_Patterns;
		readonly Many<ClassCode> m_Classes;
		readonly Many<Loop> m_Loops;
		readonly Rows<Handler> m_Handlers;
		readonly Rows<int> m_Positions;
		readonly Many<Identifier> m_ParameterFields;
		readonly Many<Variable> m_InRegisters;
		List<string> m_Labels; // before the next statement
		Rows<int> m_Chain; // the jumps of the ?. of the chain that is compiled now
		string m_NameHint; // for a function without a name: let f = function () { }
		string m_Source, m_SourceName;
		int m_Position, m_Try, m_Length, m_Arguments = -1, m_Generator = -1;
		bool m_IsAsync, m_IsGenerator, m_ArgumentsStay;
		Variable m_Rest; // a rest parameter that needs no array as long as it is only spread
		bool m_RestIsRead;
		// Registers for the arrow functions in it: a cell with `this` in a constructor of a class with extends, whose super() an arrow function may call; new.target; the function itself.
		bool m_InField; // new.target is undefined
		int m_ThisCell = -1, m_NewTarget = -1, m_Callee = -1;
		bool m_ThisIsThere = true; // false in a constructor of a class with extends until super() surely ran
		int m_Next = 1, m_Max = 1;
		readonly DebugNotes m_Notes; // for a debugger, else null
		readonly Program m_Program;
		// In a loop: what this function took by value and the loop uses, each in a register from before the loop.
		const int MostHeld = 6;
		readonly Many<Variable> m_Held;
		int m_FirstHeld;
		int m_Completion = -1; // of a program: the register with the value of the last statement

		Compiler(Runtime runtime, Compiler parent, Scope scope, FunctionKind kind, Program program = null, string file = null, bool isDebugged = false)
		{
			m_Free = parent != null ? parent.m_Free : (Stack<Lists>)(runtime.CompilerLists ?? (runtime.CompilerLists = new Stack<Lists>()));
			m_Lists = m_Free.Count > 0 ? m_Free.Pop() : new Lists();
			m_Scopes = m_Lists.Scopes;
			m_Code = m_Lists.Code;
			m_K = m_Lists.K;
			m_Names = m_Lists.Names;
			m_Functions = m_Lists.Functions;
			m_Captures = m_Lists.Captures;
			m_Captured = m_Lists.Captured;
			m_Taken = m_Lists.Taken;
			m_TakenVariables = m_Lists.TakenVariables;
			m_Objects = m_Lists.Objects;
			m_Patterns = m_Lists.Patterns;
			m_Classes = m_Lists.Classes;
			m_Loops = m_Lists.Loops;
			m_Handlers = m_Lists.Handlers;
			m_Positions = m_Lists.Positions;
			m_ParameterFields = m_Lists.ParameterFields;
			m_InRegisters = m_Lists.InRegisters;
			m_Held = m_Lists.Held;
			m_Notes = (parent != null ? parent.m_Notes != null : isDebugged) ? runtime.Debugger.NewNotes() : null;
			m_File = parent != null ? parent.m_File : file;
			m_Source = parent != null ? parent.m_Source : null;
			m_SourceName = parent != null ? parent.m_SourceName : file;
			m_Frame = parent != null ? parent.m_Frame : null;
			m_Program = parent != null ? parent.m_Program : program;
			m_Bindings = parent != null ? parent.m_Bindings : file == null ? new Dictionary<Variable, ScriptVariable>() : null;
			m_Runtime = runtime;
			m_Parent = parent;
			m_Kind = kind;
			m_Scopes.Add(scope);
			m_Scope = scope;
			m_Strict = scope.Strict;

			if (parent != null)
			{
				m_Private = parent.m_Private;
#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD
				m_Reload = parent.m_Reload;
#endif
				m_Depth = parent.m_Depth;
				m_Types = parent.m_Types;
				m_LateFile = parent.m_LateFile;
				m_FieldKeys = parent.m_FieldKeys;
				m_Decorated = parent.m_Decorated;
			}
		}

		// A script as a function of its own. What it declares at its top others see: var and functions as properties of the global object, let, const and class in
		// cells that the runtime keeps. isEval: those are its own, and what it adds to the global object can be deleted. frame: variables that a debugger lets it use.
		// parameters: the source is the body of a function with these, and the script gives the function.
		public static JsFunction CompileScript(Runtime runtime, string source, bool typeScript, bool isEval, string file = "<anonymous>", Dictionary<string, ScriptVariable> frame = null, string[] parameters = null)
		{
			JsError refused;
			JsFunction f = CompileScript(runtime, source, typeScript, isEval, file, frame, parameters, out refused);

			if (refused != null)
				throw refused;

			return f;
		}

		// For a text that a script gives: it can catch the error, so what is wrong with a text comes back and is not thrown. IL2CPP takes 10 to 30 us for a .NET exception. Thrown
		// are only a text that is too long or too deep and what is not there yet.
		public static JsFunction CompileScript(Runtime runtime, string source, bool typeScript, bool isEval, string file, Dictionary<string, ScriptVariable> frame, string[] parameters, out JsError refused)
		{
			refused = null;
			ParseError error;
			ParserOptions options = OptionsFor(runtime, file, typeScript);
			options.Parameters = parameters;

			if (frame == null)
				MayBeLate(options, runtime, source);

			Program program = Parser.Parse(source, options, out error);

			if (program == null)
			{
				refused = Refused(error, file);
				return null;
			}

			RefuseForms(program, source, file);
			var c = new Compiler(runtime, null, program.Scope, FunctionKind.Function, program, null, runtime.Debugger != null && !isEval) { m_Source = source, m_SourceName = file, m_Frame = frame, m_Types = typeScript ? new TypeScriptFile() : null, m_LateFile = options.Late ? new LateFile(source, file, null, options) : null };
			var added = new Many<ScriptVariable>();

			if (parameters != null)
				c.m_File = file; // import() in it

			for (int k = 0; k < program.Scope.Count; k++)
			{
				Variable v = program.Scope.Variables[k];
				bool isGlobal = (v.Kind == VariableKind.Var || v.Kind == VariableKind.Function) && !(isEval && program.Scope.Strict);

				if ((!isEval || isGlobal) && (refused = runtime.CheckDeclaration(v.Name, isGlobal)) != null)
					return null;

				if (isGlobal)
					v.IsGlobal = true;
				else if (!isEval || v.Captured)
				{
					c.External(v);
					added.Add(new ScriptVariable { Variable = v, IsConstant = v.Kind == VariableKind.Const, Cell = new Cell { Value = Value.Of(Tag.Hole, null) } });
				}
			}

			for (int k = 0; k < added.Count; k++)
				c.m_Bindings[added[k].Variable] = added[k];

			c.m_Completion = c.Temporary();
			c.Emit(Op.LoadK, c.m_Completion, c.Constant(Value.Undefined), 0);

			if (!isEval || !program.Scope.Strict)
				c.CheckFunctions(program.Scope);

			for (int k = 0; k < program.Scope.Count; k++)
				if (program.Scope.Variables[k].Kind == VariableKind.Var && program.Scope.Variables[k].IsGlobal)
					c.Emit(Op.DeclareGlobal, 0, c.Cache(program.Scope.Variables[k].Name), 0);

			c.Prologue(program.Scope);
			c.Statements(program.Body);
			c.Emit(Op.Ret, c.m_Completion, 0, 0);

			if ((refused = c.m_Refused) != null)
				return null;

			FunctionCode code = c.Finish("", 0, false);
			code.Eval = isEval;
			SetSource(code, source, file);
			code.IsTop = true;
			var cells = new Cell[c.m_Captured.Count];

			for (int k = 0; k < cells.Length; k++)
				cells[k] = c.m_Bindings[c.m_Captured[k]].Cell;

			if (!isEval)
			{
				code.Record = RecordOf(program.Scope, c.m_Captured);
				runtime.Declare(added);
			}

			if (code.Debug != null)
				runtime.Debugger.Loaded(code);

			LetGoOfTree(code);

			if (options.Room != null)
				runtime.GiveBack(options.Room);

			options.Room = null;
			return new JsFunction { Code = code, Cells = cells, Name = "" };
		}

		static ScriptRecord RecordOf(Scope scope, Many<Variable> captured)
		{
			var record = new ScriptRecord { Names = new string[scope.Count], Kinds = new VariableKind[scope.Count], Cells = new string[captured.Count] };

			for (int k = 0; k < scope.Count; k++)
			{
				record.Names[k] = scope.Variables[k].Name;
				record.Kinds[k] = scope.Variables[k].Kind;
			}

			for (int k = 0; k < captured.Count; k++)
				record.Cells[k] = captured[k].Name;

			return record;
		}

		public static ParserOptions OptionsFor(Runtime runtime, string file, bool typeScript)
		{
			var options = new ParserOptions { TypeScript = typeScript, GoesOn = runtime.CompilesOn, Names = new NameTable() };
			SetJsx(options, runtime, file);
			return options;
		}

		// Its functions can wait until somebody calls them. Not those in a file with JSX, whose reader is there only once.
		static void MayBeLate(ParserOptions options, Runtime runtime, string source)
		{
			options.Late = runtime.Debugger == null && runtime.HeapRecorder == null && runtime.HasMuchText(source) && !HasJsx(options);
			options.Room = options.Late ? runtime.TakeParserRoom() : null;
		}

		// All functions of a script are asked for before anything of it is declared.
		void CheckFunctions(Scope scope)
		{
			for (int k = 0; k < scope.FunctionCount; k++)
				Emit(Op.DeclareGlobal, 0, Cache(scope.Functions[k].Id.Name), 0, 2);
		}

		readonly Dictionary<Variable, ScriptVariable> m_Bindings; // the cells of scripts that its code uses
		Dictionary<string, ScriptVariable> m_Frame;

		// The variable that a name means; null for a property of the global object.
		Variable Of(Identifier id)
		{
			if (m_Reload != null && m_Parent == null)
				m_Reload.Reads.Add(id);

			Variable v = id.Variable;

			if (v != null)
				return v.IsGlobal ? null : v;

			ScriptVariable other;

			// A let of an earlier script. A module or a function of the library finds it at run time.
			if (m_Bindings == null || !(m_Frame != null && m_Frame.TryGetValue(id.Name, out other)) && !m_Runtime.FindScriptVariable(id.Name, out other))
				return null;

			m_Bindings[other.Variable] = other;
			other.Variable.IsExternal = true;
			return other.Variable;
		}

		JsError Refused(string message)
		{
			int line, column;
			Places.LineOf(m_Source, m_Position, out line, out column);
			return Refused(new ParseError { Message = message, Offset = m_Position, Line = line, Column = column }, m_SourceName);
		}

		internal static JsError Refused(ParseError error, string file)
		{
			string text = "SyntaxError: " + error.Message, place = Places.Text(file, error.Line, error.Column);
			return new JsError(text + " (" + place + ")") { Text = text, Name = "SyntaxError", File = file, Line = error.Line, Column = error.Column, ScriptStack = text + "\n    at " + place };
		}

		static void SetSource(FunctionCode code, string source, string file)
		{
			code.Source = source;
			code.File = file;

			foreach (FunctionCode inner in code.Functions)
				SetSource(inner, source, file);
		}

		static void Refuse(string message, int offset, string source, string file) { throw RefusedAt(message, offset, source, file); }

		public static JsError RefusedAt(string message, int offset, string source, string file)
		{
			var error = new ParseError { Message = message, Offset = offset };
			error.Line = SourceText.LineOf(source, offset, out error.Column);
			return Refused(error, file);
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

		static readonly EvalSite[] s_NoSites = new EvalSite[0];

		static Exception NotYet(string what) { return new NotSupportedException(what + " is not there yet"); }

		// ---- functions ----

		int Function(FunctionNode f, string name, ClassNode c = null)
		{
			if (f.DecoratorAt > 0)
				Refuse("Parameters have decorators only in the older kind, `experimentalDecorators`, which is not supported: use those of the standard, for classes, methods, accessors and fields", f.DecoratorAt, m_Source, m_SourceName);

			if (f.Late != null)
			{
				m_Functions.Add(LateCodeOf(f, name));
				return m_Functions.Count - 1;
			}

			var inner = new Compiler(m_Runtime, this, f.Scope, f.FunctionKind) { m_Class = c, m_IsAsync = f.Async, m_IsGenerator = f.Generator };
			m_Functions.Add(inner.Body(f, name));
			return m_Functions.Count - 1;
		}

		bool m_Tangled; // defaults, patterns or a rest among the parameters
		HashSet<Variable> m_Waiting; // the parameters, and the variables of a loop, that have no value yet where the code is

		// Whether to look for the target runs code.
		static bool FindsTarget(Node target)
		{
			Node to = target is AssignmentPattern ? ((AssignmentPattern)target).Left : target;
			return to.Kind == NodeKind.MemberExpression;
		}

		static bool IsPlain(Expression e) { return e.Kind == NodeKind.NumericLiteral || e.Kind == NodeKind.StringLiteral || e.Kind == NodeKind.BooleanLiteral || e.Kind == NodeKind.NullLiteral || e.Kind == NodeKind.Identifier || e.Kind == NodeKind.MemberExpression && !((MemberExpression)e).Computed && (((MemberExpression)e).Object.Kind == NodeKind.ThisExpression || IsPlain(((MemberExpression)e).Object)); }

		FunctionCode Body(FunctionNode f, string name)
		{
			m_Position = f.Start;
			m_ThisIsThere = m_Kind != FunctionKind.DerivedConstructor;
			int count = f.Params.Length;
			m_Tangled = !f.SimpleParameters;

			// constructor(private x): a parameter that becomes a field.
			for (int k = 0; k < count; k++)
				if (f.Params[k].Kind == NodeKind.TSParameterProperty)
				{
					f.Params[k] = ((TSParameterProperty)f.Params[k]).Parameter;

					if (!(Target(f.Params[k]) is Identifier))
						Refuse("A parameter property needs a name and not a pattern", f.Params[k].Start, m_Source, m_SourceName);

					m_ParameterFields.Add((Identifier)Target(f.Params[k]));
				}

			bool rest = count > 0 && f.Params[count - 1].Kind == NodeKind.RestElement;
			int first = Temporary(count);

			while (m_Length < count && f.Params[m_Length].Kind != NodeKind.RestElement && f.Params[m_Length].Kind != NodeKind.AssignmentPattern)
				m_Length++;

			for (int k = 0; k < f.Scope.Count; k++)
				f.Scope.Variables[k].Slot = -1;

			m_ArgumentsStay = f.Scope.UsesArguments && m_Kind != FunctionKind.Arrow && ArgumentsCanStay(f);

			if (f.Scope.UsesArguments && m_Kind != FunctionKind.Arrow && !m_ArgumentsStay)
				m_Arguments = Temporary();

			if (m_IsAsync || m_IsGenerator)
				m_Generator = Temporary();

			if (f.Scope.ArrowsUseThis && m_Kind != FunctionKind.Arrow)
			{
				if (m_Kind == FunctionKind.DerivedConstructor)
				{
					Emit(Op.NewCell, m_ThisCell = Temporary(), 0, 0, 1);
					Emit(Op.Callee, m_Callee = Temporary(), 0, 0);
				}

				if (f.Scope.UsesNewTarget || m_Kind == FunctionKind.DerivedConstructor)
					Emit(Op.GetNewTarget, m_NewTarget = Temporary(), 0, 0);
			}

			// An error in an async function, also one in its parameters, is one of its promise.
			bool answers = m_IsAsync && !m_IsGenerator;

			if (answers)
				Emit(Op.StartAsync, 0, 0, 0);

			int start = Here;
			CountLong(f);

			// In code that is not strict arguments[0] is the first parameter itself: if both can be seen, the parameters are in cells and the object holds these.
			bool mapped = m_Arguments >= 0 && m_Kind != FunctionKind.Arrow && !m_Strict && f.SimpleParameters && count > 0;

			if (mapped)
			{
				bool changes = f.Scope.ArgumentsGoOut > 0;

				// The variable of a parameter can be one of a function in the body with the same name.
				for (int k = 0; k < count; k++)
				{
					Variable v = Of((Identifier)Target(f.Params[k]));
					changes |= v.Assigned || v.LastVar >= 0 || v.Kind != VariableKind.Parameter;
				}

				mapped = changes;

				for (int k = 0; k < count && mapped; k++)
				{
					Variable v = Of((Identifier)Target(f.Params[k]));
					v.Captured = v.Assigned = true;
				}
			}

			for (int k = 0; k < count; k++)
			{
				Node p = Target(f.Params[k]);

				if (p.Kind != NodeKind.Identifier)
					continue;

				Variable v = Of((Identifier)p);

				if (!InCell(v) || f.SimpleParameters)
					v.Slot = first + k;

				if (!InCell(v))
					m_InRegisters.Add(v);
			}

			if (rest && m_Arguments < 0)
			{
				Node p = Target(f.Params[count - 1]);
				Variable v = p.Kind == NodeKind.Identifier ? Of((Identifier)p) : null;

				// LastVar: a var of the same name writes it.
				if (v != null && v.Kind == VariableKind.Parameter && !InCell(v) && !v.Captured && !v.Assigned && v.LastVar < 0)
					m_Rest = m_IsAsync || m_IsGenerator || m_Notes != null ? null : v; // a frame that is saved has its arguments in itself
			}

			if (!f.SimpleParameters)
			{
				for (int k = 0; k < f.Scope.Count; k++)
				{
					Variable v = f.Scope.Variables[k];

					if (v.Kind != VariableKind.Parameter)
						continue;

					m_Waiting = m_Waiting ?? new HashSet<Variable>();
					m_Waiting.Add(v);

					if (v.Slot < 0)
						NewVariable(v);
				}
			}
			else
			{
				for (int k = 0; k < f.Scope.Count; k++)
				{
					Variable v = f.Scope.Variables[k];

					if (v.Slot >= 0 && InCell(v))
						Emit(Op.CellFrom, v.Slot, 0, 0);
				}

				if (mapped)
					Emit(Op.MapArguments, m_Arguments, first, count);
			}

			if (m_Notes != null)
			{
				foreach (Variable v in f.Scope.Variables ?? new Variable[0])
					if (v != null && v.Slot >= 0 && v.Kind == VariableKind.Parameter)
						m_Notes.Variable(v, v.Slot, InCell(v), Here);

				if (m_Arguments >= 0)
					m_Notes.Variable(s_Arguments, m_Arguments, false, Here);
			}

			// Fields come before the parameters, whose defaults can read them; those that a parameter makes in TypeScript come after.
			bool isEarly = m_Kind == FunctionKind.Constructor && !f.SimpleParameters && m_ParameterFields.Count == 0;

			Prologue(f.Scope, () =>
			{
				// A function in a default can hold a variable of the body.
				for (int k = 0; k < f.Scope.Count && !f.SimpleParameters; k++)
					if (f.Scope.Variables[k].Slot < 0 && InCell(f.Scope.Variables[k]))
						NewVariable(f.Scope.Variables[k]);

				if (isEarly)
					Fields();

				for (int k = 0; k < count && !f.SimpleParameters; k++)
				{
					int save = m_Next;
					Node p = f.Params[k];
					Assign(p.Kind == NodeKind.RestElement ? ((SpreadElement)p).Argument : p, first + k, true);
					m_Next = save;
				}

				for (int k = 0; k < f.Scope.Count; k++)
				{
					Variable v = f.Scope.Variables[k];

					if (v.StartsAs == null)
						continue;

					int save = m_Next;
					Variable p = v.StartsAs;
					WriteVariable(v, InCell(p) ? ReadVariable(p, Temporary()) : p.Slot, true);
					m_Next = save;
				}

				if (f.Scope.Dynamic != null && f.Scope.BodyStart > 0)
					f.Scope.BodyDynamic = EvalVariables(f.Scope, f.Scope.BodyDynamic);
			});

			if (m_Kind == FunctionKind.Constructor && !isEarly)
				Fields();

			if (m_IsGenerator)
				Emit(Op.StartGenerator, 0, 0, 0);

			var block = f.Body as BlockStatement;

			if (block != null)
			{
				Statements(block.Body, s =>
				{
					Statement(s);
					var e = s as ExpressionStatement;

					// Nothing jumps over a statement of the body itself but a return.
					if (e != null && e.Expression.Kind == NodeKind.CallExpression && ((CallExpression)e.Expression).Callee.Kind == NodeKind.Super)
						m_ThisIsThere = true;
				});

				if (block.Body.Length == 0 || !Ends(block.Body[block.Body.Length - 1]))
					Note(f.End - 1); // the brace

				EmitReturn(~Constant(Value.Undefined));
			}
			else
			{
				Note(((Expression)f.Body).Start);
				Return((Expression)f.Body);
			}

			if (answers)
			{
				int error = Temporary();
				m_Handlers.Add(new Handler { From = start, To = Here, Target = Here, Register = error });
				Emit(Op.AsyncFail, error, 0, 0);
			}

			FunctionCode code = Finish(name, rest ? count - 1 : count, rest);
			code.Start = f.Start;
			code.End = f.End;
			return code;
		}

		// Whether `arguments` needs no object: it is only read, or passed on by f.apply(x, arguments), and the parameters keep what they got.
		bool ArgumentsCanStay(FunctionNode f)
		{
			Scope scope = f.Scope;

			if (scope.ArgumentsGoOut > 0 || scope.ArrowsUseArguments || scope.HasEval || !f.SimpleParameters || m_IsAsync || m_IsGenerator || m_Notes != null)
				return false;

			for (int k = 0; k < scope.Count; k++)
			{
				Variable v = scope.Variables[k];

				if (v.StartsAsArguments || v.Kind == VariableKind.Parameter && (v.Assigned || v.LastVar >= 0 || InCell(v)))
					return false;
			}

			// The variable of a parameter can be one of a function in the body with the same name.
			return !System.Array.Exists(f.Params, p => Of((Identifier)Target(p)).Kind != VariableKind.Parameter);
		}

		// What a parameter is without its default.
		static Node Target(Node p)
		{
			return p.Kind == NodeKind.AssignmentPattern ? ((AssignmentPattern)p).Left : p.Kind == NodeKind.RestElement ? ((SpreadElement)p).Argument : p;
		}

		// this, the own name of a function expression, the variables, the functions.
		void Prologue(Scope scope, Action parameters = null)
		{
			if (scope.UsesThis && !m_Strict && m_Kind != FunctionKind.Arrow && !IsTop)
			{
				Emit(Op.KnownCall, 0, 0, 0, 8);
				Emit(Op.SloppyThis, 0, 0, 0);
			}

			for (int k = 0; k < scope.Count; k++)
			{
				Variable v = scope.Variables[k];

				if (v.Kind != VariableKind.FunctionName)
					continue;

				NewVariable(v);
				int r = InCell(v) ? Temporary() : v.Slot;
				Emit(Op.Callee, r, 0, 0);

				if (InCell(v))
					Emit(Op.SetCell, v.Slot, 0, r);
			}

			if (scope.HasEval)
				OpenToEval(scope);

			if (parameters != null)
				parameters();

			EnterScope(scope, true);

			for (int k = 0; k < scope.Count; k++)
				if (scope.Variables[k].StartsAsArguments && scope.Variables[k].Kind == VariableKind.Var)
					WriteVariable(scope.Variables[k], m_Arguments, true);
		}

		// One function for the static fields and the static blocks of a class, called once with the class as this.
		int StaticFields(ClassNode c)
		{
			Compiler inner = null;

			foreach (Node n in c.Body)
			{
				var p = n as PropertyDefinition;
				var b = n as StaticBlock;

				if (b == null && (p == null || !p.Static) || m_Reload != null && m_Reload.Skips.Contains(n.Start))
					continue;

				Scope scope = b != null ? b.Scope : p.Scope;

				if (inner == null)
					inner = new Compiler(m_Runtime, this, scope ?? c.Scope, FunctionKind.Method);
				else if (scope != null)
					inner.m_Scopes.Add(scope);

				if (b != null)
				{
					inner.m_InField = true;
					inner.Emit(Op.LoadK, inner.m_NewTarget = inner.Temporary(), inner.Constant(Value.Undefined), 0);
					inner.EnterScope(b.Scope);
					inner.Statements(b.Body);
					inner.m_InField = false;
				}
				else
					inner.Field(p, 0);
			}

			if (inner == null)
				return -1;

			inner.Emit(Op.Ret, ~inner.Constant(Value.Undefined), 0, 0);
			m_Functions.Add(inner.Finish("", 0, false));
			return m_Functions.Count - 1;
		}

		// The fields of an object, in its constructor: this.name = value for each.
		void Fields()
		{
			// super() can stand in an arrow function in the constructor.
			Compiler of = this;

			while (of.m_Kind == FunctionKind.Arrow && of.m_Parent != null)
				of = of.m_Parent;

			if (of.m_Class == null)
				return;

			int save = m_Next, self = This(-1);
			Decorated decorated;

			foreach (Node n in of.m_Class.Body)
			{
				var m = n as MethodDefinition;

				if (m == null || m.Static || m.Key.Kind != NodeKind.PrivateIdentifier)
					continue;

				Emit(Op.Brand, self, Cache(Private(m.Key).Brand), 0);
				break;
			}

			if (m_Decorated != null && m_Decorated.TryGetValue(of.m_Class, out decorated) && decorated.HasMethods)
				DecorateObject(decorated, DecorateStep.Methods, self);

			for (int k = 0; k < of.m_ParameterFields.Count; k++)
			{
				Identifier id = of.m_ParameterFields[k];
				int next = m_Next;
				Emit(Op.SetField, self, Cache(id.Name), Read(id, -1), 1);
				m_Next = next;
			}

			foreach (Node n in of.m_Class.Body)
			{
				var p = n as PropertyDefinition;

				if (p != null && !p.Static)
					Field(p, self);
			}

			m_Next = save;
		}

		void Field(PropertyDefinition p, int self)
		{
			int save = m_Next;
			Scope outer = m_Scope;

			if (p.Value != null)
				Note(p.Start);

			if (p.Scope != null)
			{
				m_Scopes.Add(p.Scope);
				m_Scope = p.Scope;
			}

			string text = p.Computed ? null : KeyText(p.Key);
			int key = p.Computed ? ReadVariable(m_FieldKeys[p], Temporary()) : 0, target = m_NewTarget;
			bool isField = m_InField;
			m_InField = true;

			if (p.Scope != null && p.Scope.UsesNewTarget)
				Emit(Op.LoadK, m_NewTarget = Temporary(), Constant(Value.Undefined), 0);

			int value = p.Value == null ? ~Constant(Value.Undefined) : Named(p.Value, text, -1);
			m_NewTarget = target;
			m_InField = isField;
			m_Position = p.Start;
			Decorated decorated = null;

			if (m_Decorated != null && m_Decorated.TryGetValue(p, out decorated))
				value = DecorateField(decorated, DecorateStep.Field, self, value);

			if (p.Computed)
				Emit(Op.DefineElem, self, key, value, IsNameless(p.Value) ? 1 : 0);
			else if (Runtime.IndexOf(text) >= 0)
				Emit(Op.DefineElem, self, ~Constant(Value.Of(text)), value);
			else
				Emit(Op.SetField, self, p.Key.Kind == NodeKind.PrivateIdentifier ? Cache(Private(p.Key)) : Cache(text), value, 1);

			if (decorated != null)
				DecorateField(decorated, DecorateStep.FieldDone, self, ~Constant(Value.Undefined));

			m_Scope = outer;
			m_Next = save;
		}

		FunctionCode Finish(string name, int parameters, bool rest)
		{
			// An instruction names what it uses with 16 bits, of which one is a sign but for a jump.
			int other = Math.Max(Math.Max(m_Names.Count, m_Functions.Count), Math.Max(Math.Max(m_Captures.Count, m_Taken.Count), Math.Max(Math.Max(m_Objects.Count, m_Patterns.Count), Math.Max(m_Classes.Count, m_Sites.Count))));

			if (m_JumpsTooFar || m_K.Count > short.MaxValue || m_Max > short.MaxValue || other > short.MaxValue)
				throw Refused("The function is too long: " + m_Code.Count + " instructions, of which a jump reaches 65535, " + m_K.Count + " constants, " + m_Max + " registers and " + other + " names or functions of 32767 each");

			DebugInfo debug = null;

			if (m_Runtime.HeapRecorder != null)
				m_Runtime.HeapRecorder.Compiled(m_Code, m_Positions, m_Handlers);

			if (m_Notes != null)
			{
				m_Notes.EndOfVariables(0, Here);
				debug = m_Notes.Finish(m_Code, m_Positions, m_Handlers, m_Captured, m_TakenVariables);
			}

			bool onStack = rest && m_Rest != null && !m_RestIsRead;

			var code = new FunctionCode
			{
				Debug = debug, Name = name ?? "", Code = m_Code.ToArray(), K = m_K.ToArray(), Names = m_Names.ToArray(), Functions = m_Functions.ToArray(), Sites = m_Sites.Count > 0 ? m_Sites.ToArray() : s_NoSites,
				Captures = m_Captures.ToArray(), Values = m_Taken.ToArray(), Objects = m_Objects.ToArray(), Patterns = m_Patterns.ToArray(), Classes = m_Classes.ToArray(), Handlers = m_Handlers.ToArray(), Places = Places.Pack(m_Positions),
				Parameters = parameters, HasRest = rest && !onStack, RestOnStack = onStack, ArgumentsStay = m_ArgumentsStay, IsPlain = !rest && m_Arguments < 0 && !m_ArgumentsStay, PlainCount = !rest && m_Arguments < 0 && !m_ArgumentsStay ? parameters : -1, FrameSize = m_Max + 1, Kind = m_Kind, Length = m_Length, Strict = m_Strict, StrictPlaces = m_StrictPlaces?.ToArray(), Arguments = m_Arguments,
				HasPlainArguments = m_Strict || m_Tangled, Generator = m_Generator, IsAsync = m_IsAsync, IsGenerator = m_IsGenerator,
				IsConstructor = m_Kind == Parsing.FunctionKind.Function && m_Generator < 0 || m_Kind >= Parsing.FunctionKind.Constructor,
			};

			if (m_Runtime.HeapRecorder != null)
				m_Runtime.HeapRecorder.Compiled(code);

			if (m_Reload != null)
			{
#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD
				code.Living = new Living();
#endif
			}

			if (m_Reload != null || m_Runtime.HeapRecorder != null)
			{
				code.Captured = m_Captured.ToArray();
				code.Taken = m_TakenVariables.ToArray();
			}

			// Not those of a script or a module: what it captured is still wanted.
			if (!IsTop)
			{
				m_Lists.Clear();
				m_Free.Push(m_Lists);
			}

			return code;
		}

		// ---- instructions, constants, registers ----

		int Emit(Op op, int a, int b, int c, int n = 0)
		{
			if (op == Op.Yield || op == Op.Await || op == Op.StartGenerator)
				c = m_Next; // the registers that are wanted afterwards

			m_JumpsTooFar |= c > ushort.MaxValue;
			m_Positions.Add(m_Position);
			m_Code.Add(new Instr { Op = op, A = (short)a, B = (short)b, C = (short)c, N = (sbyte)n });
			return m_Code.Count - 1;
		}

		int Here { get { return m_Code.Count; } }

		// A debugger can stop at the next instruction, for the statement at this position.
		void Note(int position, bool isDebugger = false)
		{
			if (m_Notes != null)
				m_Notes.Statement(Here, position, isDebugger);
		}

		void Patch(int jump, int target)
		{
			Instr i = m_Code.Items[jump];
			m_JumpsTooFar |= target > ushort.MaxValue;
			i.C = (short)target;
			m_Code.Items[jump] = i;
		}

		void Patch(Rows<int> jumps, int target)
		{
			for (int k = 0; k < jumps.Count; k++)
				Patch(jumps.Items[k], target);

			jumps.Clear();
		}

		int Constant(double d) { return Constant(Value.Of(d)); }

		int Constant(Value v)
		{
			int k;

			if (v.IsNumber && v.Number != 0 && !double.IsNaN(v.Number) && v.Object == null)
			{
				for (k = 0; k < m_K.Count && k < Searched; k++)
					if (m_K.Items[k].IsNumber && m_K.Items[k].Number == v.Number && m_K.Items[k].Object == null) // the -1 of ~ is another one
						return k;

				return k < Searched ? NewConstant(v) : Constant(BitsOf(v.Number), v);
			}

			if (v.IsText)
			{
				string s = m_Runtime.NameOf((string)v.Object, true).Text;

				for (k = 0; k < m_K.Count && k < Searched; k++)
					if ((object)s == m_K.Items[k].Object && m_K.Items[k].IsText)
						return k;

				return k < Searched ? NewConstant(Value.Of(s)) : Constant("t" + s, Value.Of(s));
			}

			// Few: 0, -0, NaN, undefined, null, true, false, regular expressions.
			for (k = 0; k < m_K.Count; k++)
				if (m_K.Items[k].Type == v.Type && Same(m_K.Items[k], v))
					return k;

			return NewConstant(v);
		}

		int NewConstant(Value v)
		{
			m_K.Add(v);
			return m_K.Count - 1;
		}

		int Constant(string key, Value v)
		{
			int k;

			if (m_Lists.Constants == null)
				m_Lists.Constants = new Dictionary<string, int>();

			if (!m_Lists.Constants.TryGetValue(key, out k))
				m_Lists.Constants[key] = k = NewConstant(v);

			return k;
		}

		static string BitsOf(double d)
		{
			// 13 bits for each character and never a 0, where Names.HashOf would have to look further.
			ulong bits = (ulong)BitConverter.DoubleToInt64Bits(d);
			return new string(new[] { (char)((bits & 8191) + 1), (char)((bits >> 13 & 8191) + 1), (char)((bits >> 26 & 8191) + 1), (char)((bits >> 39 & 8191) + 1), (char)((bits >> 52) + 1) });
		}

		static bool Same(Value a, Value b) { return Value.Same(ref a, ref b); }

		// For reading: very many reads in one function, as programs that other programs wrote have them, share one for each name.
		int CacheOfGlobal(string name)
		{
			int k;

			if (m_Names.Count < 8192)
				return Cache(name);

			if (m_GlobalCaches == null)
				m_GlobalCaches = new Dictionary<string, int>();

			if (!m_GlobalCaches.TryGetValue(name, out k))
				m_GlobalCaches.Add(name, k = Cache(name));

			return k;
		}

		int Cache(string name) { return Cache(m_Runtime.NameOf(name, true)); }

		int Cache(Name name)
		{
			m_Names.Add(name);
			return m_Names.Count - 1;
		}

		Name Private(Node key)
		{
			return m_Private[((PrivateIdentifier)key).Name];
		}

		int m_Low; // the first temporary of this statement

		// Where the registers of a method call begin: some places above the numbers of this statement, and each call of a function in one of four places. So a loop finds
		// the function and the object of its last round there; one object over another, or a number over it, is a write barrier.
		void LeaveRoom()
		{
			int low = m_Low + 3 | 3;
			m_Next = m_Next > low ? m_Next | 3 : low + 4 * (m_Calls++ & 3);
		}

		int m_Calls;

		int Temporary(int count = 1)
		{
			int r = m_Next;
			m_Next += count;
			m_Max = Math.Max(m_Max, m_Next);
			return r;
		}

		int Move(int to, int from)
		{
			if (to != from)
				Emit(Op.Move, to, from, 0);

			return to;
		}

		// A register or a constant into a register.
		int Load(int to, int rk)
		{
			if (rk >= 0)
				return Move(to, rk);

			Emit(Op.LoadK, to, ~rk, 0);
			return to;
		}

		bool IsConstant(Node e, out Value v)
		{
			v = Value.Undefined;

			switch (e.Kind)
			{
				case NodeKind.NumericLiteral: v = Value.Of(((NumericLiteral)e).Value); return true;
				case NodeKind.BigIntLiteral: v = BigIntOf((BigIntLiteral)e); return true;
				case NodeKind.StringLiteral: v = Value.Of(((StringLiteral)e).Value); return true;
				case NodeKind.BooleanLiteral: v = Value.Of(((BooleanLiteral)e).Value); return true;
				case NodeKind.NullLiteral: v = Value.Null; return true;
				case NodeKind.Identifier: return ((Identifier)e).Name == "undefined" && Of((Identifier)e) == null && !((Identifier)e).Dynamic;
				case NodeKind.TemplateLiteral:
					{
						var t = (TemplateLiteral)e;

						if (t.Expressions.Length > 0)
							return false;

						v = Value.Of(t.Cooked[0]);
						return true;
					}
				case NodeKind.UnaryExpression:
					{
						var u = (UnaryExpression)e;

						if (u.Operator != Operator.Minus || u.Argument.Kind != NodeKind.NumericLiteral)
							return false;

						v = Value.Of(-((NumericLiteral)u.Argument).Value);
						return true;
					}
				case NodeKind.BinaryExpression:
					{
						double number;

						if (!IsNumber(e, 0, out number))
							return false;

						v = Value.Of(number);
						return true;
					}
				case NodeKind.MemberExpression: return IsConstEnumMember((MemberExpression)e, out v);
			}

			return false;
		}

		// A number, or what comes out of a few with their operators: 9.8 * 0.016, 1 << 3. A look at a whole long sum from each of its parts would take too long.
		static bool IsNumber(Node e, int depth, out double number)
		{
			number = 0;

			if (e.Kind == NodeKind.NumericLiteral)
			{
				number = ((NumericLiteral)e).Value;
				return true;
			}

			var u = e as UnaryExpression;

			if (u != null && u.Operator == Operator.Minus && u.Argument.Kind == NodeKind.NumericLiteral)
			{
				number = -((NumericLiteral)u.Argument).Value;
				return true;
			}

			var b = e.Kind == NodeKind.BinaryExpression && depth < 3 ? (BinaryExpression)e : null;
			double left, right;
			Value v;

			if (b == null || !IsNumber(b.Left, depth + 1, out left) || !IsNumber(b.Right, depth + 1, out right) || !Calculate(b.Operator, left, right, out v))
				return false;

			number = v.Number;
			return true;
		}

		Value BigIntOf(BigIntLiteral e)
		{
			if (m_Runtime.BigInts == null)
				throw Refused(Library.BigInts.Missing);

			// A long one takes time and memory, and a script can compile a text.
			m_Runtime.StartClock();
			BigInt n = m_Runtime.BigInts.Read(e.Digits);

			if (n == null)
				throw new JsError(m_Runtime.TextOf(m_Runtime.Error));

			return Value.Of(Tag.BigInt, n);
		}

		// ---- variables ----

		// For the error when it is used too early.
		int NameFor(Variable v) { return v.NeedsCheck || v.IsExternal ? Constant(Value.Of(v.Name)) : 0; }

		static bool InCell(Variable v) { return v.NeedsCheck || v.Captured && !ByValue(v); }

		// Nobody assigns to it, or only i++ between two rounds of its loop, and each function that uses it is made after it has its value (NeedsCheck): they take
		// the value with them. The variables of a script and of a module are seen from elsewhere, and the methods of a class are made before its name in it has its value.
		static bool ByValue(Variable v)
		{
			return (!v.Assigned || v.PerRound) && !v.NeedsCheck && (v.Kind == VariableKind.Let || v.Kind == VariableKind.Const || v.Kind == VariableKind.Parameter && v.LastVar < 0)
				&& v.Holder == null && v.Scope != null && v.Scope.Kind != ScopeKind.Script && v.Scope.Kind != ScopeKind.Module && v.Scope.Kind != ScopeKind.Class;
		}

		bool IsOwn(Variable v) { return !v.IsExternal && (v.Scope.Function == m_Scopes[0] || m_Scopes.Count > 1 && m_Scopes.IndexOf(v.Scope.Function) >= 0); }

		void NewVariable(Variable v)
		{
			if (v.Holder != null || v.IsOutside || v.IsExternal || v.IsGlobal)
				return; // a property of a namespace or enum, or its cell is there, or it is a property of the global object

			v.Slot = Temporary();

			if (m_Notes != null)
				m_Notes.Variable(v, v.Slot, InCell(v), Here);

			if (InCell(v))
				Emit(Op.NewCell, v.Slot, 0, 0, v.Kind == VariableKind.Var || v.Kind == VariableKind.Function ? 0 : 1);
			else
			{
				m_InRegisters.Add(v);

				if (v.Kind == VariableKind.Var)
					Emit(Op.LoadK, v.Slot, Constant(Value.Undefined), 0);
			}
		}

		void EnterScope(Scope scope, bool ofFunction = false)
		{
			if (scope == null)
				return;

			m_Scope = scope;

			for (int k = 0; k < scope.Count; k++)
				if (!ofFunction || scope.Variables[k].Slot < 0)
					NewVariable(scope.Variables[k]);

			for (int k = 0; k < scope.FunctionCount; k++)
			{
				FunctionNode f = scope.Functions[k];
				int save = m_Next;
				Variable v = Of(f.Id);
				bool isOutside = scope.IsEval && !scope.Strict;

				if (m_Reload != null && m_Parent == null && m_Reload.Skips.Contains(f.Start))
				{
					Function(f, f.Id.Name); // the one that is there goes on with this
					continue;
				}

				int code = Function(f, f.Id.Name), r = v == null || isOutside || InCell(v) ? Temporary() : v.Slot;
				Emit(Op.Closure, r, code, 0);

				if (v == null || isOutside)
				{
					if (isOutside)
						DeclareOutside(f, r);
					else
						Emit(Op.DeclareGlobal, 0, Cache(f.Id.Name), r, 1);

					m_Next = save;
					continue;
				}

				if (InCell(v))
					WriteVariable(v, r, true);

				m_Next = save;
			}
		}

		int CaptureOf(Variable v)
		{
			int k = m_Captured.IndexOf(v);

			if (k >= 0)
				return k;

			if (m_IsLate)
				throw new InvalidOperationException("a late function did not say that it takes " + v.Name);

			if (m_Parent == null)
			{
				// A module: its linker gives the cells in this order.
				m_Captured.Add(v);
				return m_Captured.Count - 1;
			}

			m_Captures.Add(m_Parent.CellFor(v));
			m_Captured.Add(v);
			return m_Captured.Count - 1;
		}

		// Where a function in this one finds the cell of v.
		Capture CellFor(Variable v)
		{
			var capture = new Capture();

			if (v == s_This || v == s_Arguments || v == s_NewTarget || v == s_Callee)
			{
				if (v == s_NewTarget && m_InField)
				{
					capture.From = CaptureFrom.Value;
					capture.Index = m_NewTarget;
				}
				else if (m_Kind == FunctionKind.Arrow)
					capture.Index = CaptureOf(v);
				else
				{
					bool cell = v == s_This && m_ThisCell >= 0;
					capture.From = cell ? CaptureFrom.Cell : CaptureFrom.Value;
					capture.Index = cell ? m_ThisCell : v == s_This ? 0 : v == s_Arguments ? m_Arguments : v == s_NewTarget ? m_NewTarget : m_Callee;
				}
			}
			else if (IsOwn(v))
			{
				capture.From = CaptureFrom.Cell;
				capture.Index = v.Slot;
			}
			else
				capture.Index = CaptureOf(v);

			return capture;
		}

		// The place among the values that this function takes with it.
		int ValueOf(Variable v)
		{
			int k = m_TakenVariables.IndexOf(v);

			if (k >= 0)
				return k;

			if (m_IsLate)
				throw new InvalidOperationException("a late function did not say that it takes the value of " + v.Name);

			m_Taken.Add(m_Parent.ValueFor(v));
			m_TakenVariables.Add(v);
			return m_TakenVariables.Count - 1;
		}

		// The same for its value.
		Capture ValueFor(Variable v)
		{
			bool own = v == s_This ? m_Kind != FunctionKind.Arrow : IsOwn(v);
			return own ? new Capture { From = CaptureFrom.Value, Index = v == s_This ? 0 : v.Slot } : new Capture { Index = ValueOf(v) };
		}

		// Whether the function whose this an arrow function has gets it only from super().
		bool ThisIsInCell()
		{
			Compiler c = this;

			while (c.m_Kind == FunctionKind.Arrow && c.m_Parent != null)
				c = c.m_Parent;

			if (c.m_IsLate && c.m_Kind == FunctionKind.Arrow)
				return c.m_Captured.IndexOf(s_This) >= 0;

			return c.m_ThisCell >= 0 || c.m_Site != null;
		}

		int This(int to)
		{
			if (m_Kind == FunctionKind.Arrow)
			{
				if (to < 0)
					to = Temporary();

				if (!IsTop && !ThisIsInCell())
					Emit(Op.GetValue, to, ValueOf(s_This), 0);
				else
					Emit(Op.GetUp, to, CaptureOf(s_This), Constant(Value.Of("this")));

				return to;
			}

			if (!m_ThisIsThere && m_ThisCell >= 0)
			{
				if (to < 0)
					to = Temporary();

				Emit(Op.GetCell, to, m_ThisCell, Constant(Value.Of("this")));
				return to;
			}

			if (!m_ThisIsThere)
				Emit(Op.CheckThis, 0, 0, 0);

			return to < 0 ? 0 : Move(to, 0);
		}

		int Read(Identifier id, int to, bool orUndefined = false)
		{
			if (!id.Dynamic)
				return ReadPlain(id, to, orUndefined);

			if (to < 0)
				to = Temporary();

			int save = m_Next;
			ReadFrom(Holder(id), id, to, orUndefined);
			m_Next = save;
			return to;
		}

		int ReadPlain(Identifier id, int to, bool orUndefined = false)
		{
			Variable v = Of(id);

			if (v != null && v == m_Rest)
				m_RestIsRead = true;

			if (v != null && m_Waiting != null && m_Waiting.Contains(v))
			{
				Emit(Op.Fail, Constant(Value.Of("Cannot access '" + v.Name + "' before initialization")), 0, 0, 1);

				if (v.Slot < 0)
					return to < 0 ? Temporary() : to; // nothing goes on after it
			}

			if (v != null && !InCell(v) && IsOwn(v))
				return to < 0 ? v.Slot : Move(to, v.Slot);

			int held = v != null ? m_Held.IndexOf(v) : -1;

			if (held >= 0)
				return to < 0 ? m_FirstHeld + held : Move(to, m_FirstHeld + held);

			if (v == null && id.Name == "arguments")
			{
				if (HasArguments())
					return ReadArguments(to);
			}

			if (to < 0)
				to = Temporary();

			if (v != null)
				return ReadVariable(v, to);

			Emit(orUndefined ? Op.GetGlobalOr : Op.GetGlobal, to, 0, orUndefined ? Cache(id.Name) : CacheOfGlobal(id.Name));
			return to;
		}

		// One in a cell, or what holds a variable of a namespace, which can be in a register.
		int ReadVariable(Variable v, int to)
		{
			if (v.Holder != null)
				ReadHeld(v, to);
			else if (IsOwn(v) && !InCell(v))
				Load(to, v.Slot);
			else if (IsOwn(v))
				Emit(Op.GetCell, to, v.Slot, NameFor(v));
			else if (ByValue(v))
				Emit(Op.GetValue, to, ValueOf(v), 0);
			else
				Emit(Op.GetUp, to, CaptureOf(v), NameFor(v));

			return to;
		}

		bool HasArguments()
		{
			Compiler c = this;

			while (c.m_Kind == FunctionKind.Arrow && c.m_Parent != null)
				c = c.m_Parent;

			if (c.m_IsLate && c.m_Kind == FunctionKind.Arrow)
				return c.m_Captured.IndexOf(s_Arguments) >= 0;

			return c.m_Site != null ? c.m_Site.HasArguments : c.m_Arguments >= 0 || c.m_ArgumentsStay;
		}

		// rk: a register or a constant.
		void Write(Identifier id, int rk, bool declares)
		{
			int save = m_Next;
			WriteTo(Holder(id), id, rk, declares);
			m_Next = save;
		}

		void WritePlain(Identifier id, int rk, bool declares)
		{
			Variable v = Of(id);

			if (v == null && id.Name == "arguments" && m_Kind != FunctionKind.Arrow && m_Arguments >= 0)
			{
				Load(m_Arguments, rk);
				return;
			}

			// A parameter that its own value, or that of one before it, writes to.
			if (v != null && !declares && m_Waiting != null && m_Waiting.Contains(v))
				Emit(Op.Fail, Constant(Value.Of("Cannot access '" + v.Name + "' before initialization")), 0, 0, 1);

			if (v == null)
			{
				Emit(Op.SetGlobal, 0, Cache(id.Name), rk);
				return;
			}

			if ((v.Kind == VariableKind.Const || v.Kind == VariableKind.Import || v.Kind == VariableKind.FunctionName) && !declares)
			{
				// One that is not there yet is that error.
				if (v.Kind == VariableKind.Const && v.NeedsCheck)
				{
					int save = m_Next;
					ReadVariable(v, Temporary());
					m_Next = save;
				}

				if (v.Kind != VariableKind.FunctionName || m_Strict)
					Emit(Op.Fail, Constant(Value.Of("Assignment to constant variable.")), 0, 0);

				return;
			}

			WriteVariable(v, rk, declares);
		}

		void WriteVariable(Variable v, int rk, bool declares)
		{
			if (declares && m_Waiting != null)
				m_Waiting.Remove(v);

			if (v.Holder != null)
				WriteHeld(v, rk);
			else if (!IsOwn(v))
				Emit(Op.SetUp, CaptureOf(v), NameFor(v), rk, declares ? 1 : 0);
			else if (InCell(v))
				Emit(Op.SetCell, v.Slot, NameFor(v), rk, declares ? 0 : 1);
			else
				Load(v.Slot, rk);
		}

		// Where the value of a pattern stands: behind its =, or else the pattern.
		int ValueOf(Node pattern)
		{
			int k = After(pattern);

			if (k + 1 >= m_Source.Length || m_Source[k] != '=' || m_Source[k + 1] == '=' || m_Source[k + 1] == '>')
				return pattern.Start;

			for (k++; k < m_Source.Length && char.IsWhiteSpace(m_Source[k]); k++) { }

			return k;
		}

		// A value into anything that can stand on the left of =, with its default. `declares`: it is the declaration of the variables in it.
		void Assign(Node target, int from, bool declares, Reference place = default(Reference), bool isKept = false)
		{
			int save = m_Next;

			switch (target.Kind)
			{
				case NodeKind.Identifier:
					Write((Identifier)target, from, declares);
					break;
				case NodeKind.AssignmentPattern:
					{
						var a = (AssignmentPattern)target;
						int value = Temporary();
						Load(value, from);
						int over = Emit(Op.EqJf, value, ~Constant(Value.Undefined), 0);
						Named(a.Right, a.Left.Kind == NodeKind.Identifier && !((Identifier)a.Left).Parenthesized ? ((Identifier)a.Left).Name : null, value);
						Patch(over, Here);
						Assign(a.Left, value, declares, place);
					}
					break;
				case NodeKind.MemberExpression:
					{
						if (from < 0)
							from = Load(Temporary(), from);

						SetMember(place.IsMade ? place : MakeReference((MemberExpression)target, null), from);
					}
					break;
				case NodeKind.ObjectPattern:
					{
						Node[] properties = ((ObjectPattern)target).Properties;

						if (from < 0)
							from = Load(Temporary(), from);

						PatternCode pattern = isKept ? null : Unpack(properties, from, declares);
						bool rest = properties.Length > 0 && properties[properties.Length - 1].Kind == NodeKind.RestElement;
						bool isLong = properties.Length > sbyte.MaxValue; // then the number of keys is in a register before them
						int keys = rest ? Temporary(properties.Length - (isLong ? 0 : 1)) + (isLong ? 1 : 0) : 0, next = m_Next;

						int position = m_Position;
						m_Position = ValueOf(target);

						// The first name finds out whether there is an object at all.
						if (properties.Length == 0 || properties[0].Kind == NodeKind.RestElement || ((Property)properties[0]).Computed)
							Emit(Op.CheckObject, from, 0, 0);

						for (int k = 0; k < properties.Length; k++)
						{
							var p = properties[k] as Property;

							if (p == null)
							{
								Node all = ((SpreadElement)properties[k]).Argument;
								Reference before = Place(all);
								int left = Temporary();

								if (isLong)
									Emit(Op.LoadK, keys - 1, Constant(k), 0);

								Emit(Op.RestProperties, left, from, isLong ? keys - 1 : keys, isLong ? -1 : k);
								Assign(all, left, declares, before);
								break;
							}

							string text = p.Computed ? null : KeyText(p.Key);
							int value = m_Next;
							m_Position = p.Value.Start;
							var to = default(Reference);

							// A variable in a register gets the value at once.
							if (Direct(p.Value, declares) != null)
								value = Direct(p.Value, declares).Slot;
							else
								Temporary();

							if (text != null && Runtime.IndexOf(text) < 0)
							{
								to = Place(p.Value);
								Emit(Op.GetField, value, from, Cache(text), 1);

								if (rest)
									Emit(Op.LoadK, keys + k, Constant(Value.Of(text)), 0);
							}
							else
							{
								int key = text != null ? ~Constant(Value.Of(text)) : OperandBefore(p.Key, p.Value);

								if (rest)
									key = Load(keys + k, key);

								// The key is a text before the target is looked for.
								if (rest || text == null && p.Key.Kind != NodeKind.StringLiteral && p.Key.Kind != NodeKind.NumericLiteral && FindsTarget(p.Value))
								{
									key = rest ? key : Load(Temporary(), key);
									Emit(Op.ToKey, key, 0, 0);
								}

								to = Place(p.Value);
								Emit(Op.GetElem, value, from, key);
							}

							Assign(p.Value, value, declares, to);
							m_Next = next;
						}

						m_Position = position;
						if (pattern != null)
							pattern.After = Here;

						// Not for `v = { x } = a.b`, which has a value.
						if (declares)
							MarkPassing(Here - 1 - properties.Length, from, properties.Length);
					}
					break;
				case NodeKind.ArrayPattern:
					{
						Node[] elements = ((ArrayPattern)target).Elements;
						PatternCode pattern = UnpackItems(elements, from, declares, isKept);
						int list = Temporary(2);
						Load(list, from);
						int position = m_Position;
						m_Position = ValueOf(target);
						Emit(Op.ForOfPrep, list, 0, 0);
						m_Position = position;
						int next = m_Next, start = Here;

						// A return() of the generator at a yield in here closes the iterator, as in a loop.
						if (m_IsGenerator)
							m_Loops.Add(new Loop { Iterator = list });

						foreach (Node one in elements)
						{
							bool rest = one != null && one.Kind == NodeKind.RestElement;
							Node element = rest ? ((SpreadElement)one).Argument : one;
							Reference to = Place(element);
							int value = Temporary();
							Emit(rest ? Op.IteratorRest : Op.IteratorNext, list, value, one == null ? 1 : 0);

							if (one != null)
								Assign(element, value, declares, to);

							m_Next = next;
						}

						if (m_IsGenerator)
							m_Loops.Cut(m_Loops.Count - 1);

						int end = Here;
						Emit(Op.IteratorClose, list, 0, 0);
						CloseOnError(list, start, end, m_Loops.Count, false);

						if (pattern != null)
							pattern.After = Here;
					}
					break;
				case NodeKind.CallExpression:
					NoTarget((Expression)target, 0, "for-loop"); // for (f() of list): elsewhere the parser refuses it
					break;
				default:
					throw NotYet("an assignment to " + target.Kind);
			}

			m_Next = save;
		}

		// The object and the key of a[k] in a pattern, which are asked for before the value is.
		Reference Place(Node target)
		{
			var a = target as AssignmentPattern;
			var m = (a != null ? a.Left : target) as MemberExpression;
			return m != null ? MakeReference(m, a != null ? a.Right : null) : default(Reference);
		}

		// ---- statements ----

		void Statements(Statement[] body) { Statements(body, Statement); }

		void Statements(Statement[] body, Action<Statement> compile)
		{
			DeclarationKind kind = DeclarationKind.Var;

			foreach (Statement s in body)
				kind = (DeclarationKind)Math.Max((int)kind, (int)UsingKind(s as VariableDeclaration));

			if (kind == DeclarationKind.Var)
				All(body, compile);
			else
				Using(kind == DeclarationKind.AwaitUsing, () => All(body, compile));
		}

		static void All(Statement[] body, Action<Statement> compile)
		{
			foreach (Statement s in body)
				compile(s);
		}

		static DeclarationKind UsingKind(VariableDeclaration d) { return d != null && d.DeclarationKind >= DeclarationKind.Using ? d.DeclarationKind : DeclarationKind.Var; }

		int m_Using = -1; // the register of what collects the values of `using` in this block

		// A block with `using`: what it declares is disposed of at its end, however it ends.
		void Using(bool isAsync, Action body)
		{
			if (!Runtime.HasUsing)
				throw Refused(LeftOut.Why("using", LeftOut.WeakRef));

			int outer = m_Using, own = Temporary(2);
			Emit(Op.Using, own, 0, 0);
			m_Using = own;
			Try(body, null, kind =>
			{
				int waits = Temporary(), again = Here;
				Emit(Op.UsingEnd, own, kind, waits);

				if (!isAsync)
					return;

				int end = Emit(Op.JmpF, own + 1, 0, 0), from = Here;
				Emit(Op.Await, waits, waits, 0);
				m_Handlers.Add(new Handler { From = from, To = Here, Target = Here + 1, Register = waits });
				Emit(Op.Jmp, 0, 0, again);
				Emit(Op.Using, own, waits, 0, 3);
				Emit(Op.Jmp, 0, 0, again);
				Patch(end, Here);
			});
			m_Using = outer;
		}

		Loop Open(bool isLoop, bool isSwitch)
		{
			var loop = new Loop { IsLoop = isLoop, IsSwitch = isSwitch, Labels = m_Labels };
			m_Labels = null;
			m_Loops.Add(loop);
			return loop;
		}

		void Close(Loop loop)
		{
			Patch(loop.Breaks, Here);
			m_Loops.Cut(m_Loops.Count - 1);
		}

		static bool Ends(Statement s)
		{
			return s.Kind == NodeKind.ReturnStatement || s.Kind == NodeKind.ThrowStatement || s.Kind == NodeKind.BreakStatement || s.Kind == NodeKind.ContinueStatement;
		}

		void Try(TryStatement t)
		{
			Try(() => Statement(t.Block), t.Handler, t.Finalizer != null ? kind => Finally(t.Finalizer) : (Action<int>)null);
		}

		// A return from here has more to do than to go.
		bool IsInTryOrOf()
		{
			for (int k = 0; k < m_Loops.Count; k++)
				if (m_Loops[k].IsFinally || m_Loops[k].Iterator >= 0)
					return true;

			return false;
		}

		void Jump(JumpStatement n)
		{
			Identifier label = n.Label;
			bool isBreak = n.Kind == NodeKind.BreakStatement;
			int k = m_Loops.Count - 1;

			while (m_Loops[k].IsFinally || !(label != null ? m_Loops[k].Labels != null && m_Loops[k].Labels.Contains(label.Name) : m_Loops[k].IsLoop || isBreak && m_Loops[k].IsSwitch))
				k--;

			Leave(new Exit { Kind = isBreak ? ExitKind.Break : ExitKind.Continue, Loop = m_Loops[k] }, 0);
		}

		// Reads what a loop takes from the closure before the loop, once: each read is a store of a reference.
		bool Hold(Statement loop)
		{
			if (m_Held.Count > 0 || IsTop || m_Program == null || m_Notes != null)
				return false;

			int low = 0, high = m_Program.UseCount;

			while (low < high)
			{
				int middle = (low + high) >> 1;

				if (m_Program.Uses[middle].Start < loop.Start)
					low = middle + 1;
				else
					high = middle;
			}

			for (int k = low; k < m_Program.UseCount && m_Program.Uses[k].Start < loop.End && m_Held.Count < MostHeld; k++)
			{
				Identifier id = m_Program.Uses[k];
				Variable v = id.Variable;

				if (v == null || id.Dynamic || !v.Captured || v.IsExternal || !ByValue(v) || IsOwn(v) || m_Program.UsedIn[k].Function != m_Scope.Function || m_Held.IndexOf(v) >= 0)
					continue;

				if (id.End < m_Source.Length && m_Source[id.End] == '(')
					continue; // CallValue needs no register

				int r = Temporary();

				if (m_Held.Count == 0)
					m_FirstHeld = r;

				Emit(Op.GetValue, r, ValueOf(v), 0);
				m_Held.Add(v);
			}

			return m_Held.Count > 0;
		}

		static bool HasValue(NodeKind k)
		{
			return k == NodeKind.WithStatement || k == NodeKind.IfStatement || k == NodeKind.SwitchStatement || k == NodeKind.TryStatement || k >= NodeKind.WhileStatement && k <= NodeKind.ForOfStatement;
		}

		void Statement(Statement n)
		{
			m_Low = m_Next;
			int save = m_Next;
			bool holds = n.Kind >= NodeKind.WhileStatement && n.Kind <= NodeKind.ForOfStatement && Hold(n);
			int after = m_Next;
			Scope outer = m_Scope;
			m_Position = n.Start;
			Enter();
			int variables = m_Notes != null ? m_Notes.Variables : 0;

			if (m_Notes != null && IsStop(n))
				Note(n.Start);

			// eval("1; if (false) 2") is undefined.
			if (m_Completion >= 0 && HasValue(n.Kind))
				Emit(Op.LoadK, m_Completion, Constant(Value.Undefined), 0);

			switch (n.Kind)
			{
				case NodeKind.EmptyStatement:
					break;
				case NodeKind.DebuggerStatement:
					if (m_Notes != null)
					{
						Note(n.Start, true);
						Emit(Op.Jmp, 0, 0, Here + 1); // an instruction of its own
					}
					break;
				case NodeKind.ExpressionStatement:
					{
						Expression e = ((ExpressionStatement)n).Expression;

						if (m_Completion >= 0)
							Expr(e, m_Completion);
						else
							Effect(e);
					}
					break;
				case NodeKind.VariableDeclaration:
					Declaration((VariableDeclaration)n);
					break;
				case NodeKind.DeclarationStatement:
					{
						var c = ((DeclarationStatement)n).Declaration as ClassNode;

						if (c == null)
						{
							// A function: EnterScope has made it.
							var f = (FunctionNode)((DeclarationStatement)n).Declaration;

							// The variable is that of the function, whatever a `with` between them has.
							if (f.Outer != null)
							{
								Scope inner = m_Scope;
								int made = Read(f.Id, -1);
								m_Scope = m_Scope.Function;
								Write(f.Outer, made, false);
								m_Scope = inner;
							}

							break;
						}

						Variable v = c.Id.Variable;
						int to = InCell(v) ? Temporary() : v.Slot;
						Class(c, c.Id.Name, to);

						if (InCell(v))
							WriteVariable(v, to, true);
					}
					break;
				case NodeKind.ReturnStatement:
					Return(((ReturnStatement)n).Argument);
					break;
				case NodeKind.ThrowStatement:
					{
						int value = Operand(((ThrowStatement)n).Argument);
						m_Position = n.Start;
						Emit(Op.Throw, value, 0, 0);
					}
					break;
				case NodeKind.TryStatement:
					Try((TryStatement)n);
					break;
				case NodeKind.WithStatement:
					With((WithStatement)n);
					break;
				case NodeKind.IfStatement:
					{
						var over = new Rows<int>();

						// else if after else if is a chain, not a nest.
						for (var i = (IfStatement)n; i != null;)
						{
							var no = new Rows<int>();
							m_Position = i.Start;

							if (m_Notes != null && i != n)
								Note(i.Start);

							Condition(i.Test, false, no);
							m_Next = save;
							Statement(i.Consequent);

							if (i.Alternate != null && !Ends(i.Consequent))
								over.Add(Emit(Op.Jmp, 0, 0, 0));

							Patch(no, Here);
							var next = i.Alternate as IfStatement;

							if (i.Alternate != null && next == null)
								Statement(i.Alternate);

							i = next;
						}

						Patch(over, Here);
					}
					break;
				case NodeKind.BlockStatement:
					{
						var b = (BlockStatement)n;
						EnterScope(b.Scope);
						Statements(b.Body);
					}
					break;
				case NodeKind.LabeledStatement:
					{
						var l = (LabeledStatement)n;
						(m_Labels ?? (m_Labels = new List<string>())).Add(l.Label.Name);

						switch (l.Body.Kind)
						{
							case NodeKind.LabeledStatement:
							case NodeKind.ForStatement:
							case NodeKind.ForInStatement:
							case NodeKind.ForOfStatement:
							case NodeKind.WhileStatement:
							case NodeKind.DoWhileStatement:
							case NodeKind.SwitchStatement:
								Statement(l.Body);
								break;
							default:
								{
									Loop loop = Open(false, false);
									Statement(l.Body);
									Close(loop);
								}
								break;
						}
					}
					break;
				case NodeKind.ForStatement:
					For((ForStatement)n);
					break;
				case NodeKind.ForInStatement:
				case NodeKind.ForOfStatement:
					ForEach((ForEachStatement)n);
					break;
				case NodeKind.WhileStatement:
					{
						var w = (WhileStatement)n;
						Loop loop = Open(true, false);
						var yes = new Rows<int>();
						Note(w.Test.Start);
						Condition(w.Test, false, loop.Breaks);
						m_Next = after;
						int body = Here;
						CountLong(w);
						Statement(w.Body);
						Patch(loop.Continues, Here);
						Note(w.Test.Start);
						Condition(w.Test, true, yes);
						Patch(yes, body);
						Close(loop);
					}
					break;
				case NodeKind.DoWhileStatement:
					{
						var w = (WhileStatement)n;
						Loop loop = Open(true, false);
						var yes = new Rows<int>();
						int body = Here;
						CountLong(w);
						Statement(w.Body);
						Patch(loop.Continues, Here);
						Note(w.Test.Start);
						Condition(w.Test, true, yes);
						Patch(yes, body);
						Close(loop);
					}
					break;
				case NodeKind.SwitchStatement:
					Switch((SwitchStatement)n);
					break;
				case NodeKind.BreakStatement:
				case NodeKind.ContinueStatement:
					Jump((JumpStatement)n);
					break;
				case NodeKind.TSEnumDeclaration:
					Enum((TSEnumDeclaration)n);
					break;
				case NodeKind.TSModuleDeclaration:
					Namespace((TSModuleDeclaration)n);
					break;
				case NodeKind.TSImportEqualsDeclaration:
					Alias((TSImportEqualsDeclaration)n);
					break;
				default:
					throw NotYet("a statement of the kind " + n.Kind);
			}

			if (m_Notes != null)
				m_Notes.EndOfVariables(variables, Here);

			if (holds)
				m_Held.Clear();

			m_Scope = outer;
			m_Depth--;
			m_Next = save;
		}

		// Whether a debugger stops at the statement itself: not where only the statements in it do something, and a while stops at its condition.
		static bool IsStop(Statement n)
		{
			switch (n.Kind)
			{
				case NodeKind.EmptyStatement: case NodeKind.BlockStatement: case NodeKind.LabeledStatement: case NodeKind.TryStatement: case NodeKind.WhileStatement: case NodeKind.DoWhileStatement: case NodeKind.DebuggerStatement:
					return false;
				case NodeKind.DeclarationStatement:
					return !(((DeclarationStatement)n).Declaration is FunctionNode) || ((FunctionNode)((DeclarationStatement)n).Declaration).Outer != null;
				default:
					return true;
			}
		}

		void Declaration(VariableDeclaration d)
		{
			bool isVar = d.DeclarationKind == DeclarationKind.Var;

			foreach (VariableDeclarator one in d.Declarations)
			{
				int save = m_Next, kept = m_Reload != null && m_Parent == null && m_Reload.Skips.Contains(one.Start) ? Emit(Op.Jmp, 0, 0, 0) : -1;
				var id = one.Id as Identifier;
				Variable v = id != null ? Of(id) : null;

				if (m_Types != null && d.DeclarationKind == DeclarationKind.Const)
					NoteConstant(one, id);

				if (d.DeclarationKind >= DeclarationKind.Using && one.Init != null)
				{
					int value = Named(one.Init, id.Name, -1);
					Emit(Op.Using, m_Using, Load(Temporary(), value), 0, d.DeclarationKind == DeclarationKind.Using ? 1 : 2);
					Write(id, value, true);
				}
				else if (id == null)
				{
					int from = Operand(one.Init);

					// var { o, p } = o: the first name would write over the object.
					if (isVar && from >= 0 && (one.Init.Kind == NodeKind.Identifier || one.Init.Kind == NodeKind.AssignmentExpression))
						from = Move(Temporary(), from);
					else if (!isVar && from >= 0)
					{
						// let { a = (o = 1), b } = o: b is still that of the first object.
						Variable source = VariableIn(from);

						if (source != null && source.Assigned && Writes(one.Id, source))
							from = Move(Temporary(), from);
					}

					// In the register of a variable, whose slots are before `save`, it is still needed whole: let i = f(), { x } = i.
					Assign(one.Id, from, true, default(Reference), from < save);
				}
				else if (one.Init == null)
				{
					if (!isVar && (v == null || v.Holder == null))
						Write(id, ~Constant(Value.Undefined), true);
				}
				else if (v != null && !InCell(v) && !isVar)
					Named(one.Init, id.Name, v.Slot); // nothing in the value can read it
				else if (id.Dynamic)
				{
					// Whose variable it is, is known before the value is.
					int holder = Holder(id);
					WriteTo(holder, id, Named(one.Init, id.Name, -1), true);
				}
				else
					Write(id, Named(one.Init, id.Name, -1), true);

				if (kept >= 0)
					Patch(kept, Here);

				m_Next = save;
			}
		}

		void Return(Expression e)
		{
			int save = m_Next;

			// c ? a : b is two returns.
			for (ConditionalExpression c; (c = e as ConditionalExpression) != null && !IsInTryOrOf(); e = c.Alternate)
			{
				var no = new Rows<int>();
				Condition(c.Test, false, no);
				m_Next = save;
				Return(c.Consequent);
				Patch(no, Here);
				m_Next = save;
			}

			int value = e == null ? ~Constant(Value.Undefined) : Result(e);

			if (value >= 0 && IsInTryOrOf() && VariableIn(value) != null)
				value = Move(Temporary(), value); // the finally can change the variable

			if (m_IsAsync && m_IsGenerator && e != null)
			{
				int waits = Temporary();
				Emit(Op.Await, waits, Load(Temporary(), value), 0);
				value = waits;
			}

			Leave(new Exit { Kind = ExitKind.Return }, value);
		}

		void EmitReturn(int value)
		{
			Instr last = m_Code.Count > 0 ? m_Code.Items[m_Code.Count - 1] : default(Instr);

			if (!m_IsAsync && !m_IsGenerator && m_ThisCell < 0 && last.Op == Op.NewObject && last.A == value)
			{
				last.N = 1;
				m_Code.Items[m_Code.Count - 1] = last;
			}

			if (m_Kind == FunctionKind.DerivedConstructor && (value >= 0 || !m_K.Items[~value].IsUndefined))
				Emit(Op.CheckResult, 0, value, 0);

			if (m_ThisCell >= 0)
				Emit(Op.ThisBack, 0, m_ThisCell, 0);

			Emit(!m_IsAsync && m_IsGenerator ? Op.GeneratorReturn : m_IsAsync && !m_IsGenerator ? Op.AsyncReturn : Op.Ret, value, 0, 0);
		}

		// The value of a return. Nothing jumps over the last instruction of an array literal.
		int Result(Expression e)
		{
			int value = Operand(e);
			Instr last = m_Code.Count > 0 ? m_Code.Items[m_Code.Count - 1] : default(Instr);

			if (e.Kind == NodeKind.ArrayExpression && last.Op == Op.NewArray && last.A == value && m_ThisCell < 0 && !m_IsAsync && !m_IsGenerator && !IsInTryOrOf())
			{
				m_Code.Items[m_Code.Count - 1] = new Instr { Op = Op.HandOver, B = last.B, C = last.C };
				Emit(Op.NewArray, last.A, last.B, last.C);
			}

			return value;
		}

		// The variable whose register gets a value of a pattern at once, or null.
		Variable Direct(Node p, bool declares)
		{
			var id = declares ? p as Identifier : null;
			Variable v = id != null && !id.Dynamic ? Of(id) : null;
			return v != null && !InCell(v) && IsOwn(v) ? v : null;
		}

		// Whether a default or a computed key in a pattern assigns to v.
		static bool Writes(Node pattern, Variable v)
		{
			var o = pattern as ObjectPattern;
			var l = pattern as ArrayPattern;
			var a = pattern as AssignmentPattern;

			if (a != null)
				return Uses(a.Right, v, true) || Writes(a.Left, v);

			if (o != null)
				foreach (Node n in o.Properties)
					if (n is Property p && (p.Computed && Uses(p.Key, v, true) || Writes(p.Value, v)))
						return true;

			if (l != null)
				foreach (Node n in l.Elements)
					if (Writes(n is SpreadElement s ? s.Argument : n, v))
						return true;

			return false;
		}

		static bool IsCall(Op op) { return op >= Op.Call && op <= Op.CallValue; }

		// isKept: somebody else needs the value too, as let { x } = i does after i = f(), whose call is then the last instruction.
		// The same for [a, b], and not only after a call: any array has its items taken at once, and a loop gives the two of a pair without the pair.
		PatternCode UnpackItems(Node[] elements, int from, bool declares, bool isKept)
		{
			// An assignment gives the whole value on: x = [,] = f().
			if (elements.Length == 0 || from < 0 || !declares)
				return null;

			bool isResult = !isKept && m_Code.Count > 0 && IsCall(m_Code.Items[m_Code.Count - 1].Op) && m_Code.Items[m_Code.Count - 1].B == from;

			var pattern = new PatternCode { Registers = new int[elements.Length] };

			for (int k = 0; k < elements.Length; k++)
			{
				Variable v = Direct(elements[k], declares);

				if (elements[k] != null && v == null)
					return null;

				pattern.Registers[k] = v != null ? v.Slot : -1;
			}

			m_Patterns.Add(pattern);
			Emit(Op.Unpack, from, m_Patterns.Count - 1, isResult ? 0 : isKept ? 2 : 1);
			return pattern;
		}

		// Unpack for { a, b } = R(from) after a call that made it, or null.
		PatternCode Unpack(Node[] properties, int from, bool declares)
		{
			if (properties.Length == 0 || m_Code.Count == 0 || !IsCall(m_Code.Items[m_Code.Count - 1].Op) || m_Code.Items[m_Code.Count - 1].B != from)
				return null;

			var pattern = new PatternCode { Keys = new Name[properties.Length], Registers = new int[properties.Length] };

			for (int k = 0; k < properties.Length; k++)
			{
				var p = properties[k] as Property;
				Variable v = Direct(p != null ? p.Value : null, declares);
				string text = v == null || p.Computed ? null : KeyText(p.Key);

				if (text == null || Runtime.IndexOf(text) >= 0)
					return null;

				pattern.Keys[k] = m_Runtime.NameOf(text, true);
				pattern.Registers[k] = v.Slot;
			}

			m_Patterns.Add(pattern);
			Emit(Op.Unpack, from, m_Patterns.Count - 1, 0);
			return pattern;
		}

		// break, continue or return: straight there, or through the next finally on the way.
		void Leave(Exit exit, int value)
		{
			for (int k = m_Loops.Count - 1; k >= 0; k--)
			{
				Loop l = m_Loops[k];

				if (l.IsFinally)
				{
					int number = 0;

					while (number < l.Exits.Count && (l.Exits.Items[number].Kind != exit.Kind || l.Exits.Items[number].Loop != exit.Loop))
						number++;

					if (number == l.Exits.Count)
						l.Exits.Add(exit);

					if (exit.Kind == ExitKind.Return)
						Load(l.Kind + 1, value);

					Emit(Op.LoadK, l.Kind, Constant(number + 2), 0);
					l.Entries.Add(Emit(Op.Jmp, 0, 0, 0));
					return;
				}

				if (l.Iterator >= 0 && (l != exit.Loop || exit.Kind == ExitKind.Break))
				{
					int save = m_Next, from = Here;

					if (l.IsAsync)
					{
						int waits = Temporary();
						AwaitClose(l.Iterator, waits, true);
					}
					else
						Emit(Op.IteratorClose, l.Iterator, 0, 0);

					m_Next = save;
					m_Closes.Add(from);
					m_Closes.Add(Here);
					m_Closes.Add(k);
				}

				if (l == exit.Loop)
				{
					(exit.Kind == ExitKind.Break ? l.Breaks : l.Continues).Add(Emit(Op.Jmp, 0, 0, 0));
					return;
				}
			}

			EmitReturn(value);
		}

		// Where break, continue and return close an iterator, from and to, and the number of its loop.
		readonly Rows<int> m_Closes = new Rows<int>();

		// A break out of a loop around a try leaves the try first: an error of the iterator that it closes is not one for the catch.
		void Handle(int from, int to, int register, int loops)
		{
			for (int k = 0; k < m_Closes.Count; k += 3)
				if (m_Closes.Items[k] >= from && m_Closes.Items[k + 1] <= to && m_Closes.Items[k + 2] < loops)
				{
					if (m_Closes.Items[k] > from)
						m_Handlers.Add(new Handler { From = from, To = m_Closes.Items[k], Target = Here, Register = register });

					from = m_Closes.Items[k + 1];
				}

			if (to > from)
				m_Handlers.Add(new Handler { From = from, To = to, Target = Here, Register = register });
		}

		void Try(Action block, CatchClause handler, Action<int> finalizer)
		{
			// Those of a finally stay until its end. An error is in the second one.
			int kind = Temporary(2), save = m_Next, loops = m_Loops.Count;
			Loop last = finalizer != null ? new Loop { IsFinally = true, Kind = kind, Entries = new Rows<int>(), Exits = new Rows<Exit>() } : null;

			if (last != null)
				m_Loops.Add(last);

			m_Try++;
			int from = Here;
			block();
			int to = Here;

			if (handler != null)
			{
				int over = Emit(Op.Jmp, 0, 0, 0);
				Handle(from, to, kind + 1, loops);

				if (m_Notes != null)
					m_Notes.Catch(Here);

				Scope outer = m_Scope;
				EnterScope(handler.Scope);

				if (m_Completion >= 0)
					Emit(Op.LoadK, m_Completion, Constant(Value.Undefined), 0);

				if (handler.Param != null)
					Assign(handler.Param, kind + 1, true);

				Statement(handler.Body);
				m_Scope = outer;
				m_Next = save;
				Patch(over, Here);
				to = Here;
			}

			m_Try--;

			if (last == null)
				return;

			m_Loops.Cut(m_Loops.Count - 1);
			Emit(Op.LoadK, kind, Constant(EnteredAtEnd), 0);
			int first = Emit(Op.Jmp, 0, 0, 0);

			if (to > from)
				m_Handlers.Add(new Handler { From = from, To = to, Target = Here, Register = kind + 1 });

			Emit(Op.LoadK, kind, Constant(EnteredByError), 0);
			Patch(first, Here);
			Patch(last.Entries, Here);
			finalizer(kind);
			int next = Emit(Op.EqJf, kind, ~Constant(EnteredByError), 0);
			Emit(Op.Throw, kind + 1, 0, 0, 1);
			Patch(next, Here);

			for (int k = 0; k < last.Exits.Count; k++)
			{
				next = Emit(Op.EqJf, kind, ~Constant(k + 2), 0);
				Leave(last.Exits.Items[k], kind + 1);
				Patch(next, Here);
			}
		}

		void Switch(SwitchStatement s)
		{
			int value = Expr(s.Discriminant, Temporary());
			EnterScope(s.Scope);
			Loop loop = Open(false, true);
			var jumps = new int[s.Cases.Length];
			int save = m_Next, other = -1;

			for (int k = 0; k < jumps.Length; k++)
			{
				if (s.Cases[k].Test == null)
				{
					other = k;
					continue;
				}

				jumps[k] = Emit(Op.EqJt, value, Operand(s.Cases[k].Test), 0);
				m_Next = save;
			}

			int none = Emit(Op.Jmp, 0, 0, 0);

			for (int k = 0; k < jumps.Length; k++)
			{
				Patch(k == other ? none : jumps[k], Here);
				Statements(s.Cases[k].Consequent);
			}

			if (other < 0)
				Patch(none, Here);

			Close(loop);
		}

		// The value of a program is that of the try, unless the finally leaves it with another one.
		void Finally(Statement n)
		{
			int save = m_Next, kept = m_Completion >= 0 ? Temporary() : -1;

			if (kept >= 0)
			{
				Move(kept, m_Completion);
				Emit(Op.LoadK, m_Completion, Constant(Value.Undefined), 0); // of a finally that ends in a break
			}

			Statement(n);

			if (kept >= 0)
				Move(m_Completion, kept);

			m_Next = save;
		}

		void For(ForStatement f)
		{
			var step = f.Update as UnaryExpression;
			var stepped = step != null && step.Kind == NodeKind.UpdateExpression ? step.Argument as Identifier : null;

			if (stepped != null && stepped.Variable != null && stepped.Variable.Scope == f.Scope && stepped.Variable.Writes == 1)
				stepped.Variable.PerRound = true;

			EnterScope(f.Scope);
			var declaration = f.Init as VariableDeclaration;

			if (UsingKind(declaration) != DeclarationKind.Var)
				Using(declaration.DeclarationKind == DeclarationKind.AwaitUsing, () => For(f, declaration));
			else
				For(f, declaration);
		}

		void For(ForStatement f, VariableDeclaration declaration)
		{
			int save = m_Next, functions = m_Functions.Count;

			if (declaration != null)
				Declaration(declaration);
			else if (f.Init != null)
				Effect((Expression)f.Init);

			// The first round has its own variables too: a function that was made before it does not see them.
			if (m_Functions.Count > functions)
				NextCells(f.Scope);

			m_Next = save;
			Loop loop = Open(true, false);

			if (f.Test != null)
				Condition(f.Test, false, loop.Breaks);

			m_Next = save;
			int body = Here;
			CountLong(f);
			Statement(f.Body);
			Patch(loop.Continues, Here);
			Note((f.Update ?? f.Test ?? (Node)f).Start);

			// The next iteration has its own variables, for the closures.
			NextCells(f.Scope);

			// i++ and i < n are one instruction.
			var up = f.Update as UnaryExpression;
			var test = f.Test as BinaryExpression;
			Variable counter = up != null && up.Operator == Operator.Increment && up.Argument.Kind == NodeKind.Identifier ? InRegister((Identifier)up.Argument) : null;

			if (counter != null && test != null && test.Operator == Operator.Less && test.Left.Kind == NodeKind.Identifier && Of((Identifier)test.Left) == counter && !Uses(test.Right, counter, false))
			{
				int limit = Operand(test.Right);
				Emit(Op.LoopLt, counter.Slot, limit, body);
			}
			else
			{
				if (f.Update != null)
					Effect(f.Update);

				m_Next = save;

				if (f.Test == null)
					Emit(Op.Jmp, 0, 0, body);
				else
				{
					var yes = new Rows<int>();
					Condition(f.Test, true, yes);
					Patch(yes, body);
				}
			}

			Close(loop);
		}

		// The limits are looked at after some thousand jumps back and calls, whatever is between two of them. So thousands of instructions there count too: by the
		// length of the source, which is known before them. What is shorter has no instruction for it.
		void CountLong(Node n)
		{
			int steps = n.End - n.Start >> 7;

			if (steps >= 16)
				Emit(Op.Steps, Math.Min(steps, short.MaxValue), 0, 0);
		}

		void NextCells(Scope scope)
		{
			for (int k = 0; scope != null && k < scope.Count; k++)
				if (InCell(scope.Variables[k]))
					Emit(Op.NextCell, scope.Variables[k].Slot, 0, 0);
		}

		// Its variable, if it is one of this function in a register that can be assigned to.
		Variable InRegister(Identifier id)
		{
			Variable v = Of(id);
			return v != null && !id.Dynamic && !InCell(v) && IsOwn(v) && (m_Waiting == null || !m_Waiting.Contains(v)) && v.Kind != VariableKind.Const && v.Kind != VariableKind.FunctionName ? v : null;
		}

		// Leaves a for await. An iterator without return() is not waited for, and what return() gives has to be an object unless there is an error already.
		void AwaitClose(int iterator, int waits, bool checks)
		{
			Emit(Op.AsyncClose, iterator, waits, 0);
			int none = Emit(Op.JmpF, iterator + 3, 0, 0);
			Emit(Op.Await, waits, waits, 0);

			if (checks)
				Emit(Op.AsyncClose, iterator, waits, 3);

			Patch(none, Here);
		}

		// After a loop over an iterator, or a pattern: what an error between start and end does.
		void CloseOnError(int iterator, int start, int end, int loops, bool isAsync)
		{
			int save = m_Next, over = Emit(Op.Jmp, 0, 0, 0), error = Temporary();

			Handle(start, end, error, loops);

			if (isAsync)
			{
				int waits = Temporary(), ended = Emit(Op.EqJt, iterator, ~Constant(Value.Undefined), 0), from = Here; // the close of a break failed
				AwaitClose(iterator, waits, false);
				m_Handlers.Add(new Handler { From = from, To = Here, Target = Here, Register = waits });
				Patch(ended, Here);
				Emit(Op.Throw, error, 0, 0, 1);
			}
			else
				Emit(Op.IteratorClose, iterator, error, 0, 1);

			Patch(over, Here);
			m_Next = save;
		}

		// What a promise that is rejected does which an iterator gave that is not async: it closes the iterator. Nothing falls into this code.
		void CloseAfterWait(int state, int wait, int error, int kind)
		{
			m_Handlers.Add(new Handler { From = wait, To = wait + 1, Target = Here, Register = error });
			Emit(Op.AsyncClose, state, error, kind);
			Emit(Op.Throw, error, 0, 0, 1);
		}

		void ForEach(ForEachStatement f)
		{
			int state = Temporary(f.Await ? 4 : 2);

			// for (let x of x): the inner one, which has no value there.
			for (int k = 0; f.Scope != null && k < f.Scope.Count; k++)
			{
				Variable v = f.Scope.Variables[k];

				if (v.Captured && !IsPlain(f.Right))
					v.NeedsCheck = true; // a function in there can hold it

				if (v.NeedsCheck)
					NewVariable(v);

				m_Waiting = m_Waiting ?? new HashSet<Variable>();
				m_Waiting.Add(v);
			}

			var first = f.Left as VariableDeclaration;

			// for (var x = 1 in o), which old code has.
			if (first != null && first.Declarations[0].Init != null)
			{
				int save0 = m_Next;
				var name = (Identifier)first.Declarations[0].Id;
				Write(name, Named(first.Declarations[0].Init, name.Name, -1), false);
				m_Next = save0;
			}

			// An eval in there sees the variables of the loop, without a value.
			Scope around = m_Scope;
			m_Scope = f.Scope ?? around;
			Expr(f.Right, state);
			m_Scope = around;
			bool isIn = f.Kind == NodeKind.ForInStatement;

			for (int k = 0; f.Scope != null && k < f.Scope.Count; k++)
				m_Waiting.Remove(f.Scope.Variables[k]);

			int position = m_Position;
			m_Position = f.Right.Start;
			Emit(isIn ? Op.KeysIn : f.Await ? Op.AsyncOpen : Op.ForOfPrep, state, 0, 0);
			m_Position = position;
			Loop loop = Open(true, false);
			loop.Iterator = isIn ? -1 : state;
			loop.IsAsync = f.Await;
			int begin = Here;
			Note(f.Left.Start);
			EnterScope(f.Scope); // each iteration has its own variables
			var declaration = f.Left as VariableDeclaration;
			Node target = declaration != null ? declaration.Declarations[0].Id : f.Left;
			int save = m_Next;
			var id = target as Identifier;
			bool direct = id != null && !id.Dynamic && Of(id) != null && !InCell(Of(id)) && IsOwn(Of(id)) && (declaration != null || InRegister(id) != null);
			int to = direct ? Of(id).Slot : Temporary();

			int value = f.Await ? Temporary() : -1, wait = -1;

			if (f.Await)
			{
				position = m_Position;
				m_Position = f.Right.Start;
				Emit(Op.AsyncNext, state, value, 0);
				wait = Emit(Op.Await, value, value, 0);
				m_Position = position;
				Emit(Op.AsyncValue, state, value, 0);
				loop.Breaks.Add(Emit(Op.JmpT, state + 3, 0, 0));
				Move(to, value);
			}
			else
				loop.Breaks.Add(Emit(Op.ForOf, state, to, 0));

			CountLong(f);

			int start = Here;

			if (UsingKind(declaration) != DeclarationKind.Var)
				Using(declaration.DeclarationKind == DeclarationKind.AwaitUsing, () =>
				{
					Emit(Op.Using, m_Using, to, 0, declaration.DeclarationKind == DeclarationKind.Using ? 1 : 2);

					if (!direct)
						Assign(target, to, true);

					Statement(f.Body);
				});
			else
			{
				if (!direct)
					Assign(target, to, declaration != null);

				m_Next = save;
				Statement(f.Body);
			}

			int end = Here;
			Patch(loop.Continues, Here);
			Emit(Op.Jmp, 0, 0, begin);

			if (!isIn)
			{
				CloseOnError(state, start, end, m_Loops.Count - 1, f.Await);
			}

			if (wait >= 0)
			{
				int over = Emit(Op.Jmp, 0, 0, 0);
				CloseAfterWait(state, wait, value, 1);
				Patch(over, Here);
			}

			Close(loop);
		}
	}
}
