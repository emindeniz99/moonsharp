using System;
using System.Collections.Generic;
using JsEngine.Parsing;

namespace JsEngine
{
	// A file with compiled code: ../Bytecode.md. This is what the writer (BytecodeWriter.cs) and the reader (BytecodeFile.cs) share.
	static class Bytecode
	{
		// Raise it with each change of the format, of the instructions, of what one of them does, or of the numbers of the functions of Math. Tests/Api compares the table below with it.
		public const int Version = 5;

		public const int Magic = 0x4342534a; // JSBC
		public const int Header = 20; // to the end of the hash
		public const int MostDeep = 256; // functions in functions; the parser stops at 200 levels

		// What a file is.
		public const int IsModule = 1, IsText = 2, IsTypeScript = 4, HasBigIntegers = 8; // IsText: only the source, for a script that calls eval by its name

		// The kinds of a constant.
		public const int Undefined = 0, Null = 1, True = 2, False = 3, Hole = 4, Whole = 5, Double = 6, Text = 7, BigInteger = 8, Expression = 9, Literal = 10, GlobalObject = 11, Decorator = 12, Member = 13, Template = 14,
			PrivateName = 15, Ones = 16;

		// The bits of a function.
		public const int HasRest = 1, RestOnStack = 2, Strict = 4, Async = 8, Generator = 16, PlainArguments = 32, StrictPlaces = 64, ArgumentsStay = 128;

		// What A, B, C and N of each instruction are, in the order of Op. `-`: nothing, and 0.
		//   Without a sign: r register, K constant, x constant or 0, f function, c class, o literal, p pattern, u variable of the closure, v value of the closure, # a number, b 0, 1 or 2, w how many registers.
		//   With one: k register or ~constant, q register or -1, i 16 bits, j a jump, J a jump forward, n the name of a cache (as the distance from the one after the last name).
		//   N: ? all, m a function of Math, else the largest that it can be.
		// `!` is an instruction that no file has: of the debugger, of eval and of a HeapRecorder.
		const string Table =
			"rr-- rK-- r-n- -nk- rr-1 rv-- rux- uxk1 rrx- rxk1 r--1 r--- r--- rrn2 rrn2 ---? rnk1 rrk- rkk- rrk- rr-- rrr- rkr- rrn- " + // Move .. Self
			"rrr- rrr- rrr- rrr- rrr- rrK- rrK- rrK- rrK- rrK- rkk5 rri5 r-Jm rrJm r##8 rr#1 rr-- rr-- rr-1 r--? rkk3 rkk3 rkk1 " + // AddRR .. CmpEq
			"--j- r-j- r-j- r-j- rrj2 kkj3 kkj3 kkj3 kkj3 kkj- kkj- kkj- kkj- rkj- " + // Jmp .. LoopLt
			"rrb? rrr? rrr? rru? rrv? rrq? rrb1 k--- k--1 K--1 rf-- rcq1 rro1 rkkm rpb- rr#- rr#- rK-- r--1 rrj- " + // Call .. ForOf
			"b-w- rrw1 rrw- k--- k--- !--- r--- " + // StartGenerator .. AsyncFail
			"-r#- ---- r--- ---- -r#2 -r-- -nr2 rr-- rrk- rkk- -k-- rr-1 r--- r-n- rkk1 rkrf rr-- rk-- rrr? r--- rrb- rrb- rr-1 r--- rr#- rn-- rfr- ---- " + // HandOver .. StartAsync
			"rr-- rr-- rr-- r--- rr-- rr-- rr#- r--- rr-1 rrk- rK-- rrr- rr-3 rrn- rrn1 rb-- rnk- rr-- r--- !--- !--- !--- !--- !--- rrr- !--- #---"; // AsyncDelegate .. Steps

		public const string Kinds = "-rKxfcopuv#bwkqijJn"; // from k on with a sign
		public const int Register = 1, SomeConstant = 2, FirstSigned = 13, RegisterOrConstant = 13, Jump = 16, Forward = 17, NameOf = 18;
		public const int AnyN = 127, Refused = -1;

		// For each instruction: the kinds of A, B and C, 5 bits each, and the largest N.
		public static readonly int[] Forms = MakeForms();

		static int[] MakeForms()
		{
			var all = new int[(Table.Length + 1) / 5];

			for (int k = 0; k < all.Length; k++)
			{
				char n = Table[5 * k + 3];
				all[k] = Table[5 * k] == '!' ? Refused : Kinds.IndexOf(Table[5 * k]) | Kinds.IndexOf(Table[5 * k + 1]) << 5 | Kinds.IndexOf(Table[5 * k + 2]) << 10
					| (n == '-' ? 0 : n == '?' ? AnyN : n == 'm' ? Runtime.MathNames.Length - 1 : n <= '9' ? n - '0' : n - 'a' + 10) << 15;
			}

			return all;
		}

		// Of all but itself. It finds damage, not intent: who writes a file can make it right.
		public static ulong HashOf(byte[] file) { return Hash(file, 0, Header - 8) ^ Hash(file, Header, file.Length); }

		static ulong Hash(byte[] bytes, int from, int end)
		{
			ulong hash = (ulong)(end - from) * 0x9E3779B97F4A7C15;

			for (; from + 8 <= end; from += 8)
			{
				hash = (hash ^ BitConverter.ToUInt64(bytes, from)) * 0xC2B2AE3D27D4EB4F;
				hash ^= hash >> 29;
			}

			for (; from < end; from++)
				hash = (hash ^ bytes[from]) * 0x100000001B3;

			return hash ^ hash >> 32;
		}
	}

	// What a script declares at its top, and the cells that its code wants, by their names: kept for a file.
	sealed class ScriptRecord
	{
		public string[] Names, Cells;
		public VariableKind[] Kinds;
	}

	// The file that a function came from. The core knows only this class: BytecodeFile is not in a program that never loads one.
	abstract class CodeFile : IHeld
	{
		public abstract bool Read(FunctionCode code, bool asks);
		public abstract string Source { get; } // null without it
		public abstract string Importer { get; } // the name that import() gives the loader
		public abstract void LineOf(int position, out int line, out int column); // 0 when the file does not say it
		public abstract byte[] PlacesOf(FunctionCode code);
		public abstract void Visit(MemoryMeter meter);
	}

	// The script or the module (into) of a file: Runtime.LoadBytecode. It comes with the bytes, for the same reason.
	delegate JsFunction BytecodeLoader(Runtime runtime, byte[] bytes, string name, Module into, out string text, out bool isTypeScript, out string fileName);

	// Compiled code from an earlier start: JsCache, which is not in a program that makes none.
	abstract class CodeCache
	{
		public static int Shortest = 1000; // characters: a shorter text is compiled in the time that it takes to open a file

		// The code of a text, as Runtime.CodeOf gives it, or null: compile it. wanted: then what to Keep when that has gone well, or null.
		// form: what else the code depends on, such as the settings of JSX, or null.
		public abstract JsFunction Find(Runtime r, string text, bool isTypeScript, string name, Module into, string[] parameters, string form, Action<FunctionCode> seen, out object wanted);
		public abstract void Keep(object wanted);
		public abstract void Begin(); // to write, now that the scripts have started
	}

	// The file is wrong. No script and no function of the library catches it.
	sealed class DamagedException : Exception
	{
		public DamagedException(string message) : base(message) { }
	}
}
