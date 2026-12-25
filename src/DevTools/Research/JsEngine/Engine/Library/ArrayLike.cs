using System;
using System.Collections.Generic;

namespace JsEngine
{
	// The methods of arrays for `this` that is no plain array: something that is only like one, an array with elements that are fixed or have getters, or one
	// whose prototype has elements. Step by step as the standard says, since a script can see each. Stack[at] is an object here.
	sealed partial class Runtime
	{
		const double MaxLength = 9007199254740991;

		// An array whose items are Items and nothing else.
		bool IsPlainArray(int at)
		{
			if (!Stack[at].IsArray)
				return false;

			var o = (JsArray)Stack[at].Object;
			return o.Odd == null && !o.IsClosed && o.Data == null && !HasProtoItems(o);
		}

		bool ThisObject(int at)
		{
			JsObject o;

			if (Stack[at].HasProperties)
				return true;

			return Stack[at].IsNullish ? FailType("Array.prototype method called on null or undefined") : ToObject(Stack[at], out o) && Return(at, o);
		}

		bool HasAt(int at, double k, int c, out bool there)
		{
			Value key = Value.Of(k), self = Stack[at];
			there = false;

			if (!Work(2) || !HasElement(ref key, ref self, c))
				return false;

			there = Stack[c].IsTrue;
			return true;
		}

		bool GetAt(int at, double k, int c)
		{
			Value key = Value.Of(k), self = Stack[at];
			return ReadElement(ref self, ref key, c);
		}

		bool PutAt(int at, double k, Value v) { return PutKey(Stack[at], Value.Of(k), v); }

		bool DeleteAt(int at, double k, int c)
		{
			Value key = Value.Of(k), self = Stack[at];
			return Work(2) && DeleteElement(ref self, ref key, c);
		}

		bool PutLength(int at, double length)
		{
			Value self = Stack[at], v = Value.Of(length);

			// Also when it stays what it is.
			if (self.IsArray && ((JsArray)self.Object).Odd != null && ((JsArray)self.Object).Odd.LengthIsFixed)
				return FailType("Cannot assign to read only property 'length' of object '[object Array]'");

			return Put(ref self, NameLength, ref v);
		}

		// The item or the hole at one place goes to another.
		bool MoveAt(int at, double from, double to, int c)
		{
			bool there;
			return HasAt(at, from, c, out there) && (there ? GetAt(at, from, c) && PutAt(at, to, Stack[c]) : DeleteAt(at, to, c));
		}

		// As PlaceArgument, for a length that can be larger than an int.
		bool PlaceIn(int at, int count, int k, double missing, double length, out double place)
		{
			place = missing;

			if (k >= count || Stack[at + 1 + k].IsUndefined)
				return true;

			if (!WholeArgument(at, count, k, out place))
				return false;

			place = place < 0 ? Math.Max(0, place + length) : Math.Min(place, length);
			return true;
		}

		static bool LikePush(Runtime r, int at, int n, int to)
		{
			double length;

			if (!r.LengthOf(at, out length))
				return false;

			if (length + n > MaxLength)
				return r.FailType("Pushing " + n + " elements on an array-like of length " + r.NumberText(length) + " is disallowed by ECMA-262");

			for (int k = 0; k < n; k++)
				if (!r.PutAt(at, length + k, r.Stack[at + 1 + k]))
					return false;

			return r.PutLength(at, length + n) && r.Return(to, length + n);
		}

		static bool LikePop(Runtime r, int at, int n, int to)
		{
			double length;
			int c;

			if (!r.LengthOf(at, out length) || !r.Reserve(2, out c))
				return false;

			if (length > 0 && (!r.GetAt(at, --length, c) || !r.DeleteAt(at, length, c + 1)))
				return false;

			return r.PutLength(at, length) && r.Return(to, r.Stack[c]);
		}

		static bool LikeShift(Runtime r, int at, int n, int to)
		{
			double length;
			int c;

			if (!r.LengthOf(at, out length) || !r.Reserve(2, out c) || length > 0 && !r.GetAt(at, 0, c))
				return false;

			if (length > 0 && r.IsSparse(at))
				return r.MoveSparse(at, 0, 1, 0) && r.PutLength(at, length - 1) && r.Return(to, r.Stack[c]);

			for (double k = 1; k < length; k++)
				if (!r.MoveAt(at, k, k - 1, c + 1))
					return false;

			return (length == 0 || r.DeleteAt(at, --length, c + 1)) && r.PutLength(at, length) && r.Return(to, r.Stack[c]);
		}

		static bool LikeUnshift(Runtime r, int at, int n, int to)
		{
			double length;
			int c;

			if (!r.LengthOf(at, out length) || !r.Reserve(1, out c))
				return false;

			if (n > 0 && length + n > MaxLength)
				return r.FailType("Invalid array length");

			bool isSparse = n > 0 && r.IsSparse(at);

			if (isSparse && !r.MoveSparse(at, 0, 0, n))
				return false;

			for (double k = length; k > 0 && n > 0 && !isSparse; k--)
				if (!r.MoveAt(at, k - 1, k - 1 + n, c))
					return false;

			for (int k = 0; k < n; k++)
				if (!r.PutAt(at, k, r.Stack[at + 1 + k]))
					return false;

			return r.PutLength(at, length + n) && r.Return(to, length + n);
		}

		static bool LikeReverse(Runtime r, int at, int n, int to)
		{
			double length;
			int c;

			if (!r.LengthOf(at, out length) || !r.Reserve(3, out c))
				return false;

			if (r.IsSparse(at))
			{
				var places = new Rows<double>();
				JsArray items;

				if (!r.TakeItems(at, places, out items))
					return false;

				var other = new double[places.Count];

				for (int k = 0; k < other.Length; k++)
					other[k] = length - 1 - places.Items[k];

				return r.PlaceItems(at, places, items, other) && r.Return(to, r.Stack[at]);
			}

			for (double low = 0; low < Math.Floor(length / 2); low++)
			{
				double high = length - 1 - low;
				bool hasLow, hasHigh;

				if (!r.HasAt(at, low, c + 2, out hasLow) || hasLow && !r.GetAt(at, low, c) || !r.HasAt(at, high, c + 2, out hasHigh) || hasHigh && !r.GetAt(at, high, c + 1))
					return false;

				if (hasHigh ? !r.PutAt(at, low, r.Stack[c + 1]) : hasLow && !r.DeleteAt(at, low, c + 2))
					return false;

				if (hasLow ? !r.PutAt(at, high, r.Stack[c]) : hasHigh && !r.DeleteAt(at, high, c + 2))
					return false;
			}

			return r.Return(to, r.Stack[at]);
		}

		static bool LikeFill(Runtime r, int at, int n, int to)
		{
			double length, from, end;

			if (!r.LengthOf(at, out length) || !r.PlaceIn(at, n, 1, 0, length, out from) || !r.PlaceIn(at, n, 2, length, length, out end))
				return false;

			for (; from < end; from++)
				if (!r.Work(2) || !r.PutAt(at, from, r.Argument(at, n, 0)))
					return false;

			return r.Return(to, r.Stack[at]);
		}

		static bool LikeCopyWithin(Runtime r, int at, int n, int to)
		{
			double length, target, from, end;
			int c;

			if (!r.LengthOf(at, out length) || !r.PlaceIn(at, n, 0, 0, length, out target) || !r.PlaceIn(at, n, 1, 0, length, out from) || !r.PlaceIn(at, n, 2, length, length, out end)
				|| !r.Reserve(1, out c))
				return false;

			double count = Math.Min(end - from, length - target);
			bool back = from < target && target < from + count;

			for (double i = 0; i < count; i++)
			{
				double k = back ? count - 1 - i : i;

				if (!r.MoveAt(at, from + k, target + k, c))
					return false;
			}

			return r.Return(to, r.Stack[at]);
		}

		static bool LikeSplice(Runtime r, int at, int n, int to)
		{
			double length, from, count = 0;
			int c, added = Math.Max(0, n - 2);

			if (!r.LengthOf(at, out length) || !r.PlaceIn(at, n, 0, 0, length, out from) || n > 1 && !r.WholeArgument(at, n, 1, out count) || !r.Reserve(3, out c))
				return false;

			count = n == 0 ? 0 : n == 1 ? length - from : Math.Max(0, Math.Min(count, length - from));

			if (length + added - count > MaxLength)
				return r.FailType("Invalid array length");

			return r.OpenSpecies(at, count, c + 1) && r.SpliceFrom(at, from, count, added, length, c, to);
		}

		// The rest of splice, after its species: with a register for what is taken out, the one of the species, and a free one.
		bool SpliceFrom(int at, double from, double count, int added, double length, int c, int to)
		{
			JsArray gone = MakeArray(JsObject.None, 0);
			Stack[c].SetObject(Tag.Array, gone);

			if (!LikePart(at, from, count, gone, c + 2) || !FillSpecies(c + 1, gone, true, c + 1))
				return false;

			if (added != count && IsSparse(at))
			{
				if (!MoveSparse(at, from, count, added))
					return false;
			}
			else if (added < count)
			{
				for (double k = from; k < length - count; k++)
					if (!MoveAt(at, k + count, k + added, c + 2))
						return false;

				for (double k = length; k > length - count + added; k--)
					if (!DeleteAt(at, k - 1, c + 2))
						return false;
			}
			else if (added > count)
				for (double k = length - count; k > from; k--)
					if (!MoveAt(at, k + count - 1, k + added - 1, c + 2))
						return false;

			for (int k = 0; k < added; k++)
				if (!PutAt(at, from + k, Stack[at + 3 + k]))
					return false;

			return PutLength(at, length - count + added) && Return(to, Stack[c + 1]);
		}

		// count items from a place on, with their holes, at the end of an array.
		bool LikePart(int at, double from, double count, JsArray to, int c)
		{
			int start = to.Length;
			Value length = Value.Of(start + count);

			for (double k = NextPlace(at, from) - from; k < count; k = NextPlace(at, from + k + 1) - from)
			{
				bool there;

				if (!HasAt(at, from + k, c, out there) || there && (!GetAt(at, from + k, c) || !PutItem(to, start + k, ref Stack[c])))
					return false;
			}

			return to.Size == start + count || SetLength(to, ref length);
		}

		static bool LikeSort(Runtime r, int at, int n, int to)
		{
			int c;

			if (!r.Compares(at, n))
				return false;

			if (!r.Reserve(3, out c))
				return false;

			r.Stack[c].Set(ref r.Stack[at]);
			r.Stack[c + 1] = r.Argument(at, n, 0);

			Rows<double> places = r.IsSparse(at) ? new Rows<double>() : null;
			JsArray items = null;

			if (places != null ? !r.TakeItems(at, places, out items) || !r.Return(c, items) : !r.Snapshot(c, true))
				return false;

			if (!r.Sort(c, 1))
				return false;

			var sorted = (JsArray)r.Stack[c].Object;

			if (places != null)
				for (int k = 0; k < places.Count; k++)
					if (places.Items[k] >= sorted.Length && !r.DeleteAt(at, places.Items[k], c + 2))
						return false;

			for (int k = 0; k < sorted.Length; k++)
				if (!r.Work(2) || !(sorted.Items[k].IsHole ? r.DeleteAt(at, k, c + 2) : r.PutAt(at, k, sorted.Items[k])))
					return false;

			return r.Return(to, r.Stack[at]);
		}

		static bool LikeAt(Runtime r, int at, int n, int to)
		{
			double length, k;

			if (!r.LengthOf(at, out length) || !r.WholeArgument(at, n, 0, out k))
				return false;

			k = k < 0 ? k + length : k;
			return k < 0 || k >= length ? r.Return(to, Value.Undefined) : r.GetAt(at, k, to);
		}

		static bool LikeSlice(Runtime r, int at, int n, int to)
		{
			double length, from, end;
			int c;
			JsArray result = r.MakeArray(JsObject.None, 0);

			if (!r.LengthOf(at, out length) || !r.PlaceIn(at, n, 0, 0, length, out from) || !r.PlaceIn(at, n, 1, length, length, out end) || !r.Reserve(3, out c))
				return false;

			r.Stack[c].SetObject(Tag.Array, result);
			double count = Math.Max(0, end - from);
			return r.OpenSpecies(at, count, c + 1) && r.LikePart(at, from, count, result, c + 2) && r.FillSpecies(c + 1, result, true, to);
		}

		// indexOf, includes, and lastIndexOf, which goes back.
		bool LikeLook(int at, int n, int to, bool includes, bool back)
		{
			double length, k;
			int c;

			if (!LengthOf(at, out length) || !Reserve(1, out c))
				return false;

			if (length == 0)
				return Return(to, includes ? Value.Of(false) : Value.Of(-1.0));

			if (back)
			{
				k = length - 1;

				if (n > 1 && !WholeArgument(at, n, 1, out k))
					return false;

				k = k < 0 ? k + length : Math.Min(k, length - 1);
			}
			else if (!PlaceIn(at, n, 1, 0, length, out k))
				return false;

			for (; back ? k >= 0 : k < length; k += back ? -1 : 1)
			{
				if (length > MostGap && !(includes && Argument(at, n, 0).IsUndefined))
				{
					k = NextPlace(at, k, back);

					if (back ? k < 0 : k >= length)
						break;
				}

				bool there = includes;

				if (!includes && !HasAt(at, k, c, out there) || there && (!GetAt(at, k, c) || !Work(1)))
					return false;

				Value wanted = Argument(at, n, 0);

				if (there && (AreSame(ref Stack[c], ref wanted) || includes && wanted.IsNumber && double.IsNaN(wanted.Number) && Stack[c].IsNumber && double.IsNaN(Stack[c].Number)))
					return Return(to, includes ? Value.Of(true) : Value.Of(k + 0.0)); // not -0
			}

			return Return(to, includes ? Value.Of(false) : Value.Of(-1.0));
		}

		// ---- the array that a method makes ----

		object m_ArraySpecies; // the getter in the library
		Shape m_SpeciesShape; // the shape of Array for which the slot is right
		int m_ArraySpeciesSlot;

		bool HasPlainSpecies()
		{
			if (m_Array.Shape != m_SpeciesShape)
			{
				m_SpeciesShape = m_Array.Shape;
				m_ArraySpeciesSlot = m_SpeciesShape.Find(SymbolSpecies);
			}

			return m_ArraySpeciesSlot >= 0 && m_Array.Slot(m_ArraySpeciesSlot).Object == m_ArraySpecies;
		}

		// Stack[made] = what `this` makes of itself, new Class(length) of its class if it is an array of a subclass, or undefined for a plain array.
		bool OpenSpecies(int at, double length, int made)
		{
			Stack[made].SetEmpty(Tag.Undefined);

			Value self = Stack[at];
			bool isList, isLong = length > uint.MaxValue; // too long only for a plain array

			if (!IsList(self, out isList))
				return false;

			if (!isList)
				return !isLong || Fail("RangeError", "Invalid array length");

			if (!Get(ref self, NameConstructor, made))
				return false;

			if (Stack[made].HasProperties && (Stack[made].Object != m_Array || !HasPlainSpecies()))
			{
				Value own = Stack[made];

				if (!Get(ref own, SymbolSpecies, made))
					return false;

				if (Stack[made].Is(Tag.Null))
					Stack[made].SetEmpty(Tag.Undefined);
			}

			if (Stack[made].IsUndefined || Stack[made].Object == m_Array)
			{
				Stack[made].SetEmpty(Tag.Undefined);
				return !isLong || Fail("RangeError", "Invalid array length");
			}

			if (!Stack[made].IsFunction || !((JsFunction)Stack[made].Object).IsConstructor)
				return FailType("object.constructor[Symbol.species] is not a constructor");

			return MakeWith((JsFunction)Stack[made].Object, length, made);
		}

		// The same for Array.of and Array.from: with their `this`, if it is a constructor.
		bool OpenOf(Value constructor, double length, int made)
		{
			Stack[made].SetEmpty(Tag.Undefined);
			return constructor.Object == m_Array || !constructor.IsFunction || !((JsFunction)constructor.Object).IsConstructor || MakeWith((JsFunction)constructor.Object, length, made);
		}

		// A new item of a result, whose value is in a register: in the plain array, or in what OpenSpecies made.
		bool PutResult(int made, JsArray items, double k, int from)
		{
			return Stack[made].IsUndefined ? SetItem(items, items.Length, ref Stack[from]) : CreateProperty(ObjectOf(ref Stack[made]), Value.Of(k), Stack[from]);
		}

		// Stack[to] = new f(length), without the argument if that is negative.
		bool MakeWith(JsFunction f, double length, int to)
		{
			int c, before;

			if (!Hold(2, out c, out before))
				return false;

			Stack[c + 1].SetNumber(length);

			if (!Construct(f, c, length < 0 ? 0 : 1, c))
				return false;

			m_NativeTop = before;
			return Return(to, Stack[c]);
		}

		// Stack[to] = the items in what OpenSpecies made.
		bool FillSpecies(int made, JsArray result, bool setsLength, int to)
		{
			if (Stack[made].IsUndefined)
				return Return(to, result);

			JsObject o = ObjectOf(ref Stack[made]);

			for (int k = 0; k < result.Length; k++)
				if (!Work(2) || !result.Items[k].IsHole && !CreateProperty(o, Value.Of((double)k), result.Items[k]))
					return false;

			return (!setsLength || PutLength(made, result.Length)) && Return(to, Stack[made]);
		}
	}
}
