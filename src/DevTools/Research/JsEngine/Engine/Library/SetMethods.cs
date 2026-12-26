using System;

namespace JsEngine
{
	// union and the other methods that take a second set, and Map.groupBy.
	sealed partial class Runtime
	{
		void SetupSetMethods(JsObject proto)
		{
			Method(proto, "union", 1, (r, at, n, to) => r.Combine(at, n, to, "union", 0));
			Method(proto, "symmetricDifference", 1, (r, at, n, to) => r.Combine(at, n, to, "symmetricDifference", 0));
			Method(proto, "intersection", 1, (r, at, n, to) => r.Combine(at, n, to, "intersection", 0));
			Method(proto, "difference", 1, (r, at, n, to) => r.Combine(at, n, to, "difference", 0));
			Method(proto, "isSubsetOf", 1, (r, at, n, to) => r.Combine(at, n, to, "isSubsetOf", -1));
			Method(proto, "isSupersetOf", 1, (r, at, n, to) => r.Combine(at, n, to, "isSupersetOf", 1));
			Method(proto, "isDisjointFrom", 1, (r, at, n, to) => r.Combine(at, n, to, "isDisjointFrom", 0));
		}

		// Everything with a size, has and keys is a second set. Which of the two is walked is in the standard, because a script sees it: that one with fewer items,
		// and the second one where all of it is needed. small: -1 when this must not be the larger one, 1 when it must not be the smaller one.
		bool Combine(int at, int count, int to, string method, int small)
		{
			Table t;
			int c, step = 1;
			double size;

			// The result, has, the walk over the second one, and a call.
			if ((t = ThisTable(at, true, method)) == null || !Reserve(7, out c))
				return false;

			Value other = Argument(at, count, 0);

			if (!other.HasProperties)
				return FailType("Set.prototype." + method + " argument must be an object");

			if (!Get(ref other, NameOf("size", true), c + 4) || !ToNumber(ref Stack[c + 4], out size))
				return false;

			if (double.IsNaN(size))
				return FailType("The .size property is NaN");

			if (Math.Truncate(size) < 0)
				return Fail("RangeError", "'" + NumberText(size) + "' is an invalid size");

			if (!Get(ref other, m_NameHas, c + 1) || !Stack[c + 1].IsFunction && !FailType("string \"has\" is not a function"))
				return false;

			if (!Get(ref other, NameOf("keys", true), c + 2) || !Stack[c + 2].IsFunction && !FailType("string \"keys\" is not a function"))
				return false;

			var has = (JsFunction)Stack[c + 1].Object;
			size = Math.Truncate(size);

			if (small < 0 && t.Count > size || small > 0 && t.Count < size)
				return Return(to, false);

			bool asks = small < 0 || small == 0 && method != "union" && method != "symmetricDifference" && t.Count <= size, isTest = small != 0 || method == "isDisjointFrom";

			if (asks)
				ForgetIterator(c + 2);
			else
			{
				if (!CallWith((JsFunction)Stack[c + 2].Object, other, 0, default(Value), c + 2))
					return false;

				if (!Stack[c + 2].HasProperties)
					return FailType("Result of the keys method is not an object");

				if (!ReadNext(c + 2))
					return false;
			}

			Table made = null;
			Value none = default(Value);

			if (!isTest)
			{
				Charge(PlainObject.Bytes + Table.Bytes);
				made = new Table(false);
				Stack[c] = Value.Of(new PlainObject(RootOf(m_SetProto)) { Data = made });

				for (int k = 0; k < t.End && method != "intersection"; k++)
					if (!t.Keys[k].IsHole && (!made.Set(this, ref t.Keys[k], ref none) || !Work(1)))
						return false;
			}

			// What has() does to this set changes nothing for difference, which asks about what was there.
			Table walked = method == "difference" ? made : t;
			var place = new TablePlace(walked);

			while (asks ? place.Next() : (step = StepIterator(c + 2, c + 4)) > 0)
			{
				bool found;
				Value key = asks ? walked.Keys[place.At] : Stack[c + 4];

				if (!Work(1))
					return false;

				if (asks)
				{
					if (!CallWith(has, other, 1, key, c + 4))
						return false;

					found = Stack[c + 4].Truthy;
				}
				else
					found = t.Find(this, ref key) >= 0;

				if (isTest)
				{
					if (found == (small == 0))
						return CloseIterator(c + 2, false) && Return(to, false);

					continue;
				}

				bool adds = method == "union" || method == "intersection" && found || method == "symmetricDifference" && !found;

				if (adds && !made.Set(this, ref key, ref none))
					return false;

				if (!adds && method != "intersection" && (found || !asks))
					made.Remove(this, ref key);
			}

			return step >= 0 && Return(to, isTest ? Value.Of(true) : Stack[c]);
		}

		void SetupGroupBy(JsFunction map)
		{
			Method(map, "groupBy", 2, (r, at, n, to) =>
			{
				JsFunction f;
				int c, step;

				if (r.Argument(at, n, 0).IsNullish)
					return r.FailType("Map.groupBy called on null or undefined");

				if ((f = r.FunctionArgument(at, n, 1)) == null || !r.Reserve(8, out c))
					return false;

				r.Charge(PlainObject.Bytes + Table.Bytes);
				var made = new Table(true);
				r.Stack[c] = Value.Of(new PlainObject(r.RootOf(r.m_MapProto)) { Data = made });
				r.Stack[c + 1] = r.Argument(at, n, 0);

				if (!r.OpenIterator(c + 1))
					return false;

				double count = 0;

				// The item is in c + 3, the call behind it.
				while ((step = r.StepIterator(c + 1, c + 3)) > 0)
				{
					if (!r.CallWithCount(f, c + 3, count++) || !r.Work(4))
						return r.CloseIterator(c + 1, true);

					Value key = r.Stack[c + 4], list;
					int place = made.Find(r, ref key);

					if (place < 0)
					{
						r.Charge(JsArray.Bytes);
						list = Value.Of(r.MakeArray(JsObject.None, 0));

						if (!made.Set(r, ref key, ref list))
							return false;
					}
					else
						list = made.Values[place];

					var items = (JsArray)list.Object;

					if (!r.SetItem(items, items.Length, ref r.Stack[c + 3]))
						return false;
				}

				return step == 0 && r.Return(to, r.Stack[c]);
			});
		}
	}
}
