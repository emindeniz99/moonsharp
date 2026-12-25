namespace JsEngine
{
	sealed partial class Runtime
	{
		void SetupFunction()
		{
			Constructor("Function", 1, FunctionProto, (r, at, n, to) => r.FailType("a function from a text is not there yet"));
			Method(FunctionProto, "toString", 0, (r, at, n, to) => r.Return(to, Value.Of(r.Stack[at].IsFunction ? SourceOf((JsFunction)r.Stack[at].Object) : "function () { }")));
			Method(FunctionProto, "call", 1, (r, at, n, to) =>
			{
				if (!r.Stack[at].IsFunction)
					return r.FailType(SourceAt(r.m_Frames[r.m_FrameCount - 1].Function.Code, r.m_Pc - 1) + " is not a function");

				var f = (JsFunction)r.Stack[at].Object;

				if (n == 0)
				{
					r.Stack[at].SetEmpty(Tag.Undefined);
					return r.Call(f, at, 0, to);
				}

				return r.Call(f, at + 1, n - 1, to);
			});
		}

		static string SourceOf(JsFunction f)
		{
			FunctionCode code = f.Code;
			return code != null && code.End > 0 ? code.Source.Substring(code.Start, code.End - code.Start) : "function " + f.Name + "() { [native code] }";
		}
	}
}
