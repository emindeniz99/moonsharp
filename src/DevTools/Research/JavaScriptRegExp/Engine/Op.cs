#if !JSENGINE_NO_REGEXP // a tick of a Unity game: LeftOut.cs
namespace JavaScriptRegExp
{
	/// <summary>The instructions. S is the place of a set in the data (AnyCharacter: every character), T a place in the code, R a register.</summary>
	static class Op
	{
		internal const int AnyCharacter = -1, NoHint = -1;

		internal const int Match = 0;
		internal const int Char = 1;            // c
		internal const int Char2 = 2;           // a b: one of two
		internal const int Text = 3;            // n, n characters
		internal const int Text2 = 4;           // n, n pairs
		internal const int Set = 5;             // S
		internal const int SetBehind = 6;       // S: the character before
		internal const int Jump = 7;            // T, always backwards
		internal const int Skip = 8;            // T, always forwards
		internal const int Fork = 9;            // T: go on, T is the other way
		internal const int ForkLazy = 10;       // T: go to T, to go on is the other way
		internal const int Branch = 11;         // S T: to T when the next character is not in the set
		internal const int BranchFork = 12;     // S T: the same; when it is, T is the other way
		internal const int Save = 13;           // R: the position into a register
		internal const int CheckMoved = 14;     // R: fails where the register says it was
		internal const int Clear = 15;          // R R: captures from the first to the last
		internal const int Zero = 16;           // R
		internal const int Loop = 17;           // R min max lazy T; R counts, R + 1 has the position; T is the way out, Enter follows
		internal const int Enter = 18;          // R
		internal const int Greedy = 19;         // S min max hint
		internal const int GreedyOnly = 20;     // S min max: what follows cannot match earlier
		internal const int Lazy = 21;           // S min max hint
		internal const int BackReference = 22;  // ignoreCase behind n, n groups
		internal const int Look = 23;           // R: R has the height of the stack, R + 1 the position
		internal const int LookEnd = 24;        // R
		internal const int LookNot = 25;        // R T
		internal const int LookNotEnd = 26;     // R
		internal const int Start = 27;
		internal const int End = 28;
		internal const int LineStart = 29;
		internal const int LineEnd = 30;
		internal const int Boundary = 31;
		internal const int Inside = 32;
		internal const int FoldedBoundary = 33;
		internal const int FoldedInside = 34;
	}
}
#endif
