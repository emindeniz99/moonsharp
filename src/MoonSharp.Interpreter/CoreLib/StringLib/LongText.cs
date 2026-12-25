using System;
using System.Text;

namespace MoonSharp.Interpreter.CoreLib.StringLib
{
	/// <summary>
	/// The string operations that allocate one block as large as a script asks for. When the runtime has no such
	/// block they raise Lua's "not enough memory", which pcall catches, instead of an OutOfMemoryException.
	/// Nothing else is caught: after a failure in the middle of other work the state of the Script is unknown.
	/// </summary>
	internal static class LongText
	{
		// For a shorter string the operation is as before: a block of 64 KB fails only when little else works.
		public const int Long = 1 << 15;

		public static string Concat(string a, string b)
		{
			return a.Length + b.Length < Long ? a + b : ConcatLong(a, b);
		}

		static string ConcatLong(string a, string b)
		{
			try
			{
				return a + b;
			}
			catch (OutOfMemoryException)
			{
				throw ScriptRuntimeException.NotEnoughMemory();
			}
		}

		public static string Concat(string[] texts, long length)
		{
			if (length < Long)
				return string.Concat(texts);

			try
			{
				return string.Concat(texts);
			}
			catch (OutOfMemoryException)
			{
				throw ScriptRuntimeException.NotEnoughMemory();
			}
		}

		// The strings of one character below 256, each made when it is first asked for. A script that goes over a
		// text with sub(i, i), byte and char or a pattern of one character gets them without an allocation.
		static readonly string[] s_OneCharacter = new string[256];

		public static string OneCharacter(char c)
		{
			if (c >= 256)
				return c.ToString();

			return s_OneCharacter[c] ?? (s_OneCharacter[c] = c.ToString());
		}

		public static string Substring(string s, int start, int length)
		{
			if (length == 1)
				return OneCharacter(s[start]);

			return length < Long ? s.Substring(start, length) : SubstringLong(s, start, length);
		}

		static string SubstringLong(string s, int start, int length)
		{
			try
			{
				return s.Substring(start, length);
			}
			catch (OutOfMemoryException)
			{
				throw ScriptRuntimeException.NotEnoughMemory();
			}
		}

		public static void Append(StringBuilder sb, string s)
		{
			// A long builder grows by blocks, so a short text can be the one that does not fit.
			if (s == null || (s.Length < Long && sb.Length < Long))
				sb.Append(s);
			else
				AppendLong(sb, s);
		}

		static void AppendLong(StringBuilder sb, string s)
		{
			CheckLength(sb.Length + (long)s.Length);

			try
			{
				sb.Append(s);
			}
			catch (OutOfMemoryException)
			{
				throw ScriptRuntimeException.NotEnoughMemory();
			}
		}

		// A text longer than a string can be: ToString would fail, and at 2^31 characters StringBuilder does.
		public static void CheckLength(long length)
		{
			if (length > StringModule.MaxStringLength)
				throw ScriptRuntimeException.NotEnoughMemory();
		}

		/// <summary>
		/// An empty builder, for the text of one call: the script's own when that is free. One that an error keeps from
		/// <see cref="Release"/> is lost, and the next call makes another.
		/// </summary>
		public static StringBuilder Rent(Script script)
		{
			StringBuilder sb = script.FreeBuilder ?? new StringBuilder(128);
			script.FreeBuilder = null;
			return sb;
		}

		/// <summary>
		/// The text of a builder from <see cref="Rent"/>, which goes back to the script unless it has become large.
		/// </summary>
		public static string Release(Script script, StringBuilder sb)
		{
			string text = sb.Length == 1 ? OneCharacter(sb[0]) : ToString(sb);

			if (sb.Capacity <= 2048)
			{
				sb.Length = 0;
				script.FreeBuilder = sb;
			}

			return text;
		}

		public static string ToString(StringBuilder sb)
		{
			try
			{
				return sb.ToString();
			}
			catch (OutOfMemoryException)
			{
				throw ScriptRuntimeException.NotEnoughMemory();
			}
		}
	}
}
