namespace JsEngine
{
	/// <summary>The same <c>Math</c> on every device: <c>new EngineOptions { Libraries = { JsDeterministicMath.Library } }</c>.</summary>
	public static class JsDeterministicMath
	{
		/// <summary>
		/// Makes <c>Math.sin</c>, <c>Math.pow</c>, <c>**</c> and the like give the same number on every device, to the last digit. Without it each device's own system answers, and the last digit
		/// can differ between two of them: that matters where several devices compute the same game, or one repeats what another recorded.
		/// </summary>
		public static JsLibrary Library { get { return new JsLibrary(Install); } }

		static void Install(Runtime runtime)
		{
			var math = (PlainObject)runtime.Global.Slot(runtime.Global.Shape.Find(runtime.NameOf("Math", true))).Object;
			string[] names = "sin cos exp log atan2 pow acos acosh asin asinh atan atanh cbrt cosh expm1 log10 log1p log2 sinh tan tanh".Split(' '); // as SameMath.Of counts them

			for (int k = 0; k < names.Length; k++)
			{
				int which = k;
				bool isOfTwo = names[k] == "atan2" || names[k] == "pow";
				runtime.Method(math, names[k], isOfTwo ? 2 : 1, (r, at, n, to) =>
				{
					double x, y = 0;
					return r.NumberArgument(at, n, 0, out x) && (!isOfTwo || r.NumberArgument(at, n, 1, out y)) && r.Return(to, SameMath.Of(which, x, y));
				});
			}

			runtime.SetPower((x, y) => SameMath.Of(5, x, y)); // of **
		}
	}
}
