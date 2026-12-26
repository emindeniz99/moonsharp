#if !JSENGINE_NO_REGEXP // a tick of a Unity game: LeftOut.cs
using System.Collections.Generic;

namespace JavaScriptRegExp
{
	/// <summary>The part that knows \p{...}. A build without it has no tables.</summary>
	interface IUnicodeProperties
	{
		/// <summary>False when there is no such property. <paramref name="strings"/>: sequences of code points, for the flag v.</summary>
		bool Find(string name, string value, bool withStrings, out CharSet set, out List<int[]> strings);
	}

	/// <summary>A compiled pattern. It does not change, so contexts and threads can share it.</summary>
	sealed class RegExpProgram
	{
		internal static IUnicodeProperties Properties = null;

		internal readonly int[] Code, Data;
		internal readonly int Registers, StartSet, StartChar, SecondChar;
		internal readonly bool Anchored, SkipsRun, Unicode;

		public string Source { get; private set; }
		public RegExpFlags Flags { get; private set; }

		/// <summary>With group 0, the whole match.</summary>
		public int GroupCount { get; private set; }

		/// <summary>The names of the groups in the order of the pattern, and the group of each. A name can be there twice.</summary>
		public string[] GroupNames { get; private set; }
		public int[] GroupNumbers { get; private set; }

		/// <summary>What it cost to compile it, about one for each number that was looked at.</summary>
		public int Cost { get; private set; }

		/// <summary>Throws a <see cref="RegExpSyntaxException"/>.</summary>
		public RegExpProgram(string pattern, string flags) : this(Parser.Read(pattern, flags)) { }

		/// <summary>Null and the error, without an exception, unless compiling the pattern would take too long.</summary>
		public static RegExpProgram Make(string pattern, string flags, out string error)
		{
			Parser parser = Parser.Read(pattern, flags);
			error = parser.Error;
			return error == null ? new RegExpProgram(parser) : null;
		}

		/// <summary>What is wrong with a pattern, or null. It is read only.</summary>
		public static string ErrorOf(string pattern, string flags) { return Parser.Read(pattern, flags).Error; }

		RegExpProgram(Parser parser)
		{
			if (parser.Error != null)
				throw new RegExpSyntaxException(parser.Error);
			Source = parser.Source;
			Flags = parser.Flags;
			Unicode = (Flags & (RegExpFlags.Unicode | RegExpFlags.UnicodeSets)) != 0;
			Compiler compiler = new Compiler(Unicode, parser.Groups);
			compiler.Compile(parser.Root);
			Code = compiler.Code;
			Data = compiler.Data;
			Registers = compiler.Registers;
			StartSet = compiler.StartSet;
			StartChar = compiler.StartChar;
			SecondChar = compiler.SecondChar;
			Anchored = compiler.Anchored;
			SkipsRun = compiler.SkipsRun;
			GroupCount = parser.Groups;
			GroupNames = parser.Names != null ? parser.Names.ToArray() : new string[0];
			GroupNumbers = parser.NameGroups != null ? parser.NameGroups.ToArray() : new int[0];
			Cost = JavaScriptRegExp.Cost.Now;
		}
	}
}
#endif
