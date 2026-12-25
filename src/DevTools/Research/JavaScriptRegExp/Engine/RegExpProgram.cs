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
	public sealed class RegExpProgram
	{
		internal static IUnicodeProperties Properties;

		internal readonly int[] Code, Data;
		internal readonly int Registers, StartSet, StartChar;
		internal readonly bool Anchored, Unicode;

		public RegExpFlags Flags { get; private set; }

		/// <summary>With group 0, the whole match.</summary>
		public int GroupCount { get; private set; }

		/// <summary>The names of the groups in the order of the pattern, and the group of each. A name can be there twice.</summary>
		public string[] GroupNames { get; private set; }
		public int[] GroupNumbers { get; private set; }

		public RegExpProgram(string pattern, string flags)
		{
			Flags = Parser.ParseFlags(flags);
			Parser parser = new Parser(pattern, Flags);
			Node node = parser.Parse();
			Unicode = (Flags & (RegExpFlags.Unicode | RegExpFlags.UnicodeSets)) != 0;
			Compiler compiler = new Compiler(Unicode, parser.Groups);
			compiler.Compile(node);
			Code = compiler.Code;
			Data = compiler.Data;
			Registers = compiler.Registers;
			StartSet = compiler.StartSet;
			StartChar = compiler.StartChar;
			Anchored = compiler.Anchored;
			GroupCount = parser.Groups;
			GroupNames = parser.Names.ToArray();
			GroupNumbers = parser.NameGroups.ToArray();
		}

		/// <summary>Makes \p{...} work.</summary>
		public static void UseUnicodeProperties() { Properties = new UnicodeProperties(); }
	}
}
