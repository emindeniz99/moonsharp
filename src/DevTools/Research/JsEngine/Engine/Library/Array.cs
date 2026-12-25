using System;
using System.Collections.Generic;

namespace JsEngine
{
	sealed partial class Runtime
	{
		void SetupArray()
		{
			JsFunction array = Constructor("Array", 1, ArrayProto, (r, at, n, to) => n == 0 ? r.Return(to, Value.Of(r.MakeArray(new Value[0], 0))) : r.FailType("Array with arguments is not there yet"));
			Method(PropertiesOf(array), "isArray", 1, (r, at, n, to) => r.Return(to, Value.Of(n > 0 && r.Stack[at + 1].IsArray)));
			Method(ArrayProto, "push", 1, (r, at, n, to) =>
			{
				JsArray o;

				if (!r.ThisArray(at, out o))
					return false;

				for (int k = 1; k <= n; k++)
					if (!r.SetItem(o, o.Length, ref r.Stack[at + k]))
						return false;

				r.Stack[to].SetNumber(o.Length);
				return true;
			});
			Method(ArrayProto, "pop", 0, (r, at, n, to) =>
			{
				JsArray o;

				if (!r.ThisArray(at, out o))
					return false;

				r.Stack[to].Set(ref r.Item(o, o.Length - 1 < 0 ? 0 : o.Length - 1));

				if (o.Length > 0)
					o.Items[--o.Length].SetEmpty(Tag.Undefined);

				return true;
			});
			Method(ArrayProto, "slice", 2, (r, at, n, to) =>
			{
				JsArray o;
				int from, end;

				if (!r.ThisArray(at, out o) || !r.PlaceArgument(at, n, 0, 0, o.Length, true, out from) || !r.PlaceArgument(at, n, 1, o.Length, o.Length, true, out end))
					return false;

				int count = Math.Max(0, Math.Min(end, o.Length) - from);

				if (!r.Room(JsArray.Bytes + 16L * count) || !r.Work(count >> 3))
					return false;

				var items = new Value[count];
				Array.Copy(o.Items, from, items, 0, count);
				return r.Return(to, Value.Of(r.MakeArray(items, count)));
			});
			Method(ArrayProto, "indexOf", 1, (r, at, n, to) =>
			{
				JsArray o;

				if (!r.ThisArray(at, out o))
					return false;

				int found = -1;
				Value wanted = n > 0 ? r.Stack[at + 1] : Value.Undefined;

				for (int k = 0; k < o.Length && found < 0; k++)
					if (!o.Items[k].IsHole && Value.StrictEquals(ref o.Items[k], ref wanted))
						found = k;

				r.Stack[to].SetNumber(found);
				return r.Work((found < 0 ? o.Length : found) >> 2);
			});
			Method(ArrayProto, "forEach", 1, (r, at, n, to) => r.Each(at, n, to, false));
			Method(ArrayProto, "map", 1, (r, at, n, to) => r.Each(at, n, to, true));
			Method(ArrayProto, "join", 1, Join);
			Method(ArrayProto, "toString", 0, (r, at, n, to) => Join(r, at, 0, to));
		}

		bool Each(int at, int count, int to, bool collects)
		{
			JsArray o, result = null;
			JsFunction f;

			if (!ThisArray(at, out o) || !FunctionArgument(at, count, 0, out f))
				return false;

			int length = o.Length, call;
			Value self = count > 1 ? Stack[at + 2] : Value.Undefined;

			if (collects)
			{
				if (!Room(JsArray.Bytes + 16L * length))
					return false;

				result = MakeArray(new Value[length], length);

				for (int k = 0; k < length; k++)
					result.Items[k].SetEmpty(Tag.Hole);
			}

			// The result stands in a register too, where the meter of the memory sees it.
			if (!Reserve(5, out call))
				return false;

			Stack[call++] = collects ? Value.Of(result) : Value.Undefined;

			for (int k = 0; k < length; k++)
			{
				if (k >= o.Length || o.Items[k].IsHole)
					continue;

				Stack[call].Set(ref self);
				Stack[call + 1].Set(ref o.Items[k]);
				Stack[call + 2].SetNumber(k);
				Stack[call + 3].Set(ref Stack[at]);

				if (!Call(f, call, 3, call) || !Work(1))
					return false;

				if (collects)
					result.Items[k].Set(ref Stack[call]);
			}

			return Return(to, collects ? Value.Of(result) : Value.Undefined);
		}

		static bool Join(Runtime r, int at, int count, int to)
		{
			JsArray o;
			string separator = ",", text;

			if (!r.ThisArray(at, out o) || count > 0 && !r.Stack[at + 1].IsUndefined && !r.ToText(ref r.Stack[at + 1], out separator))
				return false;

			return r.JoinItems(o, separator, out text) && r.Return(to, Value.Of(text));
		}

		bool JoinItems(JsArray o, string separator, out string text)
		{
			text = "";

			// An array inside itself is empty there.
			if (m_Joining.Contains(o))
				return true;

			if (!Room(24 + 8L * o.Length) || !Work(o.Length))
				return false;

			var parts = new string[o.Length];
			long length = 0;
			m_Joining.Add(o);
			bool ok = true;

			for (int k = 0; k < parts.Length && ok; k++)
			{
				ref Value item = ref Item(o, k);
				parts[k] = "";
				ok = item.IsNullish || ToText(ref item, out parts[k]);

				if (ok)
					length += parts[k].Length + separator.Length;
			}

			m_Joining.Remove(o);

			if (!ok || !RoomForText(length))
				return false;

			text = string.Join(separator, parts);
			return true;
		}
	}
}
