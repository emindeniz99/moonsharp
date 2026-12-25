using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using JsEngine;

// app hostile: files with compiled code that no compiler writes, one for each rule of BytecodeFile.cs, made byte by byte. Each has to end as its line says, and soon. `app damage` finds what nobody thought of; this says that each
// check is there.
static class Hostile
{
	static byte[] N(int n)
	{
		var all = new List<byte>();

		for (; n > 127; n >>= 7)
			all.Add((byte)(n | 128));

		all.Add((byte)n);
		return all.ToArray();
	}

	static byte[] S(int n) { return N(n << 1 ^ n >> 31); }

	static byte[] Join(params byte[][] parts) { return parts.SelectMany(p => p).ToArray(); }

	static byte[] I(Op op, params byte[][] operands) { return Join(new[] { new[] { (byte)op } }.Concat(operands).ToArray()); }

	sealed class Function
	{
		public int Bits, Kind, Parameters, Registers = 8, Arguments, Generator, Names, Count = -1, Inner = -1, Handlers, Constants = -1;
		public byte[] Captures = N(0), Values = N(0), K = new byte[0], NameList = new byte[0], Objects = N(0), Patterns = N(0), Classes = N(0), HandlerList = new byte[0];
		public byte[][] Code;

		public byte[] Record()
		{
			// The number of literals, patterns and classes stands at the front, their bytes later: here each is its number first and then its bytes.
			return Join(N(0), N(Bits), N(Kind), N(Parameters), N(Registers), N(0), N(Arguments), N(Generator), N(0), N(0), Captures, Values,
				N(Count >= 0 ? Count : Code.Length), N(Constants >= 0 ? Constants : K.Length == 0 ? 0 : 2), N(Names), new[] { Objects[0] }, new[] { Patterns[0] }, new[] { Classes[0] }, N(Handlers),
				K, NameList, Objects.Skip(1).ToArray(), Patterns.Skip(1).ToArray(), Classes.Skip(1).ToArray(), HandlerList, Join(Code));
		}
	}

	// Two constants, 7 and the text "a".
	static readonly byte[] s_K = Join(N(Bytecode.Whole), S(7), N(Bytecode.Text), N(0));
	static readonly byte[] s_Return = I(Op.Ret, S(~0));

	static byte[] File(params Function[] functions) { return File(functions, null, null); }

	static byte[] File(Function[] functions, int[] inner, byte[] texts)
	{
		byte[][] records = functions.Select(f => f.Record()).ToArray();
		var table = N(records.Length);

		for (int k = 0; k < records.Length; k++)
			table = Join(table, N(records[k].Length), N(inner != null ? inner[k] : k == 0 ? records.Length - 1 : 0));

		byte[] own = Join(N(0), N(0)); // nothing declared, no cells
		byte[] file = Join(BitConverter.GetBytes(Bytecode.Magic), new byte[] { Bytecode.Version, 0, 0, (byte)JsBytecode.Code }, new byte[12], texts ?? Join(N(1), N(1), new[] { (byte)'a' }), table, N(0), N(0), N(0), N(own.Length), own,
			Join(records));
		BitConverter.GetBytes(file.Length).CopyTo(file, 8);
		BitConverter.GetBytes(Bytecode.HashOf(file)).CopyTo(file, 12);
		return file;
	}

	static Function F(params byte[][] code) { return new Function { K = s_K, Code = code }; }

	static readonly byte[] s_Undefined = I(Op.LoadK, N(1), N(0));

	public static int Run()
	{
		// The tables come before the name of the file; what only shows while it runs has no name either.
		const string damaged = "The bytecode of a is damaged", early = "The bytecode is damaged", late = "The bytecode of a script is damaged", limit = "Error: the time limit is over";
		Function inner = F(s_Return);
		var many = new byte[][] { }.Concat(Enumerable.Repeat(I(Op.NewArray, N(2), N(0), N(30000)), 60000)).Append(s_Return).ToArray();
		var cases = new (string Name, byte[] File, string Result)[]
		{
			("a good one", File(F(s_Return)), "7"),
			("a good one with a function", File(F(I(Op.Closure, N(2), N(0)), I(Op.CallRegister, N(3), N(1), N(2), N(0)), I(Op.Ret, S(1))), inner), "7"),
			("a good loop", File(F(I(Op.Jmp, S(0)), s_Return)), limit),
			("a register that is not in the frame", File(F(I(Op.Move, N(1), N(8)), s_Return)), damaged),
			("a register or constant beyond both ends", File(F(I(Op.Ret, S(8)))), damaged),
			("a constant that is not there", File(F(I(Op.LoadK, N(1), N(2)), s_Return)), damaged),
			("a constant below them all", File(F(I(Op.Ret, S(~2)))), damaged),
			("a name that is not there", File(F(I(Op.GetGlobal, N(1), S(0)), s_Return)), damaged),
			("a name below them all", File(F(I(Op.GetGlobal, N(1), S(-1)), s_Return)), damaged),
			("a function that is not there", File(F(I(Op.Closure, N(1), N(0)), s_Return)), damaged),
			("a class that is not there", File(F(I(Op.Class, N(1), N(0), S(-1), N(0)), s_Return)), damaged),
			("a literal that is not there", File(F(I(Op.NewObject, N(1), N(1), N(0), N(0)), s_Return)), damaged),
			("a pattern that is not there", File(F(I(Op.Unpack, N(1), N(0), N(0)), s_Return)), damaged),
			("a variable of the closure that is not there", File(F(I(Op.GetUp, N(1), N(0), N(0)), s_Return)), damaged),
			("a value of the closure that is not there", File(F(I(Op.GetValue, N(1), N(0)), s_Return)), damaged),
			("a jump behind the end", File(F(I(Op.Jmp, S(2)), s_Return)), damaged),
			("a jump before the beginning", File(F(I(Op.Jmp, S(-1)), s_Return)), damaged),
			("no instruction", File(F(new byte[] { 250 }, s_Return)), early),
			("one of the debugger", File(F(I(Op.Trap), s_Return)), damaged),
			("one of eval", File(F(I(Op.DirectEval), s_Return)), damaged),
			("an N that is none", File(F(I(Op.Bits, N(1), S(1), S(1), N(6)), s_Return)), damaged),
			("no end", File(F(s_Undefined)), late),
			// What would go on for ever without a look at the time.
			("a short way of Math that leads back", File(F(I(Op.MathStart, N(1), S(0), N(1)), s_Return)), damaged),
			("a handler inside of what it is for", File(new Function { K = s_K, Code = new[] { I(Op.Throw, S(0), N(0)), s_Return }, Handlers = 1, HandlerList = Join(N(0), N(1), N(int.MaxValue), N(1)) }), damaged),
			("a pattern that leads back", File(new Function { K = s_K, Patterns = Join(N(1), N(1 << 1), N(1), N(0)), Code = new[] { I(Op.NewArray, N(1), N(1), N(0)), I(Op.Unpack, N(1), N(0), N(1)), s_Return } }), damaged),
			// What would take memory without a look at the limit.
			("too many large arrays", File(new Function { K = s_K, Registers = 32000, Code = many }), damaged),
			("a count beyond the file", File(new Function { K = s_K, Code = new[] { s_Return }, Count = 60000 }), damaged),
			("constants beyond the file", File(new Function { K = s_K, Code = new[] { s_Return }, Constants = 30000 }), damaged),
			("too many registers", File(new Function { K = s_K, Registers = 40000, Code = new[] { s_Return } }), damaged),
			("more parameters than registers", File(new Function { K = s_K, Parameters = 8, Code = new[] { s_Return } }), damaged),
			("no register for a rest", File(new Function { K = s_K, Parameters = 7, Bits = Bytecode.HasRest, Code = new[] { s_Return } }), damaged),
			("arguments beyond the frame", File(new Function { K = s_K, Arguments = 9, Code = new[] { s_Return } }), damaged),
			("a generator without its register", File(new Function { K = s_K, Bits = Bytecode.Generator, Code = new[] { s_Return } }), damaged),
			("a function of the file that captures", File(new Function { K = s_K, Captures = Join(N(1), N(0)), Code = new[] { s_Return } }), damaged),
			("a capture of a register that is not there", File(F(I(Op.Closure, N(2), N(0)), s_Return), new Function { K = s_K, Captures = Join(N(1), N(8 << 2 | 1)), Code = new[] { s_Return } }), damaged),
			("a capture of a variable that is not there", File(F(I(Op.Closure, N(2), N(0)), s_Return), new Function { K = s_K, Captures = Join(N(1), N(0)), Code = new[] { s_Return } }), damaged),
			("a function in itself", File(new[] { F(s_Return), inner }, new[] { 0, 1 }, null), early),
			("a function that nobody has", File(new[] { F(s_Return), inner }, new[] { 0, 0 }, null), early),
			("one function too many", File(new[] { F(s_Return), inner }, new[] { 2, 0 }, null), early),
			("functions too deep", File(Enumerable.Repeat(inner, 300).ToArray(), Enumerable.Range(0, 300).Select(k => k < 299 ? 1 : 0).ToArray(), null), early),
			("a text beyond the file", File(new[] { F(s_Return) }, null, Join(N(1), N(10000), new[] { (byte)'a' })), early),
			("a literal in a literal in a ..", File(new Function { K = Join(Enumerable.Repeat(Join(N(Bytecode.Literal), N(0), N(1)), 100000).Append(s_K).ToArray()), Constants = 1, Code = new[] { s_Return } }), damaged),
			("a pattern that is wrong", File(new Function { K = Join(N(Bytecode.Whole), S(7), N(Bytecode.Expression), N(0), N(0)), Code = new[] { s_Return } }), "SyntaxError: Invalid flags supplied to RegExp constructor 'a'"),
			// The bits of these are a tag inside of the engine.
			("a number that is not one", File(new Function { K = Join(N(Bytecode.Double), new byte[] { 0, 0, 0, 0, 8, 0, 0xFC, 0xFF }), Constants = 1, Code = new[] { I(Op.Ret, S(~0)) } }), "NaN"),
			// Nobody looks at the types of registers before: these are the exceptions of .NET that become a JsException.
			("a cell that is none", File(F(s_Undefined, I(Op.GetCell, N(2), N(1), N(0)), s_Return)), late),
			("a list that is none", File(F(s_Undefined, I(Op.AddList, N(1), N(1), N(1)), s_Return)), late),
			("a pattern that is a text", File(F(I(Op.RegExp, N(1), N(1)), s_Return)), late),
		};
		int bad = 0;

		foreach (var (name, file, expected) in cases)
		{
			string result;
			long start = Stopwatch.GetTimestamp(), before = GC.GetAllocatedBytesForCurrentThread();

			try
			{
				using var engine = new Engine(new EngineOptions { TimeLimitMs = 100, MemoryLimit = 16 << 20 });
				result = engine.Load(file).Run().ToString();
			}
			catch (JsException e) { result = e.ErrorText.StartsWith("Error: The bytecode") ? e.ErrorText.Substring(7) : e.ErrorText; }
			catch (Exception e) { result = e.ToString(); }

			double ms = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
			long megabytes = GC.GetAllocatedBytesForCurrentThread() - before >> 20;

			if (result == expected && ms < 1500 && megabytes < 100)
				continue;

			bad++;
			Console.WriteLine("WRONG " + name + ": " + result + " in place of " + expected + ", " + ms.ToString("F0") + " ms, " + megabytes + " MB");
		}

		Console.WriteLine(cases.Length + " files that no compiler writes, " + bad + " end in another way than they should");
		return bad == 0 ? 0 : 1;
	}
}
