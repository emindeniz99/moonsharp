namespace JsEngine
{
	sealed partial class Runtime
	{
		void SetupBoolean()
		{
			((PlainObject)BooleanProto).Data = new Boxed { Value = Value.Of(false) }; // it is a Boolean itself
			Constructor("Boolean", 1, BooleanProto, (r, at, n, to) =>
			{
				Value v = Value.Of(r.Argument(at, n, 0).Truthy);

				if (r.NewTarget == null)
					return r.Return(to, v);

				return r.Room(PlainObject.Bytes + 40) && r.Return(to, Value.Of(r.Box(v, r.BooleanProto)));
			});
			Method(BooleanProto, "toString", 0, (r, at, n, to) =>
			{
				Value v = Unbox(r.Stack[at]);
				return v.IsBoolean ? r.Return(to, Value.Of(v.IsTrue ? "true" : "false")) : r.FailType("Boolean.prototype.toString requires that 'this' be a Boolean");
			});
			Method(BooleanProto, "valueOf", 0, (r, at, n, to) =>
			{
				Value v = Unbox(r.Stack[at]);
				return v.IsBoolean ? r.Return(to, v) : r.FailType("Boolean.prototype.valueOf requires that 'this' be a Boolean");
			});
		}
	}
}
