using System.Collections.Generic;
using System.Text;

namespace MoonSharp.Benchmarks
{
	/// <summary>
	/// Cases for <c>ab A B rounds sites</c>: one instruction that meets objects of several classes, and
	/// expressions with constant operands. Each source returns function(n); time and allocation are reported
	/// per inner iteration.
	/// </summary>
	static class SiteWorkloads
	{
		public static IEnumerable<TableWorkloads.Case> Cases
		{
			get
			{
				yield return Loop("neg_const_operand", "s = s + i * -3");
				yield return Loop("mod_neg_const", "s = s + i % -3");
				yield return Loop("const_product", "s = s + i * (60 * 60 * 24)");
				yield return Loop("neg_const_compare", "if i ~= -1 then s = s + i end");
				yield return Loop("assign_const_product", "x = 60 * 60");
				yield return Loop("no_constants", "s = s + i * x");

				// One o:get() site over 16 objects of 1 to 4 classes in turn.
				for (int classes = 1; classes <= 4; classes++)
					yield return Objects("method_" + classes + "c_alike", classes, "s = s + o:get()", c => ClassOf(c, 0));

				for (int classes = 2; classes <= 4; classes++)
					yield return Objects("method_" + classes + "c_layouts", classes, "s = s + o:get()", c => ClassOf(c, c));

				// The method is inherited from Base by every class (1c), or by every second one.
				yield return Objects("inherit_1c", 1, "s = s + o:get()", c => Derived(c, false));

				for (int classes = 2; classes <= 4; classes++)
					yield return Objects("inherit_" + classes + "c_override", classes, "s = s + o:get()", c => Derived(c, c % 2 == 1));

				// One o.v site over 16 objects that hold v in 1 to 4 places.
				for (int classes = 1; classes <= 4; classes++)
					yield return Objects("field_" + classes + "_layouts", classes, "s = s + o.v", c => "make[" + (c + 1) + "] = function(v) local o = {} " + Fill("o.f", c) + "o.v = v return o end\n");
			}
		}

		static TableWorkloads.Case Loop(string name, string body)
		{
			return new TableWorkloads.Case { Name = name, Arg = 200000, Source = "return function(n) local s, x = 0, -3 for i = 1, n do " + body + " end return s end" };
		}

		static TableWorkloads.Case Objects(string name, int classes, string body, System.Func<int, string> makeClass)
		{
			var source = new StringBuilder("local make = {}\nlocal Base = {} Base.__index = Base function Base:get() return self.v end\n");

			for (int c = 0; c < classes; c++)
				source.Append("do ").Append(makeClass(c)).Append(" end\n");

			source.Append("local objs = {} for k = 0, 15 do objs[k + 1] = make[k % ").Append(classes).Append(" + 1](k) end\n")
				.Append("return function(n) local s = 0 for i = 1, n do local o = objs[i % 16 + 1] ").Append(body).Append(" end return s end");

			return new TableWorkloads.Case { Name = name, Arg = 100000, Source = source.ToString() };
		}

		// A class whose get follows `before` other methods.
		static string ClassOf(int c, int before)
		{
			return "local C = {} C.__index = C " + Fill("C.m", before) + "function C:get() return self.v end " + Make(c);
		}

		static string Derived(int c, bool overrides)
		{
			return "local C = setmetatable({}, Base) C.__index = C " + (overrides ? "function C:get() return self.v end " : "") + Make(c);
		}

		static string Make(int c)
		{
			return "make[" + (c + 1) + "] = function(v) return setmetatable({ v = v }, C) end";
		}

		static string Fill(string prefix, int count)
		{
			var s = new StringBuilder();

			for (int k = 1; k <= count; k++)
				s.Append(prefix).Append(k).Append(" = 0 ");

			return s.ToString();
		}
	}
}
