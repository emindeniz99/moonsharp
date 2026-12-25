using System;

namespace JsEngine
{
	// The functions of Math that Op.Math does without a call, those with one argument first.
	enum MathKind : byte { Floor, Ceil, Round, Trunc, Abs, Sign, Sqrt, Fround, Sin, Cos, Exp, Log, Atan2, Pow, Max, Min, Imul }

	// The functions of the module DeterministicMath: 0 is Sin, and so on to Pow and further.
	delegate double SameMathFunction(int which, double x, double y);

	// Math.floor(x) in a script is an instruction, and after it the call that it stands for. The instruction goes past the call if Math and its floor are those of the
	// library and x is a number. To know that costs three comparisons.
	sealed partial class Runtime
	{
		static readonly string[] s_KnownMath = { "floor", "ceil", "round", "trunc", "abs", "sign", "sqrt", "fround", "sin", "cos", "exp", "log", "atan2", "pow", "max", "min", "imul" };
		readonly JsFunction[] m_KnownMath = new JsFunction[s_KnownMath.Length];
		readonly int[] m_KnownMathPlaces = new int[s_KnownMath.Length];
		JsFunction m_Push, m_CharCodeAt; // for Op.KnownCall
		SameMathFunction m_SameMath; // null: the platform's own
		PlainObject m_Math;
		Shape m_MathShape, m_MathGlobals; // of Math and of the global object when they were looked at
		int m_MathPlace;
		bool m_IsMathHidden; // a script has a let, const or class of this name

		public static int KnownMath(string name, int arguments)
		{
			int k = Array.IndexOf(s_KnownMath, name);
			return k >= 0 && arguments == (k < (int)MathKind.Atan2 ? 1 : 2) ? k : -1;
		}

		void NoteMath(PlainObject math)
		{
			m_Math = math;

			for (int k = 0; k < m_KnownMath.Length; k++)
				m_KnownMath[k] = (JsFunction)math.Slot(math.Shape.Find(NameOf(s_KnownMath[k], true))).Object;
		}

		// For the module, when its functions are in Math.
		internal void UseMath(PlainObject math, SameMathFunction same)
		{
			m_SameMath = same;
			NoteMath(math);
		}

		bool IsMath(int kind)
		{
			return (Global.Shape == m_MathGlobals && m_Math.Shape == m_MathShape || LookAtMath())
				&& Global.At(m_MathPlace).Object == m_Math && m_Math.At(m_KnownMathPlaces[kind]).Object == m_KnownMath[kind];
		}

		// After a name was added somewhere. False: something is not where it was.
		bool LookAtMath()
		{
			m_MathGlobals = m_MathShape = null;

			if (m_IsMathHidden)
				return false;

			m_MathPlace = Global.Shape.Find(NameOf("Math", true));

			if (m_MathPlace < 0)
				return false;

			for (int k = 0; k < m_KnownMathPlaces.Length; k++)
				if ((m_KnownMathPlaces[k] = m_Math.Shape.Find(NameOf(s_KnownMath[k], true))) < 0)
					return false;

			m_MathGlobals = Global.Shape;
			m_MathShape = m_Math.Shape;
			return true;
		}

		double KnownMath(MathKind kind, double x)
		{
			switch (kind)
			{
				case MathKind.Floor: return Math.Floor(x);
				case MathKind.Ceil: return Math.Ceiling(x);
				case MathKind.Round: return Round(x);
				case MathKind.Trunc: return x < 0 ? Math.Ceiling(x) : Math.Floor(x);
				case MathKind.Abs: return Math.Abs(x);
				case MathKind.Sign: return x > 0 ? 1 : x < 0 ? -1 : x;
				case MathKind.Sqrt: return Math.Sqrt(x);
				case MathKind.Sin: return m_SameMath == null ? Math.Sin(x) : m_SameMath(0, x, 0);
				case MathKind.Cos: return m_SameMath == null ? Math.Cos(x) : m_SameMath(1, x, 0);
				case MathKind.Exp: return m_SameMath == null ? Math.Exp(x) : m_SameMath(2, x, 0);
				case MathKind.Log: return m_SameMath == null ? Math.Log(x) : m_SameMath(3, x, 0);
				default: return (float)x;
			}
		}

		double KnownMath(MathKind kind, double x, double y)
		{
			switch (kind)
			{
				// NaN stays; -0 is less than 0.
				case MathKind.Max: return x > y ? x : y > x ? y : x == y ? x != 0 || !double.IsNegative(x) ? x : y : double.NaN;
				case MathKind.Min: return x < y ? x : y < x ? y : x == y ? x != 0 || double.IsNegative(x) ? x : y : double.NaN;
				case MathKind.Imul: return unchecked(ToInt32(x) * ToInt32(y));
				case MathKind.Atan2: return m_SameMath == null ? Math.Atan2(x, y) : m_SameMath(4, x, y);
				default: return Power(x, y);
			}
		}
	}
}
