using System;

namespace MoonSharp.Interpreter
{
	/// <summary>
	/// Parts of Luau's syntax (https://luau.org) that are not in Lua 5.2, for
	/// <see cref="ScriptOptions.LuauFeatures"/>. All are off by default.
	/// </summary>
	[Flags]
	public enum LuauFeatures
	{
		/// <summary>
		/// Lua 5.2 only.
		/// </summary>
		None = 0,

		/// <summary>
		/// Compound assignment: <c>+= -= *= /= %= ^= ..=</c>, and <c>//=</c> together with FloorDivision.
		/// </summary>
		CompoundAssignment = 0x1,

		/// <summary>
		/// The <c>continue</c> statement. <c>continue</c> stays an ordinary name everywhere else.
		/// </summary>
		ContinueStatement = 0x2,

		/// <summary>
		/// Strings between backticks with expressions in braces: <c>`{name} has {count + 1}`</c>.
		/// </summary>
		StringInterpolation = 0x4,

		/// <summary>
		/// <c>if condition then value elseif condition then value else value</c> as an expression.
		/// </summary>
		IfExpression = 0x8,

		/// <summary>
		/// Floor division: <c>a // b</c> is <c>math.floor(a / b)</c>, with the metamethod <c>__idiv</c>.
		/// </summary>
		FloorDivision = 0x10,

		/// <summary>
		/// Binary integers and '_' between the digits of any number: <c>0b1010</c>, <c>1_000_000</c>, <c>0xFF_FF</c>.
		/// </summary>
		NumberLiterals = 0x20,

		/// <summary>
		/// Types of variables, parameters and results, generic functions, <c>type</c> and <c>export type</c>, and
		/// <c>value :: type</c>. They are read and ignored: nothing checks them, and they change no value.
		/// </summary>
		TypeAnnotations = 0x40,

		/// <summary>
		/// <c>for key, value in t do</c> over a table, first 1 to #t and then the other keys, and the metamethod
		/// <c>__iter</c>. Without it such a loop gives the values of the table, an extension of MoonSharp.
		/// </summary>
		GeneralizedIteration = 0x80,

		/// <summary>
		/// Everything above. Later versions can add to it, so a host that wants a fixed syntax names the features.
		/// </summary>
		All = CompoundAssignment | ContinueStatement | StringInterpolation | IfExpression | FloorDivision | NumberLiterals
			| TypeAnnotations | GeneralizedIteration,
	}
}
