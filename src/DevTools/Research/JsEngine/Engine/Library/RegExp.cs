using System;

namespace JsEngine
{
	sealed partial class Runtime
	{
		void SetupRegExp()
		{
			Method(RegExpProto, "exec", 1, Exec);
		}

		JsObject MakeRegExp(RegExpProgram program)
		{
			Charge(PlainObject.Bytes + 40);
			var o = new PlainObject(RegExpShape, ObjectKind.RegExp) { Data = program };
			o.Make(1);
			o.Slot(0).SetNumber(0);
			return o;
		}

		static bool Exec(Runtime r, int at, int count, int to)
		{
			JsObject o = r.Stack[at].Object as JsObject;
			RegExpProgram program = o != null ? o.Data as RegExpProgram : null;
			string s = "undefined";
			double last = 0;
			int[] places = null;

			if (program == null)
				return r.FailType("RegExp.prototype.exec called on something else");

			if (count > 0 && !r.ToText(ref r.Stack[at + 1], out s) || program.Global && !r.ToNumber(ref o.Slot(0), out last))
				return false;

			int from = last > 0 ? last > s.Length ? s.Length + 1 : (int)last : 0;

			if (from <= s.Length && !program.Match(r, s, from, out places))
				return false;

			if (places == null)
			{
				o.Slot(0).SetNumber(0);
				r.Stack[to].SetEmpty(Tag.Null);
				return true;
			}

			if (program.Global)
				o.Slot(0).SetNumber(places[1]);

			r.Charge(JsArray.Bytes + 80 + 40 * program.Groups);
			var items = new Value[program.Groups];

			for (int k = 0; k < items.Length; k++)
			{
				if (places[2 * k + 1] >= 0)
				{
					r.Charge(2 * (places[2 * k + 1] - places[2 * k]));
					items[k].SetObject(Tag.String, s.Substring(places[2 * k], places[2 * k + 1] - places[2 * k]));
				}
				else
					items[k].SetEmpty(Tag.Undefined);
			}

			var result = new JsArray(r.MatchShape, items, items.Length) { Slots = new Value[3] };
			result.Slot(0).SetNumber(places[0]);
			result.Slot(1).SetObject(Tag.String, s);
			result.Slot(2).SetEmpty(Tag.Undefined);
			r.Stack[to].SetObject(Tag.Array, result);
			return true;
		}
	}
}
