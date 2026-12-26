using System;
using System.Collections.Generic;

namespace JsEngine
{
	// Arrays. The methods that call a function for each item read `this` item by item, because the function can change it. All others work on the items of a plain
	// array, and for everything else there are those in ArrayLike.cs.
	sealed partial class Runtime
	{
		enum Walk { ForEach, Map, FlatMap, Filter, Some, Every, Find, FindIndex, FindLast, FindLastIndex }

		const int MostHoles = 1 << 26, MostNested = 1000;
		JsFunction m_Array;

		void SetupArray()
		{
			var hidden = new PlainObject(NewRoot(null)); // from a with

			foreach (string name in new[] { "at", "copyWithin", "entries", "fill", "find", "findIndex", "findLast", "findLastIndex", "flat", "flatMap", "includes", "keys", "toReversed", "toSorted", "toSpliced", "values" })
				AddProperty(hidden, NameOf(name, true), Flags.All, Value.Of(true));

			Define(ArrayProto, SymbolUnscopables, Flags.Configurable, Value.Of(hidden));

			JsFunction array = m_Array = Constructor("Array", 1, ArrayProto, (r, at, n, to) => r.NewArray(at, n, to));
			Method(PropertiesOf(array), "isArray", 1, (r, at, n, to) =>
			{
				bool yes;
				return r.IsList(r.Argument(at, n, 0), out yes) && r.Return(to, yes);
			});
			Method(array, "of", 0, (r, at, n, to) =>
			{
				JsArray items;
				int made;
				return r.Reserve(1, out made) && r.OpenOf(r.Stack[at], n, made) && r.CopyOf(at + 1, n, out items) && r.FillSpecies(made, items, true, to);
			});
			Method(array, "from", 1, ArrayFrom);
			Scripted(array, "fromAsync", 1, FromAsync);
			Getter(array, SymbolSpecies, "[Symbol.species]", (r, at, n, to) => r.Return(to, r.Stack[at]));
			m_ArraySpecies = array.Slot(array.Shape.Find(SymbolSpecies)).Object;

			Callback("forEach", Walk.ForEach);
			Callback("map", Walk.Map);
			Callback("flatMap", Walk.FlatMap);
			Callback("filter", Walk.Filter);
			Callback("some", Walk.Some);
			Callback("every", Walk.Every);
			Callback("find", Walk.Find);
			Callback("findIndex", Walk.FindIndex);
			Callback("findLast", Walk.FindLast);
			Callback("findLastIndex", Walk.FindLastIndex);
			Method(ArrayProto, "reduce", 1, (r, at, n, to) => r.Reduce(at, n, to, false));
			Method(ArrayProto, "reduceRight", 1, (r, at, n, to) => r.Reduce(at, n, to, true));

			Method("push", 1, LikePush, (r, at, n, to) =>
			{
				var o = (JsArray)r.Stack[at].Object;

				for (int k = 1; k <= n; k++)
					if (!r.SetItem(o, o.Length, ref r.Stack[at + k]))
						return false;

				r.Stack[to].SetNumber(o.Length);
				return true;
			});
			m_Push = (JsFunction)ArrayProto.Slot(ArrayProto.Shape.Find(NameOf("push", true))).Object;
			Method("pop", 0, LikePop, (r, at, n, to) =>
			{
				var o = (JsArray)r.Stack[at].Object;

				if (o.Length == 0)
					return r.Return(to, Value.Undefined);

				r.Stack[to].Set(ref r.Item(o, o.Length - 1));
				o.Items[--o.Length].SetEmpty(Tag.Undefined);
				return true;
			});
			Method("shift", 0, LikeShift, (r, at, n, to) =>
			{
				var o = (JsArray)r.Stack[at].Object;

				if (o.Length == 0)
					return r.Return(to, Value.Undefined);

				Value first = r.Item(o, 0);
				return r.Move(o, 1, 0) && r.Return(to, first);
			});
			Method("unshift", 1, LikeUnshift, (r, at, n, to) =>
			{
				var o = (JsArray)r.Stack[at].Object;
				return r.PutIn(o, 0, 0, at + 1, n) && r.Return(to, (double)o.Length);
			});
			Method("splice", 2, LikeSplice, Splice);
			Method("reverse", 0, LikeReverse, (r, at, n, to) =>
			{
				var o = (JsArray)r.Stack[at].Object;
				Array.Reverse(o.Items, 0, o.Length);
				return r.Work(o.Length >> 2) && r.Return(to, r.Stack[at]);
			});
			Method("fill", 1, LikeFill, (r, at, n, to) =>
			{
				var o = (JsArray)r.Stack[at].Object;
				int length = o.Length, from, end;

				if (!r.PlaceArgument(at, n, 1, 0, length, true, out from) || !r.PlaceArgument(at, n, 2, length, length, true, out end) || !r.Work(Math.Max(0, end - from) >> 2))
					return false;

				Value item = r.Argument(at, n, 0);

				for (int k = from; k < end; k++)
					if (!r.SetItem(o, k, ref item))
						return false;

				return r.Return(to, r.Stack[at]);
			});
			Method("copyWithin", 2, LikeCopyWithin, CopyWithin);
			Method("sort", 1, LikeSort, (r, at, n, to) => r.Sort(at, n) && r.Return(to, r.Stack[at]));

			Method("at", 1, LikeAt, (r, at, n, to) =>
			{
				var o = (JsArray)r.Stack[at].Object;
				double d;
				int length = o.Length;

				if (!r.WholeArgument(at, n, 0, out d))
					return false;

				d = d < 0 ? d + length : d;
				return r.Return(to, d >= 0 && d < o.Length ? r.Item(o, (int)d) : Value.Undefined);
			});
			Method("slice", 2, LikeSlice, (r, at, n, to) =>
			{
				JsArray result;
				int length = ((JsArray)r.Stack[at].Object).Length, from, end, made;
				return r.PlaceArgument(at, n, 0, 0, length, true, out from) && r.PlaceArgument(at, n, 1, length, length, true, out end) && r.Reserve(1, out made)
					&& r.OpenSpecies(at, Math.Max(0, end - from), made) && r.Part((JsArray)r.Stack[at].Object, from, Math.Max(0, end - from), out result) && r.FillSpecies(made, result, true, to);
			});
			Method(ArrayProto, "concat", 1, Concat);
			Method(ArrayProto, "flat", 0, (r, at, n, to) =>
			{
				double depth = 1;
				int made;
				double length;
				JsArray result = r.MakeArray(JsObject.None, 0);

				if (!r.ThisObject(at) || !r.LengthOf(at, out length) || n > 0 && !r.Stack[at + 1].IsUndefined && !r.WholeArgument(at, n, 0, out depth) || !r.Hold(result) || !r.Reserve(1, out made) || !r.OpenSpecies(at, 0, made))
					return false;

				// The depth can have changed the array.
				return r.FlattenAt(at, length, depth, result, 0) && r.FillSpecies(made, result, false, to);
			});
			Method("indexOf", 1, (r, at, n, to) => r.LikeLook(at, n, to, false, false), (r, at, n, to) => r.Look(at, n, to, false));
			Method("includes", 1, (r, at, n, to) => r.LikeLook(at, n, to, true, false), (r, at, n, to) => r.Look(at, n, to, true));
			Method("lastIndexOf", 1, (r, at, n, to) => r.LikeLook(at, n, to, false, true), (r, at, n, to) =>
			{
				var o = (JsArray)r.Stack[at].Object;
				double last = o.Length - 1, d = last;

				if (n > 1 && o.Length > 0 && !r.WholeArgument(at, n, 1, out d))
					return false;

				int k = (int)Math.Max(-1, Math.Min(d < 0 ? d + last + 1 : d, o.Length - 1));
				Value wanted = r.Argument(at, n, 0);

				if (!r.Work(o.Length >> 2))
					return false;

				while (k >= 0 && !r.AreSame(ref o.Items[k], ref wanted))
				{
					k--;

					if (r.CountedOut())
						return false;
				}

				r.Stack[to].SetNumber(Math.Max(k, -1));
				return true;
			});
			Method(ArrayProto, "join", 1, (r, at, n, to) =>
			{
				string separator = ",", text;
				double length = 0;
				object self = r.Stack[at].Object;

				if (!r.ThisObject(at) || !r.LengthOf(at, out length) || n > 0 && !r.Stack[at + 1].IsUndefined && (separator = r.ToText(ref r.Stack[at + 1])) == null)
					return false;

				// Making a text of the separator can have changed the array.
				bool plain = r.IsPlainArray(at) && ((JsArray)self).Length == length;

				if (!plain && !r.RoomForText((long)Math.Min((length - 1) * separator.Length, long.MaxValue / 4)))
					return false;

				if (separator == "" && r.IsSparse(at))
				{
					JsArray items;
					return r.TakeItems(at, new Rows<double>(), out items) && r.JoinItems((JsObject)self, items, "", out text) && r.Return(to, text);
				}

				var o = (JsObject)r.Stack[at].Object;
				JsArray list = o as JsArray;
				return (plain || r.m_Joining.IndexOf(o) >= 0 || r.Holes(length, out list)) && r.JoinItems(o, list, separator, out text, !plain) && r.Return(to, text);
			});
			Method(ArrayProto, "toString", 0, (r, at, n, to) => r.ArrayText(at, to));

			Method(ArrayProto, "toLocaleString", 0, (r, at, n, to) =>
			{
				int c;
				double length;
				string one;

				if (!r.ThisObject(at) || !r.LengthOf(at, out length) || !r.Reserve(1, out c))
					return false;

				var o = (JsObject)r.Stack[at].Object;

				if (r.m_Joining.IndexOf(o) >= 0)
					return r.Return(to, "");

				var b = new System.Text.StringBuilder();
				int joining = r.m_Joining.Count;
				r.m_Joining.Add(o);
				bool ok = true;

				for (double k = 0; k < length && ok; k++)
				{
					bool there;
					ok = r.ReadAt(at, k, c, out there, false) && r.RoomForText(b.Length) && r.Work(2);
					Value item = r.Stack[c];

					if (ok && k > 0)
						b.Append(',');

					if (!ok || item.IsNullish)
						continue;

					ok = r.Get(ref item, r.NameOf("toLocaleString", true), c)
						&& (r.Stack[c].IsFunction ? r.CallWith((JsFunction)r.Stack[c].Object, item, 0, default(Value), c) : r.FailType("toLocaleString is not a function"))
						&& (one = r.ToText(ref r.Stack[c])) != null && r.RoomForText((long)b.Length + one.Length) && b.Append(one) != null;
				}

				r.m_Joining.Cut(joining);
				return ok && r.Return(to, b.ToString());
			});

			// Copies with one thing changed.
			Copying("toReversed", 0, (r, at, n, to) => { var o = (JsArray)r.Stack[at].Object; Array.Reverse(o.Items, 0, o.Length); return r.Return(to, r.Stack[at]); });
			Copying("toSorted", 1, (r, at, n, to) => r.Sort(at, n) && r.Return(to, r.Stack[at]));
			Method(ArrayProto, "toSpliced", 2, (r, at, n, to) =>
			{
				double length, from, skip = 0;
				int made, added = Math.Max(0, n - 2);
				JsArray result;

				if (!r.ThisObject(at) || !r.LengthOf(at, out length) || !r.PlaceIn(at, n, 0, 0, length, out from) || n > 1 && !r.WholeArgument(at, n, 1, out skip))
					return false;

				skip = n == 0 ? 0 : n == 1 ? length - from : Math.Max(0, Math.Min(skip, length - from));
				length += added - skip;

				if (length > MaxLength)
					return r.FailType("Invalid array length");

				if (!r.Holes(length, out result) || !r.Reserve(2, out made))
					return false;

				r.Stack[made].SetObject(Tag.Array, result);

				for (int k = 0; k < result.Length; k++)
				{
					bool there;

					if (k >= from && k < from + added)
						result.Items[k].Set(ref r.Stack[at + 3 + k - (int)from]);
					else if (!r.ReadAt(at, k < from ? k : k - added + skip, made + 1, out there, false) || !r.Work(1))
						return false;
					else
						result.Items[k].Set(ref r.Stack[made + 1]);
				}

				return r.Return(to, r.Stack[made]);
			});
			Method(ArrayProto, "with", 2, (r, at, n, to) =>
			{
				double length, d;
				int made;
				JsArray result;

				if (!r.ThisObject(at) || !r.LengthOf(at, out length) || !r.WholeArgument(at, n, 0, out d))
					return false;

				d = d < 0 ? d + length : d;

				if (d < 0 || d >= length)
					return r.Fail("RangeError", "Invalid index : " + r.TextOf(r.Argument(at, n, 0)));

				if (!r.Holes(length, out result) || !r.Reserve(2, out made))
					return false;

				r.Stack[made].SetObject(Tag.Array, result);

				for (int k = 0; k < result.Length; k++)
				{
					bool there;

					if (k == d)
						result.Items[k] = r.Argument(at, n, 1);
					else if (!r.ReadAt(at, k, made + 1, out there, false) || !r.Work(1))
						return false;
					else
						result.Items[k].Set(ref r.Stack[made + 1]);
				}

				return r.Return(to, r.Stack[made]);
			});
		}

		// ---- `this` ----

		void Callback(string name, Walk walk) { Method(ArrayProto, name, 1, (r, at, n, to) => r.Each(at, n, to, walk)); }

		// A method with its code for a plain array and that for everything else.
		void Method(string name, int length, Native like, Native plain)
		{
			Method(ArrayProto, name, length, (r, at, n, to) => r.IsPlainArray(at) ? plain(r, at, n, to) : r.ThisObject(at) && like(r, at, n, to));
		}

		// The same with a new array that has undefined for each hole.
		void Copying(string name, int length, Native f)
		{
			Method(ArrayProto, name, length, (r, at, n, to) =>
			{
				if (!r.ThisObject(at) || name == "toSorted" && !r.Compares(at, n) || !r.Snapshot(at, true, false, name == "toReversed"))
					return false;

				var o = (JsArray)r.Stack[at].Object;

				for (int k = 0; k < o.Length; k++)
					if (o.Items[k].IsHole)
						o.Items[k].SetEmpty(Tag.Undefined);

				return f(r, at, n, to);
			});
		}

		// An array shows the elements of its prototypes where it has none. Nobody does that, so it only has to be right.
		bool HasProtoItems(JsArray o)
		{
			for (JsObject p = o.Shape.Proto; p != null; p = Above(p))
			{
				JsArray elements = ElementsOf(p);

				if (elements == null)
					continue;

				// What was deleted leaves holes.
				for (int k = 0; k < elements.Near; k++)
					if (k > 64 || !elements.Items[k].IsHole || elements.Odd != null && !elements.Odd.IsPlain)
						return true;

				var far = elements.Data as FarItems;

				if (far != null && (far.Count > 0 || elements.Odd != null && !elements.Odd.IsPlain))
					return true;
			}

			return false;
		}

		// How many items `this` has: an integer, of an array or of what is like one.
		bool LengthOf(int at, out double length)
		{
			length = 0;
			ref Value v = ref Stack[at];

			if (v.IsArray || v.IsText)
			{
				length = v.IsArray ? ((JsArray)v.Object).Size : Rope.LengthOf(v.Object);
				return true;
			}

			if (v.IsNullish)
				return FailType("Array.prototype method called on null or undefined");

			int c = m_NativeTop;

			if (c + 1 > Stack.Length && !Grow(c + 1) || !Get(ref Stack[at], NameLength, c) || !ToNumber(ref Stack[c], out length))
				return false;

			length = length > 0 ? Math.Min(Math.Floor(length), 9007199254740991) : 0;
			return true;
		}

		// Stack[at], an array or like one, as a new array of the same items and holes. asks: as ReadAt; back: from the end; known: its length, if that was read before.
		bool Snapshot(int at, bool always, bool asks = true, bool back = false, double known = -1)
		{
			double length = known;
			int c, top = m_NativeTop;
			JsArray items;

			if (always && IsPlainArray(at))
			{
				var o = (JsArray)Stack[at].Object;
				return Part(o, 0, o.Length, out items) && Return(at, items);
			}

			if (length < 0 && !LengthOf(at, out length) || !Holes(length, out items) || !Reserve(2, out c))
				return false;

			Stack[c].SetObject(Tag.Array, items);

			for (int i = 0; i < items.Length; i++)
			{
				bool there;
				int k = back ? items.Length - 1 - i : i;

				if (!ReadAt(at, k, c + 1, out there, asks) || !Work(1))
					return false;

				if (there)
					items.Items[k].Set(ref Stack[c + 1]);
			}

			m_NativeTop = top;
			Stack[at].SetObject(Tag.Array, items);
			return true;
		}

		// Stack[to] = this[k]; there: whether it has such an item.
		// asks: a proxy is asked for `has` first; else there is something everywhere.
		static bool IsThere(JsArray o, double k) { return o != null && o.Data == null && k < o.Length && !o.Items[(int)k].IsHole; }

		bool ReadAt(int at, double k, int to, out bool there, bool asks = true)
		{
			if (Stack[at].IsArray)
			{
				var o = (JsArray)Stack[at].Object;
				there = o.Data == null && k < o.Length && !o.Items[(int)k].IsHole;

				if (there)
				{
					Stack[to].Set(ref o.Items[(int)k]);
					return true;
				}

				Stack[to].SetEmpty(Tag.Undefined);

				if (o.Odd == null && o.Data == null && !HasProtoItems(o))
					return true;
			}

			Value key = Value.Of(k), self = Stack[at];
			there = self.IsText || !asks;

			if (!there)
			{
				if (!HasElement(ref key, ref self, to))
					return false;

				there = Stack[to].IsTrue;
				Stack[to].SetEmpty(Tag.Undefined);
			}

			return !there || ReadElement(ref self, ref key, to);
		}

		// ---- new arrays ----

		// An array of so many holes.
		bool Holes(double length, out JsArray o)
		{
			o = null;

			if (length > MostHoles)
				return Fail("RangeError", "Invalid array length");

			if (!Room(JsArray.Bytes + 16 * (long)length) || !Work((int)length >> 4))
				return false;

			var items = new Value[(int)length];

			for (int k = 0; k < items.Length; k++)
				items[k].SetEmpty(Tag.Hole);

			o = MakeArray(items, items.Length);
			return true;
		}

		// count registers as an array.
		bool CopyOf(int from, int count, out JsArray o)
		{
			o = null;

			if (!Room(JsArray.Bytes + 16L * count))
				return false;

			o = MakeArray(new Value[count], count);

			for (int k = 0; k < count; k++)
				o.Items[k].Set(ref Stack[from + k]);

			return true;
		}

		// count items of an array, holes included. There can be fewer than that now: the rest are holes then.
		bool Part(JsArray o, int from, int count, out JsArray result)
		{
			int there = Math.Max(0, Math.Min(count, o.Length - from));

			if (there < count)
			{
				if (!Holes(count, out result))
					return false;
			}
			else
			{
				result = null;

				if (!Room(JsArray.Bytes + 16L * count) || !Work(count >> 3))
					return false;

				result = MakeArray(new Value[count], count);
			}

			if (there > 0)
				Array.Copy(o.Items, from, result.Items, 0, there);

			return true;
		}

		// Keeps an object where the meter of the memory sees it until the library function ends.
		bool Hold(JsObject o)
		{
			int c;
			return Reserve(1, out c) && Return(c, o);
		}

		bool NewArray(int at, int count, int to)
		{
			JsArray o;

			if (count != 1 || !Stack[at + 1].IsNumber)
				return CopyOf(at + 1, count, out o) && Return(to, o);

			double length = Stack[at + 1].Number;

			if (!(length >= 0) || length != Math.Floor(length) || length > uint.MaxValue)
				return ReadPrototype(ArrayProto) && Fail("RangeError", "Invalid array length");

			if (length <= MostEmpty)
				return Holes(length, out o) && Return(to, o);

			o = MakeArray(JsObject.None, 0);
			Value size = Value.Of(length);
			return Room(JsArray.Bytes) && SetLength(o, ref size) && Return(to, o);
		}

		// Array.from: what for-of takes, or else what is like an array.
		static bool ArrayFrom(Runtime r, int at, int count, int to)
		{
			JsFunction f = null;
			JsArray items = r.MakeArray(JsObject.None, 0);
			double length = double.PositiveInfinity, k = 0;
			int c, made;
			Value source = r.Argument(at, count, 0), self = r.Argument(at, count, 2);

			if (source.IsNullish)
				return r.FailType((source.IsUndefined ? "undefined" : "object null") + " is not iterable (cannot read property Symbol(Symbol.iterator))");

			// The iterator or the source, the result, and the registers of the call.
			if (count > 1 && !r.Stack[at + 2].IsUndefined && (f = r.FunctionArgument(at, count, 1)) == null || !r.Reserve(1, out made) || !r.Reserve(6, out c) || !r.Get(ref source, r.SymbolIterator, c + 1))
				return false;

			bool iterates = !r.Stack[c + 1].IsNullish;
			r.Stack[c].Set(ref source);
			r.Stack[c + 2].SetObject(Tag.Array, items);

			if (iterates ? !r.OpenOf(r.Stack[at], -1, made) || !r.OpenIterator(c, true) : !r.ThisObject(c) || !r.LengthOf(c, out length) || !r.OpenOf(r.Stack[at], length, made))
				return false;

			if (!iterates && length > uint.MaxValue && r.Stack[made].IsUndefined)
				return r.Fail("RangeError", "Invalid array length");

			for (; k < length; k++)
			{
				int step = iterates ? r.StepIterator(c, c + 4) : r.GetAt(c, k, c + 4) ? 1 : -1;

				if (step == 0)
					break;

				if (step < 0)
					return false;

				bool ok = true;

				if (f != null)
				{
					r.Stack[c + 3].Set(ref self);
					r.Stack[c + 5].SetNumber(k);
					ok = r.Call(f, c + 3, 2, c + 4);
				}

				if (!ok || !r.PutResult(made, items, k, c + 4) || !r.Work(1))
					return iterates ? r.CloseIterator(c, true) : false;
			}

			return r.Stack[made].IsUndefined ? r.Return(to, items) : r.PutLength(made, k) && r.Return(to, r.Stack[made]);
		}

		// ---- a function for each item ----

		// What a comparison gives is told by a look.
		static bool IsYes(ref Value v) { return v.IsJustTrue || !v.IsJustFalse && v.Truthy; }

		bool Each(int at, int count, int to, Walk walk)
		{
			JsFunction f;
			double length;
			JsArray result = null;
			int c, made, kept = 0;

			if (!ThisObject(at) || !LengthOf(at, out length) || (f = FunctionArgument(at, count, 0)) == null || !Reserve(1, out made))
				return false;

			Value self = Argument(at, count, 1);

			if (walk <= Walk.Filter && walk != Walk.ForEach && !OpenSpecies(at, walk == Walk.Map ? length : 0, made))
				return false;

			bool isLong = length > MostEmpty;

			if (walk == Walk.Map && !isLong ? Stack[made].IsUndefined && !Holes(length, out result) : !Room(walk == Walk.FlatMap || walk == Walk.Filter ? JsArray.Bytes : 0))
				return false;

			if (walk == Walk.FlatMap || walk == Walk.Filter || walk == Walk.Map && isLong && Stack[made].IsUndefined)
				result = MakeArray(JsObject.None, 0);

			// The result, the item, and the registers of the call.
			if (!Reserve(6, out c))
				return false;

			if (result != null)
				Stack[c].SetObject(Tag.Array, result);

			bool looksAtHoles = walk >= Walk.Find, back = walk >= Walk.FindLast, isPlain = Stack[made].IsUndefined;
			bool keeps = walk == Walk.Filter || walk == Walk.Find || walk == Walk.FindLast; // the item: the function can change its parameter
			int call = c + 2, seen = Seen(f, 3);
			JsArray plain = Stack[at].IsArray ? (JsArray)Stack[at].Object : null;

			if (walk == Walk.Map && isLong && result != null)
			{
				Value size = Value.Of(length);

				if (!SetLength(result, ref size))
					return false;
			}

			for (double i = 0; i < length; i++)
			{
				if (isLong && !looksAtHoles && (i = NextPlace(at, i)) >= length)
					break;

				double k = back ? length - 1 - i : i;
				bool there;

				if (IsThere(plain, k))
				{
					there = true;
					Stack[call + 1].Set(ref plain.Items[(int)k]);
				}
				else if (!ReadAt(at, k, call + 1, out there, !looksAtHoles))
					return false;

				if (!Work(1))
					return false;

				if (!there && !looksAtHoles)
					continue;

				if (keeps)
					Stack[c + 1].Set(ref Stack[call + 1]);

				Stack[call].Set(ref self);

				if (seen > 1)
				{
					Stack[call + 2].SetNumber(k);

					if (seen > 2)
						Stack[call + 3].Set(ref Stack[at]);
				}

				if (!Call(f, call, seen, call))
					return false;

				switch (walk)
				{
					case Walk.ForEach:
						break;
					case Walk.Map:
						if (result != null && !isLong)
							result.Items[(int)k].Set(ref Stack[call]);
						else if (result != null ? !PutItem(result, k, ref Stack[call]) : !PutResult(made, null, k, call))
							return false;

						break;
					case Walk.FlatMap:
						bool isList = Stack[call].IsArray;

						if (!isList && m_HasProxy && !IsList(Stack[call], out isList))
							return false;

						if (isList ? !FlattenAt(call, -1, 0, result, 0) : !SetItem(result, result.Length, ref Stack[call]))
							return false;

						break;
					case Walk.Filter:
						if (!IsYes(ref Stack[call]))
							break;

						if (isPlain && result.Length < result.Items.Length)
							result.Items[result.Length++].Set(ref Stack[c + 1]);
						else if (!PutResult(made, result, kept, c + 1))
							return false;

						kept++;
						break;
					case Walk.Some:
					case Walk.Every:
						if (IsYes(ref Stack[call]) == (walk == Walk.Some))
							return Return(to, walk == Walk.Some);

						break;
					default:
						if (IsYes(ref Stack[call]))
							return Return(to, walk == Walk.Find || walk == Walk.FindLast ? Stack[c + 1] : Value.Of(k));

						break;
				}
			}

			if (walk == Walk.FlatMap)
				return FillSpecies(made, result, false, to);

			if (walk == Walk.Map || walk == Walk.Filter)
				return Return(to, Stack[made].IsUndefined ? Value.Of(result) : Stack[made]);

			return Return(to, walk == Walk.Some || walk == Walk.Every ? Value.Of(walk == Walk.Every) : walk == Walk.FindIndex || walk == Walk.FindLastIndex ? Value.Of(-1.0) : Value.Undefined);
		}

		bool Reduce(int at, int count, int to, bool back)
		{
			JsFunction f;
			double length;
			int c;

			if (!ThisObject(at) || !LengthOf(at, out length) || (f = FunctionArgument(at, count, 0)) == null || !Reserve(6, out c))
				return false;

			// The result so far, and the registers of the call.
			bool has = count > 1;
			int call = c + 1, seen = Seen(f, 4);
			JsArray plain = Stack[at].IsArray ? (JsArray)Stack[at].Object : null;

			if (has)
				Stack[c].Set(ref Stack[at + 2]);

			for (double i = 0; i < length; i++)
			{
				if (length > MostGap)
					i = back ? length - 1 - NextPlace(at, length - 1 - i, true) : NextPlace(at, i);

				if (i >= length)
					break;

				double k = back ? length - 1 - i : i;
				bool there;

				if (IsThere(plain, k))
				{
					there = true;
					Stack[call + 2].Set(ref plain.Items[(int)k]);
				}
				else if (!ReadAt(at, k, call + 2, out there))
					return false;

				if (!Work(1))
					return false;

				if (!there)
					continue;

				if (!has)
				{
					Stack[c].Set(ref Stack[call + 2]);
					has = true;
					continue;
				}

				Stack[call].SetEmpty(Tag.Undefined);
				Stack[call + 1].Set(ref Stack[c]);

				if (seen > 2)
				{
					Stack[call + 3].SetNumber(k);

					if (seen > 3)
						Stack[call + 4].Set(ref Stack[at]);
				}

				if (!Call(f, call, seen, c))
					return false;
			}

			return has ? Return(to, Stack[c]) : FailType("Reduce of empty array with no initial value");
		}

		// ---- moving items ----

		// The items from place `from` on begin at place `to` now, and the array is so much longer or shorter. The places between have what was there.
		bool Move(JsArray o, int from, int to)
		{
			int length = o.Length, longer = length + to - from;

			if (o.IsClosed)
				return FailType("Cannot add or remove elements of an object that is not extensible");

			if (longer > o.Items.Length)
			{
				int size = Math.Max(longer, 2 * o.Items.Length);

				if (!Room(16L * (size - o.Items.Length)))
					return false;

				Array.Resize(ref o.Items, size);
			}

			Array.Copy(o.Items, from, o.Items, to, length - from);

			for (int k = longer; k < length; k++)
				o.Items[k].SetEmpty(Tag.Undefined);

			o.Length = longer;
			return Work(length - from >> 4);
		}

		// count items at a place go, and those in the registers from first on come.
		bool PutIn(JsArray o, int place, int count, int first, int added)
		{
			if (added != count && !Move(o, place + count, place + added))
				return false;

			for (int k = 0; k < added; k++)
				o.Items[place + k].Set(ref Stack[first + k]);

			return true;
		}

		static bool Splice(Runtime r, int at, int n, int to)
		{
			var o = (JsArray)r.Stack[at].Object;
			int length = o.Length, from, count = 0;
			double d = 0;
			JsArray gone;

			if (!r.PlaceArgument(at, n, 0, 0, length, true, out from) || n > 1 && !r.WholeArgument(at, n, 1, out d))
				return false;

			if (n > 0)
				count = n == 1 ? length - from : (int)Math.Max(0, Math.Min(d, length - from));

			// The arguments can have taken items away, and so can the class of what it gives.
			Value before = Value.Of((double)length);
			int made;

			if (!r.Reserve(3, out made) || !r.OpenSpecies(at, count, made + 1))
				return false;

			if (!r.IsPlainArray(at) || o.Length > length)
				return r.SpliceFrom(at, from, count, Math.Max(0, n - 2), length, made, to);

			return r.Part(o, from, count, out gone) && r.FillSpecies(made + 1, gone, true, to)
				&& (o.Length == length || r.SetLength(o, ref before)) && r.PutIn(o, from, count, at + 3, Math.Max(0, n - 2));
		}

		static bool CopyWithin(Runtime r, int at, int n, int to)
		{
			var o = (JsArray)r.Stack[at].Object;
			int length = o.Length, target, from, end;

			if (!r.PlaceArgument(at, n, 0, 0, length, true, out target) || !r.PlaceArgument(at, n, 1, 0, length, true, out from) || !r.PlaceArgument(at, n, 2, length, length, true, out end))
				return false;

			int count = Math.Min(end - from, length - target);

			if (count > 0 && !r.Work(count >> 1))
				return false;

			for (int i = 0; i < count; i++)
			{
				// From the end if the two parts overlap that way.
				int k = from < target ? count - 1 - i : i;

				if (from + k < o.Length && !o.Items[from + k].IsHole)
				{
					Value item = o.Items[from + k];

					if (!r.SetItem(o, target + k, ref item))
						return false;
				}
				else if (target + k < o.Length)
					o.Items[target + k].SetEmpty(Tag.Hole);
			}

			return r.Return(to, r.Stack[at]);
		}

		static bool Concat(Runtime r, int at, int n, int to)
		{
			JsArray result = r.MakeArray(JsObject.None, 0);
			int c;

			if (!r.ThisObject(at) || !r.Room(JsArray.Bytes) || !r.Reserve(4, out c) || !r.OpenSpecies(at, 0, c + 2))
				return false;

			if (!r.Stack[c + 2].IsUndefined)
				return r.ConcatInto(at, n, c, to);

			r.Stack[c].SetObject(Tag.Array, result);

			for (int k = 0; k <= n; k++)
			{
				Value item = r.Stack[at + k];
				bool spreads;

				if (!r.IsList(item, out spreads))
					return false;

				if (item.HasProperties)
				{
					if (!r.Get(ref item, r.SymbolIsConcatSpreadable, c + 1))
						return false;

					spreads = r.Stack[c + 1].IsUndefined ? spreads : r.Stack[c + 1].Truthy;
				}

				if (!spreads)
				{
					if (!r.PutItem(result, result.Size, ref item))
						return false;

					continue;
				}

				r.Stack[c + 1].Set(ref item);

				double length;

				if (!r.IsPlainArray(c + 1))
				{
					if (!r.LengthOf(c + 1, out length))
						return false;

					if (length + result.Size > MaxLength)
						return r.FailType("Invalid array length");

					// One after the other: such a list can say that it has more items than anybody can hold.
					double start = result.Size;

					for (double i = r.NextPlace(c + 1, 0); i < length; i = r.NextPlace(c + 1, i + 1))
					{
						bool there;

						if (!r.ReadAt(c + 1, i, c + 3, out there) || !r.Work(1))
							return false;

						if (!there)
							continue;

						Value one = r.Stack[c + 3];

						if (!r.PutItem(result, start + i, ref one))
							return false;
					}

					Value end = Value.Of(start + length);

					if (result.Size < start + length && !r.SetLength(result, ref end))
						return false;

					continue;
				}

				if (!r.Append(result, (JsArray)r.Stack[c + 1].Object))
					return false;
			}

			return r.FillSpecies(c + 2, result, true, to);
		}

		// Into what a class of a script made, which sees each item come: c + 2 has it.
		bool ConcatInto(int at, int n, int c, int to)
		{
			JsObject made = ObjectOf(ref Stack[c + 2]);
			double size = 0;

			for (int k = 0; k <= n; k++)
			{
				Value item = Stack[at + k];
				bool spreads;
				double length = 1;

				if (!IsList(item, out spreads))
					return false;

				if (item.HasProperties)
				{
					if (!Get(ref item, SymbolIsConcatSpreadable, c + 1))
						return false;

					spreads = Stack[c + 1].IsUndefined ? spreads : Stack[c + 1].Truthy;
				}

				Stack[c + 1].Set(ref item);

				if (spreads && !LengthOf(c + 1, out length))
					return false;

				if (size + length > MaxLength)
					return FailType("Invalid array length");

				if (!spreads && !CreateProperty(made, Value.Of(size), item))
					return false;

				for (double i = spreads ? NextPlace(c + 1, 0) : length; i < length; i = NextPlace(c + 1, i + 1))
				{
					bool there;

					if (!Work(1) || !HasAt(c + 1, i, c + 3, out there) || there && (!GetAt(c + 1, i, c + 3) || !CreateProperty(made, Value.Of(size + i), Stack[c + 3])))
						return false;
				}

				size += length;
			}

			return PutLength(c + 2, size) && Return(to, Stack[c + 2]);
		}

		// All items of an array and its holes at the end of another one.
		bool Append(JsArray to, JsArray from)
		{
			if (to.Data != null)
			{
				double start = to.Size;
				Value end = Value.Of(start + from.Length);

				for (int k = 0; k < from.Length; k++)
					if (!Work(1) || !from.Items[k].IsHole && !PutItem(to, start + k, ref from.Items[k]))
						return false;

				return SetLength(to, ref end);
			}

			int length = to.Length + from.Length;

			if (length < 0 || length > to.Items.Length)
			{
				int size = Math.Max(length, to.Length == 0 ? 0 : 2 * to.Items.Length);

				if (length < 0 || length > MostHoles)
					return Fail("RangeError", "Invalid array length");

				if (!Room(16L * (size - to.Items.Length)))
					return false;

				Array.Resize(ref to.Items, size);
			}

			Array.Copy(from.Items, 0, to.Items, to.Length, from.Length);
			to.Length = length;
			return Work(from.Length >> 3);
		}

		// Puts the items of a list at the end of an array, and those of the lists in it. length: -1 if nobody has read it.
		bool FlattenAt(int at, double length, double depth, JsArray to, int nested)
		{
			if (IsPlainArray(at) && (length < 0 || ((JsArray)Stack[at].Object).Length == length))
				return Flatten((JsArray)Stack[at].Object, depth, to, nested);

			int c, before = m_NativeTop;

			if (nested > MostNested)
				return Fail("RangeError", "Maximum call stack size exceeded");

			if (length < 0 && !LengthOf(at, out length) || !Reserve(1, out c))
				return false;

			// One after the other, since each look can call a script.
			for (double k = NextPlace(at, 0); k < length; k = NextPlace(at, k + 1))
			{
				bool there;

				if (!Work(1) || !HasAt(at, k, c, out there) || there && (!GetAt(at, k, c) || !AddFlat(ref Stack[c], depth, to, nested)))
					return false;
			}

			m_NativeTop = before;
			return true;
		}

		bool Flatten(JsArray from, double depth, JsArray to, int nested)
		{
			if (nested > MostNested)
				return Fail("RangeError", "Maximum call stack size exceeded");

			if (!Work(from.Length + 1))
				return false;

			for (int k = 0; k < from.Length; k++)
				if (!from.Items[k].IsHole && !AddFlat(ref from.Items[k], depth, to, nested))
					return false;

			return true;
		}

		bool AddFlat(ref Value item, double depth, JsArray to, int nested)
		{
			if (depth >= 1 && item.HasProperties && (item.IsArray || m_HasProxy))
			{
				bool isList;
				int at, before = m_NativeTop;
				Value copy = item; // the stack can move

				if (!IsList(copy, out isList))
					return false;

				if (isList)
				{
					if (!Reserve(1, out at))
						return false;

					Stack[at].Set(ref copy);
					bool ok = FlattenAt(at, -1, depth - 1, to, nested + 1);
					m_NativeTop = before;
					return ok;
				}

				return SetItem(to, to.Length, ref copy);
			}

			return SetItem(to, to.Length, ref item);
		}

		// ---- looking for something ----

		bool Look(int at, int n, int to, bool includes)
		{
			var o = (JsArray)Stack[at].Object;
			int length = o.Length, k;

			if (length == 0)
				return Return(to, includes ? Value.Of(false) : Value.Of(-1.0));

			if (!PlaceArgument(at, n, 1, 0, length, true, out k) || !Work(length - k >> 2))
				return false;

			Value wanted = Argument(at, n, 0);
			bool nan = includes && wanted.IsNumber && double.IsNaN(wanted.Number), nothing = includes && wanted.IsUndefined;
			int found = -1;

			for (; k < o.Length && found < 0; k++)
			{
				ref Value item = ref o.Items[k];

				if (AreSame(ref item, ref wanted) || nothing && item.IsHole || nan && item.IsNumber && double.IsNaN(item.Number))
					found = k;

				if (CountedOut())
					return false;
			}

			// An argument took the last ones away.
			if (found < 0 && nothing && o.Length < length)
				found = o.Length;

			return Return(to, includes ? Value.Of(found >= 0) : Value.Of((double)found));
		}

		// ---- texts ----

		JsFunction m_ObjectText; // the toString that Object.prototype has at first

		bool ArrayText(int at, int to)
		{
			int c;

			return Reserve(1, out c) && Get(ref Stack[at], NameOf("join", true), c) && Call(Stack[c].IsFunction ? (JsFunction)Stack[c].Object : m_ObjectText, at, 0, to);
		}

		bool JoinHole(JsObject o, int k, out Value item)
		{
			int own, before;
			Value self = Value.Of(o), key = Value.Of((double)k);
			item = Value.Undefined;

			if (!Hold(1, out own, out before))
				return false;

			bool ok = ReadElement(ref self, ref key, own);
			item = Stack[own];
			m_NativeTop = before;
			return ok;
		}

		// self: whose items they are, if o has copies. asks: self is no plain array, and o has only its length: each item is a text before the next one is asked for.
		bool JoinItems(JsObject self, JsArray o, string separator, out string text, bool asks = false)
		{
			text = "";

			// An array inside itself is empty there.
			if (m_Joining.IndexOf(self) >= 0)
				return true;

			if (!Room(24 + 8L * o.Length) || !Work(o.Length))
				return false;

			var parts = new string[o.Length];
			long length = 0, held = m_HeldBytes;
			int joining = m_Joining.Count;
			m_Joining.Add(self);
			bool ok = true;

			for (int k = 0; k < parts.Length && ok; k++)
			{
				Value item = Item(o, k);
				string part = "";

				if (asks)
					ok = JoinHole(self, k, out item) && Work(1);
				// Making a text of another one can have put something under the hole.
				else if (item.IsUndefined && k < o.Length && o.Items[k].IsHole && o == self && (o.Odd != null || HasProtoItems(o)))
					ok = JoinHole(o, k, out item);

				if (item.IsString)
					part = (string)item.Object;
				else
					ok = ok && (item.IsNullish || (part = ToText(ref item)) != null && (item.IsText || HoldText(part)));

				if (ok)
				{
					parts[k] = part;
					length += part.Length + separator.Length;
				}
			}

			m_Joining.Cut(joining);
			ok = ok && RoomForText(length);
			m_HeldBytes = held;

			if (ok)
				text = string.Join(separator, parts);

			return ok;
		}

		// ---- sort ----

		bool Compares(int at, int count)
		{
			Value by = Argument(at, count, 0);
			return by.IsUndefined || by.IsFunction || FailType("The comparison function must be either a function or undefined: " + TextOf(by));
		}

		// Sorts the array at Stack[at]: what is undefined after everything else, holes at the end. Two lists of places are merged, so nothing gets lost whatever the
		// function says, and equal ones stay in their order.
		bool Sort(int at, int count)
		{
			long held = m_HeldBytes;
			bool ok = SortItems(at, count);
			m_HeldBytes = held;
			return ok;
		}

		bool SortItems(int at, int count)
		{
			JsFunction f = null;
			Value by = Argument(at, count, 0);
			var o = (JsArray)Stack[at].Object;
			int c, length = o.Length, there = 0, nothing = 0;

			if (!Compares(at, count))
				return false;

			if (!by.IsUndefined)
				f = (JsFunction)by.Object;

			// The items, and the registers of the call.
			if (!Room(JsArray.Bytes + 24L * length) || !Reserve(4, out c))
				return false;

			var items = new Value[length];
			Stack[c].SetObject(Tag.Array, MakeArray(items, length));

			for (int k = 0; k < length; k++)
			{
				ref Value item = ref o.Items[k];

				if (item.IsUndefined)
					nothing++;
				else if (!item.IsHole)
					items[there++].Set(ref item);
			}

			string[] texts = null;

			if (f == null)
			{
				if (!Room(8L * there))
					return false;

				texts = new string[there];

				for (int k = 0; k < there; k++)
				{
					Value item = items[k];

					if ((texts[k] = ToText(ref item)) == null || !item.IsText && !HoldText(texts[k]) || !Work(1))
						return false;
				}
			}

			int[] order = new int[there], other = new int[there];

			for (int k = 0; k < there; k++)
				order[k] = k;

			for (int width = 1; width < there; width *= 2)
			{
				for (int start = 0; start < there; start += 2 * width)
				{
					int a = start, middle = Math.Min(start + width, there), b = middle, end = Math.Min(middle + width, there);
					bool after;

					// Two parts that are in order already.
					if (b < end)
					{
						if (!IsAfter(f, items, texts, order[b - 1], order[b], c + 1, out after))
							return false;

						if (!after)
						{
							Array.Copy(order, start, other, start, end - start);
							continue;
						}

						// Two items: that was the only question.
						if (width == 1)
						{
							other[start] = order[b];
							other[b] = order[start];
							continue;
						}
					}

					for (int k = start; k < end; k++)
					{
						after = a >= middle;

						if (!after && b < end && !IsAfter(f, items, texts, order[a], order[b], c + 1, out after))
							return false;

						other[k] = after ? order[b++] : order[a++];
					}
				}

				int[] sorted = other;
				other = order;
				order = sorted;
			}

			bool isOdd = !IsPlainArray(at); // what the function did

			for (int k = 0; k < there + nothing; k++)
			{
				Value item = k < there ? items[order[k]] : Value.Undefined;

				if (isOdd ? !PutAt(at, k, item) : !SetItem(o, k, ref item))
					return false;
			}

			for (int k = there + nothing; k < length && isOdd; k++)
				if (!DeleteAt(at, k, c + 1))
					return false;

			for (int k = there + nothing; k < Math.Min(length, o.Length); k++)
				o.Items[k].SetEmpty(Tag.Hole);

			return true;
		}

		// Whether item a belongs after item b. The function is asked about b and a, as V8 does: some give only a truth, which is wrong, but should be the same wrong here.
		bool IsAfter(JsFunction f, Value[] items, string[] texts, int a, int b, int call, out bool after)
		{
			after = false;

			if (!Work(f == null ? 1 + (Math.Min(texts[a].Length, texts[b].Length) >> 6) : 1))
				return false;

			if (f == null)
			{
				after = string.CompareOrdinal(texts[a], texts[b]) > 0;
				return true;
			}

			double d;
			Stack[call].SetEmpty(Tag.Undefined);
			Stack[call + 1].Set(ref items[b]);
			Stack[call + 2].Set(ref items[a]);

			if (!Call(f, call, 2, call) || !ToNumber(ref Stack[call], out d))
				return false;

			after = d < 0;
			return true;
		}
	}
}
