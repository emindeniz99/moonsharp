// The compiler of a function at its first call. The parser's half is Parser.Late.cs.
//
// When a file is loaded, a function inside gets a FunctionCode with what a closure of it needs and no instructions. Its captures are settled there and then,
// from the names that the parser found: the registers and cells of the functions around are known only while these are compiled.
using System;
using System.Collections.Generic;
using JsEngine.Parsing;

namespace JsEngine
{
	/// <summary>What the late functions of one file have in common.</summary>
	sealed class LateFile
	{
		public readonly string Source, Name;
		public readonly string Module; // the name for import(), null in a script
		public readonly ParserOptions Options;
#if JSENGINE_PACKAGE
		public Action<FunctionCode> Compiled; // of the text of a package: what is done with each function (../Modules/Package/Originals.cs)
#endif

		public LateFile(string source, string name, string module, ParserOptions options)
		{
			Source = source;
			Name = name;
			Module = module;
			Options = options;
		}
	}

	/// <summary>Of a function that was not called yet.</summary>
	sealed class LateCode
	{
		public LateFunction Function;
		public LateFile File;
		public Variable[] Around, Cells, Values; // what its names mean; which of them are in JsFunction.Cells and .Values, in this order
		public Dictionary<string, Name> Private;
		public object Types;

		// For a class that is made again, with other private names.
		public LateCode With(Dictionary<Name, Name> names)
		{
			Dictionary<string, Name> own = null;

			if (Private != null)
				foreach (KeyValuePair<string, Name> one in Private)
				{
					Name name;

					if (names.TryGetValue(one.Value, out name))
						(own = own ?? new Dictionary<string, Name>(Private))[one.Key] = name;
				}

			if (own == null)
				return this;

			var copy = (LateCode)MemberwiseClone();
			copy.Private = own;
			return copy;
		}

		public void Visit(MemoryMeter meter)
		{
			meter.Count(Function.Bytes + 120 + 8 * (Around.Length + Cells.Length + Values.Length));
			meter.Add(File.Source);
		}
	}

	partial class FunctionCode
	{
		public const int LateFrame = 1 << 28; // more registers than there can be: Runtime.Enter
		public LateCode Late; // null when it is compiled

		static readonly Instr[] s_NoCode = new Instr[0];
		static readonly Value[] s_NoValues = new Value[0];
		static readonly Name[] s_NoNames = new Name[0];
		static readonly byte[] s_NoPlaces = new byte[0];
		static readonly Handler[] s_NoHandlers = new Handler[0];
		static readonly FunctionCode[] s_NoFunctions = new FunctionCode[0];
		static readonly EvalSite[] s_NoSites = new EvalSite[0];
		static readonly ObjectLiteral[] s_NoObjects = new ObjectLiteral[0];
		static readonly PatternCode[] s_NoPatterns = new PatternCode[0];
		static readonly ClassCode[] s_NoClasses = new ClassCode[0];

		public FunctionCode() { }

		public FunctionCode(LateCode late, string name, Capture[] captures, Capture[] values)
		{
			LateFunction f = late.Function;
			Late = late;
			Name = name;
			Captures = captures;
			Values = values;
			Code = s_NoCode;
			K = s_NoValues;
			Names = s_NoNames;
			Places = s_NoPlaces;
			Handlers = s_NoHandlers;
			Functions = s_NoFunctions;
			Sites = s_NoSites;
			Objects = s_NoObjects;
			Patterns = s_NoPatterns;
			Classes = s_NoClasses;
			Start = f.Start;
			End = f.End;
			Length = f.Length;
			Kind = f.FunctionKind;
			Strict = f.Strict;
			IsAsync = f.Async;
			IsGenerator = f.Generator;
			IsConstructor = Kind == FunctionKind.Function && !IsAsync && !IsGenerator;
			PlainCount = Generator = Arguments = -1;
			FrameSize = LateFrame;
		}

		public FunctionCode(LateCode late, FunctionCode of)
			: this(late, of.Name, of.Captures, of.Values)
		{
			Source = of.Source;
			File = of.File;
			Start = of.Start;
			End = of.End;
		}

		// Its closures have this object, so it gets what the other one has.
		public void Become(FunctionCode made)
		{
			Code = made.Code;
			K = made.K;
			Names = made.Names;
			Places = made.Places;
			Handlers = made.Handlers;
			Functions = made.Functions;
			Sites = made.Sites;
			Objects = made.Objects;
			Patterns = made.Patterns;
			Classes = made.Classes;
			Parameters = made.Parameters;
			HasRest = made.HasRest;
			RestOnStack = made.RestOnStack;
			ArgumentsStay = made.ArgumentsStay;
			IsPlain = made.IsPlain;
			PlainCount = made.PlainCount;
			FrameSize = made.FrameSize;
			StrictPlaces = made.StrictPlaces;
			Generator = made.Generator;
			Arguments = made.Arguments;
			HasPlainArguments = made.HasPlainArguments;
			Late = null;
		}
	}

	sealed partial class Compiler
	{
		LateFile m_LateFile; // null: no function of this file is late
		bool m_IsLate;
		bool IsTop { get { return m_Parent == null && !m_IsLate; } }

		// f, which stands in this function, without its instructions.
		FunctionCode LateCodeOf(FunctionNode f, string name)
		{
			LateFunction late = f.Late;
			late.FunctionKind = f.FunctionKind;
			late.Start = f.Start;
			CheckPatterns(late);
			Lists lists = m_Free.Count > 0 ? m_Free.Pop() : new Lists();
			Many<Variable> around = lists.InRegisters;

			foreach (Identifier id in late.Uses)
			{
				Variable v = Of(id);

				if (v == null)
				{
					if (f.FunctionKind == FunctionKind.Arrow && id.Name == "arguments" && HasArguments())
						TakeCell(lists, s_Arguments);

					continue;
				}

				if (around.IndexOf(v) >= 0)
					continue;

				around.Add(v);

				while (v.Holder != null)
					v = v.Holder;

				if (ByValue(v))
					TakeValue(lists, v);
				else
					TakeCell(lists, v);
			}

			if (f.FunctionKind == FunctionKind.Arrow && late.UsesThis)
			{
				if (ThisIsInCell())
					TakeCell(lists, s_This);
				else
					TakeValue(lists, s_This);
			}

			var code = new LateCode { Function = late, File = m_LateFile, Around = around.ToArray(), Cells = lists.Captured.ToArray(), Values = lists.TakenVariables.ToArray(), Private = m_Private, Types = m_Types };
			var made = new FunctionCode(code, name ?? "", lists.Captures.ToArray(), lists.Taken.ToArray());
			lists.Clear();
			m_Free.Push(lists);
			return made;
		}

		void TakeCell(Lists lists, Variable v)
		{
			if (lists.Captured.IndexOf(v) >= 0)
				return;

			lists.Captures.Add(CellFor(v));
			lists.Captured.Add(v);
		}

		void TakeValue(Lists lists, Variable v)
		{
			if (lists.TakenVariables.IndexOf(v) >= 0)
				return;

			lists.Taken.Add(ValueFor(v));
			lists.TakenVariables.Add(v);
		}

		public static void CompileLate(Runtime runtime, FunctionCode code)
		{
			LateCode late = code.Late;
			LateFile file = late.File;
			ParseError error;
			Program uses;
			ParserRoom room = file.Options.Room = runtime.TakeParserRoom();
			FunctionNode f = Parser.ParseLate(file.Source, late.Function, file.Options, late.Around, out uses, out error);
			file.Options.Room = null;

			if (f == null)
				throw Refused(error, file.Name);

			var c = new Compiler(runtime, null, f.Scope, late.Function.FunctionKind, uses, "")
			{
				m_IsLate = true, m_LateFile = file, m_File = file.Module, m_SourceName = file.Name, m_Source = file.Source, m_Private = late.Private,
				m_IsAsync = f.Async, m_IsGenerator = f.Generator,
			};
			c.SetTypes(late.Types);

			foreach (Variable v in late.Cells)
				c.m_Captured.Add(v);

			foreach (Variable v in late.Values)
				c.m_TakenVariables.Add(v);

			FunctionCode made = c.Body(f, code.Name);

			if (c.m_Refused != null)
				throw c.m_Refused; // a pattern that is too large

			code.Become(made);

			foreach (FunctionCode inner in code.Functions)
				SetSource(inner, file.Source, file.Name);

			LetGoOfTree(code);
			runtime.GiveBack(room);
#if JSENGINE_PACKAGE

			if (file.Compiled != null)
				file.Compiled(code);
#endif
		}

		// The variables that late functions take lead to the scopes around them, and those to the trees of other functions. Of all that only the kind of the scope is asked for later.
		static void LetGoOfTree(FunctionCode code)
		{
			foreach (FunctionCode inner in code.Functions)
			{
				if (inner.Late == null)
				{
					LetGoOfTree(inner);
					continue;
				}

				inner.Late.Function.Uses = null;

				foreach (Variable v in inner.Late.Around)
				{
					LetGo(v);

					if (v.Holder != null)
						LetGo(v.Holder);
				}
			}
		}

		static readonly Scope[] s_Around = new Scope[(int)ScopeKind.With + 1];

		static void LetGo(Variable v)
		{
			// A text of eval finds its variables through the scopes.
			if (v.Scope == null || v.Scope.IsAroundLate || v.Scope.HasEval)
				return;

			v.Body = v.StartsAs = null;

			ref Scope scope = ref s_Around[(int)v.Scope.Kind];

			if (scope == null)
			{
				scope = new Scope { Kind = v.Scope.Kind, IsAroundLate = true };
				scope.Function = scope;
			}

			v.Scope = scope;
		}
	}
}
