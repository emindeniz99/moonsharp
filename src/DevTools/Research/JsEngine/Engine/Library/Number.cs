using System;

namespace JsEngine
{
	sealed partial class Runtime
	{
		void SetupNumber()
		{
			JsObject number = PropertiesOf(Constructor("Number", 1, NumberProto, (r, at, n, to) =>
			{
				double d = 0;

				if (r.NewTarget != null)
					return r.FailType("new Number is not there yet");

				return (n == 0 || r.ToNumber(ref r.Stack[at + 1], out d)) && r.Return(to, Value.Of(d));
			}));
			Method(number, "isNaN", 1, (r, at, n, to) => r.Return(to, Value.Of(n > 0 && r.Stack[at + 1].IsNumber && double.IsNaN(r.Stack[at + 1].Number))));

			Method(NumberProto, "valueOf", 0, (r, at, n, to) =>
			{
				Value v = Unbox(r.Stack[at]);
				return v.IsNumber ? r.Return(to, v) : r.FailType("Number.prototype.valueOf requires that 'this' be a Number");
			});
			Method(NumberProto, "toString", 0, (r, at, n, to) => r.Stack[at].IsNumber && (n == 0 || r.Stack[at + 1].IsUndefined) ? r.Return(to, Value.Of(r.NumberText(r.Stack[at].Number)))
				: r.FailType("Number.prototype.toString of something else, or with a radix, is not there yet"));
		}
	}
}
