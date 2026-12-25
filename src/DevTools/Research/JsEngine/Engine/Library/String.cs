using System;

namespace JsEngine
{
	sealed partial class Runtime
	{
		void SetupString()
		{
			Constructor("String", 1, StringProto, (r, at, n, to) =>
			{
				string s = "";

				if (r.NewTarget == null && r.Argument(at, n, 0).Is(Tag.Symbol))
					return r.Return(to, Value.Of(r.Stack[at + 1].Object.ToString()));

				return (n == 0 || r.ToText(ref r.Stack[at + 1], out s)) && r.Return(to, Value.Of(s));
			}).Constructs = false;
			Method(StringProto, "toString", 0, (r, at, n, to) => r.Stack[at].IsText ? r.Return(to, r.Stack[at]) : r.FailType("String.prototype.toString was called on something else"));
			Method(StringProto, "valueOf", 0, (r, at, n, to) => r.Stack[at].IsText ? r.Return(to, r.Stack[at]) : r.FailType("String.prototype.valueOf was called on something else"));
			Method(StringProto, "substring", 2, (r, at, n, to) =>
			{
				string s;
				int from, end;

				if (!r.ThisText(at, out s) || !r.PlaceArgument(at, n, 0, 0, s.Length, false, out from) || !r.PlaceArgument(at, n, 1, s.Length, s.Length, false, out end))
					return false;

				if (from > end)
				{
					int k = from;
					from = end;
					end = k;
				}

				r.Charge(24 + 2 * (end - from));
				r.Stack[to].SetObject(Tag.String, end - from == 1 ? r.Character(s[from]) : s.Substring(from, end - from));
				return true;
			});
			Method(StringProto, "toUpperCase", 0, (r, at, n, to) =>
			{
				string s;
				return r.ThisText(at, out s) && r.RoomForText(s.Length) && r.Work(s.Length >> 4) && r.Return(to, Value.Of(s.ToUpperInvariant()));
			});
		}
	}
}
