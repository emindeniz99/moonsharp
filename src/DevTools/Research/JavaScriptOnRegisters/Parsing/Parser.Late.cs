// Functions that are compiled at their first call.
//
// A text is read once when it is loaded, since an error in it has to come then. But a game calls a small part of its functions in the first second and many
// never, so what is kept of a function inside is not its tree: only where it stands, and what the functions around it have to know: the names that it takes
// from outside. At its first call its own text is read again, and the functions inside that, which were checked too, are skipped (Compiler.Late.cs).
using System;
using System.Collections.Generic;

namespace JsEngine.Parsing
{
	/// <summary>What is kept of a function until its first call.</summary>
	internal sealed class LateFunction
	{
		/// <summary>Where to read it from: an arrow function from its start, another one from its parameters.</summary>
		public int At;
		public int Start, End; // as its toString gives it
		public NodeKind Kind;
		public FunctionKind FunctionKind;
		public bool Async, Generator, Strict, UsesThis, UsesSuper;
		/// <summary>The parameters before the first with a default.</summary>
		public int Length;
		/// <summary>Of a function expression: its own name, which only it sees.</summary>
		public string Name;
		public FreeName[] Names;
		/// <summary>The functions in it that are late too, in the order of the text.</summary>
		public LateFunction[] Inner;
		/// <summary>The uses that Names are from, until the function around it is compiled.</summary>
		public Identifier[] Uses;
		/// <summary>The regular expressions in it and not in Inner, until the compiler has checked them.</summary>
		public RegExpLiteral[] Patterns;
		public static readonly RegExpLiteral[] NoPatterns = new RegExpLiteral[0];

		public long Bytes
		{
			get
			{
				long bytes = 140 + 16 * Names.Length;

				foreach (LateFunction inner in Inner)
					bytes += inner.Bytes;

				return bytes;
			}
		}
	}

	/// <summary>A name that a function takes from outside, and what it does with it.</summary>
	internal struct FreeName
	{
		public string Name;
		public byte Uses;
		public const byte Reads = 1, Writes = 2, WritesAgain = 4;
	}

	internal sealed partial class Parser
	{

		readonly bool m_MakesLate;
		LateFunction[] m_Inner; // when a late function is read: those in it
		bool m_NeedsWhole;
		int m_LastWholeAt = -1; // the last place that keeps the functions around it from being late
		int m_CalledAt = -1; // after a ( or a !: a function there is called at once, and is no late one
		bool m_InCall; // among what a function gets that is called where it stands: a library gives itself what it is made of
		LateFunction[] m_Lates = new LateFunction[4];
		int m_LateCount;

		static readonly LateFunction[] s_NoFunctions = new LateFunction[0];
		static readonly FreeName[] s_NoNames = new FreeName[0];
		static readonly Identifier[] s_NoUses = new Identifier[0];

		void NeedWhole()
		{
			if (!m_MakesLate || m_NeedsWhole)
				return;

			m_NeedsWhole = true;
			L.Fail("", L.Start); // the text is read again from its start
		}

		// Code of a direct eval in the function of this scope, which ends here, can declare variables that the functions inside see.
		void CheckEval(Scope function, int start)
		{
			if (function.DeclaresByEval && m_LateCount > 0 && m_Lates[m_LateCount - 1].At >= start)
				NeedWhole();
		}

		// f was read, from its first character on or from its parameters.
		void MakeLate(FunctionNode f, int from, int refMark, int scopeMark, int mark)
		{
			if (!m_MakesLate || m_InCall || Failed || f.End - f.Start < ParserOptions.ShortestLate || m_LastWholeAt >= f.Start || m_CalledAt == f.Start)
				return;

			Scope scope = f.Scope;

			for (int i = BlockFunctionsBefore(f.Start); i < m_BlockFunctionCount; i++)
				ShowOutside(m_BlockFunctions[i]);

			ForgetDeclarations(f.Start);
			var late = new LateFunction
			{
				At = from, Start = f.Start, End = f.End, Kind = f.Kind, Async = f.Async, Generator = f.Generator, Strict = scope.Strict, UsesThis = scope.UsesThis, UsesSuper = scope.UsesSuper,
				Name = f.Kind == NodeKind.FunctionExpression && f.Id != null ? f.Id.Name : null,
			};

			while (late.Length < f.Params.Length && f.Params[late.Length].Kind != NodeKind.RestElement && f.Params[late.Length].Kind != NodeKind.AssignmentPattern)
				late.Length++;

			TakeNames(late, scope, refMark);
			m_Scopes[scopeMark] = scope;
			m_ScopeCount = scopeMark + 1;
			late.Inner = TakeInner(f.Start);
			late.Patterns = TakePatterns(f.Start);

			if (m_LateCount == m_Lates.Length)
				Array.Resize(ref m_Lates, 2 * m_LateCount);

			m_Lates[m_LateCount++] = late;
			f.Late = late;
			f.Body = null;
			scope.Forget();
			BackTo(mark);
		}

		int BlockFunctionsBefore(int start)
		{
			int k = m_BlockFunctionCount;

			while (k > 0 && m_BlockFunctions[k - 1].Start >= start)
				k--;

			return k;
		}

		void ForgetDeclarations(int start)
		{
			m_BlockFunctionCount = BlockFunctionsBefore(start);

			while (m_BodyVarCount > 0 && m_BodyVars[m_BodyVarCount - 1].Start >= start)
				m_BodyVarCount--;
		}

		// What was read from there on is read again: TypeScript's (a) after <T> or a ? can be the parameters of a function.
		void ForgetFrom(int start)
		{
			ForgetDeclarations(start);
			m_PatternCount = PatternsBefore(start);
			m_LateCount = LatesBefore(start);
		}

		RegExpLiteral[] m_Patterns = new RegExpLiteral[4]; // that are in no late function yet
		int m_PatternCount;

		void NotePattern(RegExpLiteral e)
		{
			if (m_PatternCount == m_Patterns.Length)
				Array.Resize(ref m_Patterns, 2 * m_PatternCount);

			m_Patterns[m_PatternCount++] = e;
		}

		int PatternsBefore(int start)
		{
			int k = m_PatternCount;

			while (k > 0 && m_Patterns[k - 1].Start >= start)
				k--;

			return k;
		}

		RegExpLiteral[] TakePatterns(int start)
		{
			int k = PatternsBefore(start);

			if (k == m_PatternCount)
				return LateFunction.NoPatterns;

			var patterns = new RegExpLiteral[m_PatternCount - k];
			Array.Copy(m_Patterns, k, patterns, 0, patterns.Length);
			m_PatternCount = k;
			return patterns;
		}

		int LatesBefore(int start)
		{
			int k = m_LateCount;

			while (k > 0 && m_Lates[k - 1].At >= start)
				k--;

			return k;
		}

		LateFunction[] TakeInner(int start)
		{
			int k = LatesBefore(start);

			if (k == m_LateCount)
				return s_NoFunctions;

			var inner = new LateFunction[m_LateCount - k];
			Array.Copy(m_Lates, k, inner, 0, inner.Length);
			m_LateCount = k;
			return inner;
		}

		// Of the uses of names in a function only those stay that mean something outside: of each name one use that reads it and two that write it.
		void TakeNames(LateFunction late, Scope scope, int refMark)
		{
			int keep = refMark, count = 0;

			for (int i = refMark; i < m_RefCount; i++)
			{
				Identifier id = m_Refs[i];

				if (id.Variable != null || Resolve(id, m_RefScopes[i], scope))
					continue; // not null: a parameter of an arrow function

				ref FreeName one = ref Found(id.Name, ref count);
				byte use = !id.Written ? FreeName.Reads : (one.Uses & FreeName.Writes) == 0 ? FreeName.Writes : FreeName.WritesAgain;

				if ((one.Uses & use) != 0)
					continue;

				one.Uses |= use;
				m_Refs[keep] = id.IsKept ? id : new Identifier { Name = id.Name, Start = id.Start, End = id.End, Written = id.Written, PassesCatch = id.PassesCatch, IsKept = true };
				m_RefScopes[keep++] = scope;
			}

			if (count > FewNames)
				m_Places.Clear();

			m_RefCount = keep;
			late.Names = count == 0 ? s_NoNames : new FreeName[count];
			Array.Copy(m_Found, late.Names, count);
			TakeUses(late, refMark);
		}

		void TakeUses(LateFunction late, int refMark)
		{
			late.Uses = m_RefCount == refMark ? s_NoUses : new Identifier[m_RefCount - refMark];
			Array.Copy(m_Refs, refMark, late.Uses, 0, late.Uses.Length);
		}

		const int FewNames = 8; // so many are looked through
		FreeName[] m_Found = new FreeName[16];
		Dictionary<string, int> m_Places;

		ref FreeName Found(string name, ref int count)
		{
			int k = 0;

			if (count > FewNames)
			{
				if (m_Places.TryGetValue(name, out k))
					return ref m_Found[k];
			}
			else
			{
				for (; k < count; k++)
					if ((object)m_Found[k].Name == name)
						return ref m_Found[k];

				if (count == FewNames)
				{
					m_Places = m_Places ?? new Dictionary<string, int>(NameComparer.Instance);

					for (k = 0; k < count; k++)
						m_Places.Add(m_Found[k].Name, k);
				}
			}

			if (count == m_Found.Length)
				Array.Resize(ref m_Found, 2 * count);

			if (count >= FewNames)
				m_Places.Add(name, count);

			m_Found[count] = new FreeName { Name = name };
			return ref m_Found[count++];
		}

		// ---- the second time ---------------------------------------------------------------------------------------

		/// <summary>The tree of one function. around: what the names mean that it takes from outside.</summary>
		public static FunctionNode ParseLate(string source, LateFunction late, ParserOptions options, Variable[] around, out Program uses, out ParseError error)
		{
			var p = new Parser(source, late, options);
			var scope = new Scope { Kind = ScopeKind.Function, IsAroundLate = true };
			scope.Function = scope;
			scope.Hold(around);
			p.m_Scope = scope;
			FunctionNode f = p.ReadLate(late);

			if (!p.Failed)
				p.ResolveReferences();

			p.KeepLists();
			uses = new Program { Uses = p.m_Refs, UsedIn = p.m_RefScopes, UseCount = p.m_RefCount };
			error = null;

			if (p.L.Error == null)
				return f;

			error = new ParseError { Message = p.L.Error, Offset = p.L.ErrorAt };
			error.Line = SourceText.LineOf(source, error.Offset, out error.Column);
			return null;
		}

		FunctionNode ReadLate(LateFunction late)
		{
			m_Inner = late.Inner;
			m_InFunction = true;
			m_Strict = late.Strict;
			L.Next();

			if (late.Kind == NodeKind.ArrowFunctionExpression)
				return ParseMaybeAssign(false) as FunctionNode;

			var f = new FunctionNode(late.Kind) { Async = late.Async, Generator = late.Generator, FunctionKind = late.FunctionKind };
			EnterFunction(late.Async, late.Generator, false);
			m_AllowSuperProperty = true;
			OpenScope(ScopeKind.Function);

			if (late.Name != null)
				m_Scope.Add(late.Name, VariableKind.FunctionName, 0);

			ParseParametersAndBody(f, false);
			f.Scope = CloseScope();
			f.Start = late.Start;
			f.End = late.End;
			return f;
		}

		// The late function inside this one that is read from there, else null.
		LateFunction InnerAt(int at)
		{
			int low = 0, high = m_Inner.Length;

			while (low < high)
			{
				int middle = (low + high) >> 1;

				if (m_Inner[middle].At < at)
					low = middle + 1;
				else
					high = middle;
			}

			return low < m_Inner.Length && m_Inner[low].At == at ? m_Inner[low] : null;
		}

		// f, whose scope is open, was read when the text was loaded: the parser goes on behind it.
		bool Skip(FunctionNode f)
		{
			LateFunction late = m_Inner != null ? InnerAt(L.Start) : null;

			if (late != null)
				Skip(f, late);

			return late != null;
		}

		void Skip(FunctionNode f, LateFunction late)
		{
			int refMark = m_RefCount;
			f.Late = late;
			m_Scope.Strict = late.Strict;
			m_Scope.UsesThis = late.UsesThis;
			m_Scope.UsesSuper = late.UsesSuper;

			foreach (FreeName one in late.Names)
				for (int use = FreeName.Reads; use <= FreeName.WritesAgain; use <<= 1)
					if ((one.Uses & use) != 0)
						AddRef(new Identifier { Name = one.Name, Written = use != FreeName.Reads, Start = late.At, End = late.At });

			TakeUses(late, refMark);
			L.SkipTo(late.End);
			L.Next();
		}

		Expression SkipArrow(LateFunction late)
		{
			var f = new FunctionNode(NodeKind.ArrowFunctionExpression) { Async = late.Async, FunctionKind = FunctionKind.Arrow };
			int start = L.Start;
			Outer outer = EnterFunction(late.Async, false, true);
			OpenScope(ScopeKind.Arrow);

			if (late.UsesThis)
				MarkOwner(UseThis);

			foreach (FreeName one in late.Names)
				if ((object)one.Name == n_arguments)
					ArgumentsGoOut(1);

			Skip(f, late);
			f.Scope = CloseScope();
			LeaveFunction(outer);
			m_LastArrowAt = start;
			return Finish(f, start);
		}
	}
}
