#if !JSENGINE_NO_REGEXP // a tick of a Unity game: LeftOut.cs
using JavaScriptRegExp;

namespace JsEngine
{
	// RegExp.$1 .. $9, input, lastMatch, lastParen, leftContext and rightContext: what the last match of any expression found. Old scripts read them and each browser has
	// them; they are a proposal of stage 3 (legacy-regexp). Only which match it was is kept; whoever asks has it done again.
	sealed partial class Runtime
	{
		RegExpProgram m_LastProgram; // null until one matches
		string m_LastText;
		int m_LastFrom;
		Value m_LastInput = Value.Of(""); // RegExp.input, which a script can change
		RegExpMatcher m_Again;

		void SetupRegExpStatics()
		{
			for (int k = 1; k <= 9; k++)
			{
				int group = k;
				RegExpStatic("$" + k, null, m => LastGroup(m, group));
			}

			RegExpStatic("lastMatch", "$&", m => LastGroup(m, 0));
			RegExpStatic("lastParen", "$+", m => m_LastProgram.GroupCount > 1 ? LastGroup(m, m_LastProgram.GroupCount - 1) : "");
			RegExpStatic("leftContext", "$`", m => m_LastText.Substring(0, m.Start(0)));
			RegExpStatic("rightContext", "$'", m => m_LastText.Substring(m.End(0)));

			foreach (string name in new[] { "input", "$_" })
			{
				var get = new JsFunction { Name = "get " + name, Native = (r, at, n, to) => r.ThisIsRegExp(at, name) && r.Return(to, r.m_LastInput) };
				var set = new JsFunction { Name = "set " + name, Length = 1, Native = (r, at, n, to) =>
				{
					string s;

					if (!r.ThisIsRegExp(at, name) || (s = r.TextArgument(at, n, 0)) == null)
						return false;

					r.m_LastInput = Value.Of(s);
					return r.Return(to, Value.Undefined);
				} };
				Value on = Value.Of(m_RegExp), first = Value.Of(get), second = Value.Of(set);
				DefineAccessors(ref on, NameOf(name, true), ref first, ref second, Flags.Configurable);
			}
		}

		string LastGroup(RegExpMatcher m, int group)
		{
			return group < m_LastProgram.GroupCount && m.End(group) >= 0 ? m_LastText.Substring(m.Start(group), m.End(group) - m.Start(group)) : "";
		}

		bool ThisIsRegExp(int at, string name) { return Stack[at].Object == m_RegExp || FailType("RegExp." + name + " was asked of something else than RegExp"); }

		void RegExpStatic(string name, string other, System.Func<RegExpMatcher, string> find)
		{
			Native get = (r, at, n, to) =>
			{
				if (!r.ThisIsRegExp(at, name))
					return false;

				if (r.m_LastProgram == null)
					return r.Return(to, "");

				RegExpMatcher again = r.m_Again = r.m_Again ?? new RegExpMatcher { Host = r };
				again.Steps = r.m_StepTurn = StepTurn;

				if (again.Execute(r.m_LastProgram, r.m_LastText, r.m_LastFrom) != RegExpResult.Match)
					return !r.m_Stopped && r.Return(to, "");

				return r.RoomForText(r.m_LastText.Length) && r.Work(1 + (r.m_LastText.Length >> 4)) && r.Return(to, find(again));
			};

			Getter(m_RegExp, name, get);

			if (other != null)
				Getter(m_RegExp, other, get);
		}
	}
}
#else // left out
namespace JsEngine
{
	sealed partial class Runtime
	{
		readonly string m_LastText = null;
		readonly Value m_LastInput = Value.Undefined;
	}
}
#endif
