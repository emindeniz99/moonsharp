using System;
using System.Collections.Generic;

namespace JsEngine
{
	// Arrays. The methods that call a function for each item read `this` item by item, because the function can change it. All others work on a JsArray: that is
	// `this` itself, or a copy of something that is only like an array, which is written back if the method changes it.
	sealed partial class Runtime
	{
		enum Walk { ForEach, Map, FlatMap, Filter, Some, Every, Find, FindIndex, FindLast, FindLastIndex }

		const int MostHoles = 1 << 26, MostNested = 1000;
		JsFunction m_Array;

		void SetupArray()
		{
			JsFunction array = m_Array = Constructor("Array", 1, ArrayProto, (r, at, n, to) => r.NewArray(at, n, to));
			Method(PropertiesOf(array), "isArray", 1, (r, at, n, to) =>
			{
				bool yes;
				return r.IsList(r.Argument(at, n, 0), out yes) && r.Return(to, Value.Of(yes));
			});
			Method(array, "of", 0, (r, at, n, to) =>
			{
				JsArray items;
				return r.CopyOf(at + 1, n, out items) && r.GiveTo(r.Stack[at], items, n, true, to);
			});
			Method(array, "from", 1, ArrayFrom);
			Getter(array, SymbolSpecies, "[Symbol.species]", (r, at, n, to) => r.Return(to, r.Stack[at]));
			Define(ArrayProto, NameLength, Flags.Writable, Value.Of(0.0));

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

			Method(ArrayProto, "push", 1, (r, at, n, to) =>
			{
				var o = r.Stack[at].Object as JsArray;

				if (o == null || o.Odd != null)
					return r.PushLike(at, n, to);

				for (int k = 1; k <= n; k++)
					if (!r.SetItem(o, o.Length, ref r.Stack[at + k]))
						return false;

				r.Stack[to].SetNumber(o.Length);
				return true;
			});
			Method(ArrayProto, "pop", 0, (r, at, n, to) =>
			{
				var o = r.Stack[at].Object as JsArray;

				if (o == null || o.Odd != null)
					return r.PopLike(at, to);

				if (o.Length == 0)
					return r.Return(to, Value.Undefined);

				r.Stack[to].Set(ref r.Item(o, o.Length - 1));
				o.Items[--o.Length].SetEmpty(Tag.Undefined);
				return true;
			});
			Changing("shift", 0, (r, at, n, to) =>
			{
				var o = (JsArray)r.Stack[at].Object;

				if (o.Length == 0)
					return r.Return(to, Value.Undefined);

				Value first = r.Item(o, 0);
				return r.Move(o, 1, 0) && r.Return(to, first);
			});
			Changing("unshift", 1, (r, at, n, to) =>
			{
				var o = (JsArray)r.Stack[at].Object;
				return r.PutIn(o, 0, 0, at + 1, n) && r.Return(to, Value.Of((double)o.Length));
			});
			Changing("splice", 2, Splice);
			Changing("reverse", 0, (r, at, n, to) =>
			{
				var o = (JsArray)r.Stack[at].Object;
				Array.Reverse(o.Items, 0, o.Length);
				return r.Work(o.Length >> 2) && r.Return(to, r.Stack[at]);
			});
			Changing("fill", 1, (r, at, n, to) =>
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
			Changing("copyWithin", 2, CopyWithin);
			Changing("sort", 1, (r, at, n, to) => r.Sort(at, n) && r.Return(to, r.Stack[at]));

			Reading("at", 1, (r, at, n, to) =>
			{
				var o = (JsArray)r.Stack[at].Object;
				double d;
				int length = o.Length;

				if (!r.WholeArgument(at, n, 0, out d))
					return false;

				d = d < 0 ? d + length : d;
				return r.Return(to, d >= 0 && d < o.Length ? r.Item(o, (int)d) : Value.Undefined);
			});
			Reading("slice", 2, (r, at, n, to) =>
			{
				JsArray result;
				int length = ((JsArray)r.Stack[at].Object).Length, from, end;
				return r.PlaceArgument(at, n, 0, 0, length, true, out from) && r.PlaceArgument(at, n, 1, length, length, true, out end)
					&& r.Part((JsArray)r.Stack[at].Object, from, Math.Max(0, end - from), out result) && r.Give(at, result, result.Length, true, to);
			});
			Method(ArrayProto, "concat", 1, Concat);
			Reading("flat", 0, (r, at, n, to) =>
			{
				double depth = 1;
				JsArray result = r.MakeArray(new Value[0], 0);

				if (n > 0 && !r.Stack[at + 1].IsUndefined && !r.WholeArgument(at, n, 0, out depth) || !r.Hold(result))
					return false;

				return r.Flatten((JsArray)r.Stack[at].Object, depth, result, 0) && r.Give(at, result, 0, false, to);
			});
			Reading("indexOf", 1, (r, at, n, to) => r.Look(at, n, to, false));
			Reading("includes", 1, (r, at, n, to) => r.Look(at, n, to, true));
			Reading("lastIndexOf", 1, (r, at, n, to) =>
			{
				var o = (JsArray)r.Stack[at].Object;
				double last = o.Length - 1, d = last;

				if (n > 1 && !r.WholeArgument(at, n, 1, out d))
					return false;

				int k = (int)Math.Max(-1, Math.Min(d < 0 ? d + last + 1 : d, o.Length - 1));
				Value wanted = r.Argument(at, n, 0);

				if (!r.Work(o.Length >> 2))
					return false;

				while (k >= 0 && !Value.StrictEquals(ref o.Items[k], ref wanted))
					k--;

				r.Stack[to].SetNumber(Math.Max(k, -1));
				return true;
			});
			Reading("join", 1, (r, at, n, to) =>
			{
				string separator = ",", text;
				return (n == 0 || r.Stack[at + 1].IsUndefined || r.ToText(ref r.Stack[at + 1], out separator)) && r.JoinItems((JsArray)r.Stack[at].Object, separator, out text) && r.Return(to, Value.Of(text));
			});
			Method(ArrayProto, "toString", 0, (r, at, n, to) => r.ArrayText(at, to));

			// Copies with one thing changed.
			Copying("toReversed", 0, (r, at, n, to) => { var o = (JsArray)r.Stack[at].Object; Array.Reverse(o.Items, 0, o.Length); return r.Return(to, r.Stack[at]); });
			Copying("toSorted", 1, (r, at, n, to) => r.Sort(at, n) && r.Return(to, r.Stack[at]));
			Copying("toSpliced", 2, (r, at, n, to) => { Value o = r.Stack[at]; return Splice(r, at, n, to) && r.Return(to, o); });
			Copying("with", 2, (r, at, n, to) =>
			{
				var o = (JsArray)r.Stack[at].Object;
				double d;

				if (!r.WholeArgument(at, n, 0, out d))
					return false;

				d = d < 0 ? d + o.Length : d;

				if (d < 0 || d >= o.Length)
					return r.Fail("RangeError", "Invalid index : " + r.TextOf(r.Argument(at, n, 0)));

				o.Items[(int)d] = r.Argument(at, n, 1);
				return r.Return(to, r.Stack[at]);
			});
		}

		// ---- `this` ----

		void Callback(string name, Walk walk) { Method(ArrayProto, name, 1, (r, at, n, to) => r.Each(at, n, to, walk)); }

		// A method for whose code Stack[at] is a JsArray.
		JsFunction Reading(string name, int length, Native f)
		{
			return Method(ArrayProto, name, length, (r, at, n, to) => (r.Stack[at].IsArray && !r.HasProtoItems((JsArray)r.Stack[at].Object) || r.Snapshot(at, false)) && f(r, at, n, to));
		}

		// The same, and the code changes it.
		void Changing(string name, int length, Native f)
		{
			Method(ArrayProto, name, length, (r, at, n, to) => r.Stack[at].IsArray ? f(r, at, n, to) : r.ChangeLike(f, at, n, to));
		}

		// The same with a new array that has undefined for each hole.
		void Copying(string name, int length, Native f)
		{
			Method(ArrayProto, name, length, (r, at, n, to) =>
			{
				if (!r.Snapshot(at, true))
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
			for (JsObject p = o.Shape.Proto; p != null; p = p.Shape.Proto)
				if (ElementsOf(p) != null)
					return true;

			return false;
		}

		// How many items `this` has: an integer, of an array or of what is like one.
		bool LengthOf(int at, out double length)
		{
			length = 0;
			ref Value v = ref Stack[at];

			if (v.IsArray || v.IsText)
			{
				length = v.IsArray ? ((JsArray)v.Object).Length : Rope.LengthOf(v.Object);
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

		// Stack[at], an array or like one, as a new array of the same items and holes.
		bool Snapshot(int at, bool always)
		{
			double length;
			int c, top = m_NativeTop;
			JsArray items;

			if (always && Stack[at].IsArray && !HasProtoItems((JsArray)Stack[at].Object))
			{
				var o = (JsArray)Stack[at].Object;
				return Part(o, 0, o.Length, out items) && Return(at, Value.Of(items));
			}

			if (!LengthOf(at, out length) || !Holes(length, out items) || !Reserve(2, out c))
				return false;

			Stack[c].SetObject(Tag.Array, items);

			for (int k = 0; k < items.Length; k++)
			{
				bool there;

				if (!ReadAt(at, k, c + 1, out there) || !Work(1))
					return false;

				if (there)
					items.Items[k].Set(ref Stack[c + 1]);
			}

			m_NativeTop = top;
			Stack[at].SetObject(Tag.Array, items);
			return true;
		}

		// push and pop as the standard writes them, for a proxy, something that is like an array, or one with odd elements.
		bool PushLike(int at, int n, int to)
		{
			double length;
			JsObject o;
			int c;

			if (!ToObject(Stack[at], out o) || !Reserve(1, out c))
				return false;

			Stack[at] = Value.Of(o);

			if (!GetLength(at, NameLength, c, out length))
				return false;

			if (length + n > 9007199254740991)
				return FailType("Pushing " + n + " elements on an array-like of length " + NumberText(length) + " is disallowed by ECMA-262");

			for (int k = 1; k <= n; k++)
			{
				Value self = Stack[at], key = Value.Of(length++);

				if (!Work(4) || !WriteElement(ref self, ref key, ref Stack[at + k]))
					return false;
			}

			Value own = Stack[at], after = Value.Of(length);
			return Put(ref own, NameLength, ref after) && Return(to, after);
		}

		bool PopLike(int at, int to)
		{
			double length;
			JsObject o;
			int c;

			if (!ToObject(Stack[at], out o) || !Reserve(2, out c))
				return false;

			Stack[at] = Value.Of(o);

			if (!GetLength(at, NameLength, c, out length))
				return false;

			Value self = Stack[at], after = Value.Of(Math.Max(length - 1, 0)), key = after;

			Stack[c].SetEmpty(Tag.Undefined);

			if (length > 0 && (!ReadElement(ref self, ref key, c) || !DeleteElement(ref self, ref key, c + 1)))
				return false;

			return Put(ref self, NameLength, ref after) && Return(to, Stack[c]);
		}

		// A method that changes arrays, for something that is like one: on a copy, which is written back.
		bool ChangeLike(Native f, int at, int count, int to)
		{
			int c;

			if (Stack[at].IsText)
				return FailType("Cannot assign to read only property '0' of object '[object String]'");

			if (!Reserve(3, out c))
				return false;

			Stack[c].Set(ref Stack[at]);

			if (!Snapshot(at, false))
				return false;

			Value copy = Stack[at];
			var o = (JsArray)copy.Object;
			int before = o.Length;

			if (!f(this, at, count, c + 1))
				return false;

			for (int k = 0; k < Math.Max(before, o.Length); k++)
			{
				Value key = Value.Of((double)k), self = Stack[c];

				if (!Work(4) || !(k < o.Length && !o.Items[k].IsHole ? WriteElement(ref self, ref key, ref o.Items[k]) : DeleteElement(ref self, ref key, c + 2)))
					return false;
			}

			Value own = Stack[c], length = Value.Of((double)o.Length);
			return Put(ref own, NameLength, ref length) && Return(to, ReferenceEquals(Stack[c + 1].Object, o) ? Stack[c] : Stack[c + 1]);
		}

		// Stack[to] = this[k]; there: whether it has such an item.
		bool ReadAt(int at, double k, int to, out bool there)
		{
			if (Stack[at].IsArray)
			{
				var o = (JsArray)Stack[at].Object;
				there = k < o.Length && !o.Items[(int)k].IsHole;

				if (there)
				{
					Stack[to].Set(ref o.Items[(int)k]);
					return true;
				}

				Stack[to].SetEmpty(Tag.Undefined);

				if (!HasProtoItems(o))
					return true;
			}

			Value key = Value.Of(k), self = Stack[at];
			there = self.IsText;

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
			return Reserve(1, out c) && Return(c, Value.Of(o));
		}

		bool NewArray(int at, int count, int to)
		{
			JsArray o;

			if (count != 1 || !Stack[at + 1].IsNumber)
				return CopyOf(at + 1, count, out o) && Return(to, Value.Of(o));

			double length = Stack[at + 1].Number;

			if (!(length >= 0) || length != Math.Floor(length) || length > uint.MaxValue)
				return Fail("RangeError", "Invalid array length");

			return Holes(length, out o) && Return(to, Value.Of(o));
		}

		// result as what `this` makes of itself: an object of its class if it is a subclass of Array, made with new Class(argument), or new Class() if that is negative.
		bool Give(int at, JsArray result, int argument, bool setsLength, int to)
		{
			int c;

			if (!Stack[at].IsArray)
				return Return(to, Value.Of(result));

			if (!Hold(result) || !Reserve(1, out c) || !Get(ref Stack[at], NameConstructor, c))
				return false;

			if (Stack[c].HasProperties && Stack[c].Object != m_Array)
			{
				Value own = Stack[c];

				if (!Get(ref own, SymbolSpecies, c))
					return false;

				if (Stack[c].Is(Tag.Null))
					Stack[c].SetEmpty(Tag.Undefined);
			}

			if (Stack[c].IsUndefined)
				return Return(to, Value.Of(result));

			if (!Stack[c].IsFunction || !((JsFunction)Stack[c].Object).IsConstructor)
				return FailType("object.constructor[Symbol.species] is not a constructor");

			return GiveTo(Stack[c], result, argument, setsLength, to);
		}

		bool GiveTo(Value constructor, JsArray result, int argument, bool setsLength, int to)
		{
			int c;

			if (ReferenceEquals(constructor.Object, m_Array) || !constructor.IsFunction || !((JsFunction)constructor.Object).IsConstructor)
				return Return(to, Value.Of(result));

			if (!Hold(result) || !Reserve(2, out c))
				return false;

			Stack[c + 1].SetNumber(argument);

			if (!Construct((JsFunction)constructor.Object, c, argument < 0 ? 0 : 1, c))
				return false;

			JsObject o = ObjectOf(ref Stack[c]);

			for (int k = 0; k < result.Length; k++)
			{
				Value key = Value.Of((double)k);

				if (!Work(2) || !result.Items[k].IsHole && !DefineElement(o, ref key, ref result.Items[k]))
					return false;
			}

			Value made = Stack[c], length = Value.Of((double)result.Length);
			return (!setsLength || Put(ref made, NameLength, ref length)) && Return(to, made);
		}

		// Array.from: what for-of takes, or else what is like an array.
		static bool ArrayFrom(Runtime r, int at, int count, int to)
		{
			JsFunction f = null;
			JsArray items = r.MakeArray(new Value[0], 0);
			double length = double.PositiveInfinity;
			int c;
			Value source = r.Argument(at, count, 0), self = r.Argument(at, count, 2);

			if (source.IsNullish)
				return r.FailType((source.IsUndefined ? "undefined" : "object null") + " is not iterable (cannot read property Symbol(Symbol.iterator))");

			// The iterator or the source, the result, and the registers of the call.
			if (count > 1 && !r.Stack[at + 2].IsUndefined && !r.FunctionArgument(at, count, 1, out f) || !r.Reserve(6, out c) || !r.Get(ref source, r.SymbolIterator, c))
				return false;

			bool iterates = !r.Stack[c].IsNullish;
			r.Stack[c].Set(ref source);
			r.Stack[c + 2].SetObject(Tag.Array, items);

			if (iterates ? !r.OpenIterator(c) : !r.LengthOf(c, out length))
				return false;

			for (double k = 0; k < length; k++)
			{
				bool there;
				int step = iterates ? r.StepIterator(c, c + 4) : r.ReadAt(c, k, c + 4, out there) ? 1 : -1;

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

				if (!ok || !r.SetItem(items, items.Length, ref r.Stack[c + 4]) || !r.Work(1))
					return iterates ? r.CloseIterator(c, true) : false;
			}

			return r.GiveTo(r.Stack[at], items, iterates ? -1 : items.Length, true, to);
		}

		// ---- a function for each item ----

		bool Each(int at, int count, int to, Walk walk)
		{
			JsFunction f;
			double length;
			JsArray result = null;
			int c, kept = 0;

			if (!LengthOf(at, out length) || !FunctionArgument(at, count, 0, out f))
				return false;

			Value self = Argument(at, count, 1);

			if (walk == Walk.Map ? !Holes(length, out result) : !Room(walk == Walk.FlatMap || walk == Walk.Filter ? JsArray.Bytes : 0))
				return false;

			if (walk == Walk.FlatMap || walk == Walk.Filter)
				result = MakeArray(new Value[0], 0);

			// The result, the item, and the registers of the call.
			if (!Reserve(6, out c))
				return false;

			if (result != null)
				Stack[c].SetObject(Tag.Array, result);

			bool looksAtHoles = walk >= Walk.Find, back = walk >= Walk.FindLast;
			int call = c + 2;

			for (double i = 0; i < length; i++)
			{
				double k = back ? length - 1 - i : i;
				bool there;

				if (!ReadAt(at, k, call + 1, out there) || !Work(1))
					return false;

				if (!there && !looksAtHoles)
					continue;

				if (walk >= Walk.Filter)
					Stack[c + 1].Set(ref Stack[call + 1]); // the function can change its parameter

				Stack[call].Set(ref self);
				Stack[call + 2].SetNumber(k);
				Stack[call + 3].Set(ref Stack[at]);

				if (!Call(f, call, 3, call))
					return false;

				switch (walk)
				{
					case Walk.ForEach:
						break;
					case Walk.Map:
						result.Items[(int)k].Set(ref Stack[call]);
						break;
					case Walk.FlatMap:
						if (Stack[call].IsArray ? !Flatten((JsArray)Stack[call].Object, 0, result, 0) : !SetItem(result, result.Length, ref Stack[call]))
							return false;

						break;
					case Walk.Filter:
						if (Stack[call].Truthy && !SetItem(result, kept++, ref Stack[c + 1]))
							return false;

						break;
					case Walk.Some:
					case Walk.Every:
						if (Stack[call].Truthy == (walk == Walk.Some))
							return Return(to, Value.Of(walk == Walk.Some));

						break;
					default:
						if (Stack[call].Truthy)
							return Return(to, walk == Walk.Find || walk == Walk.FindLast ? Stack[c + 1] : Value.Of(k));

						break;
				}
			}

			if (result != null)
				return Give(at, result, walk == Walk.Map ? result.Length : 0, false, to);

			return Return(to, walk == Walk.Some || walk == Walk.Every ? Value.Of(walk == Walk.Every) : walk == Walk.FindIndex || walk == Walk.FindLastIndex ? Value.Of(-1.0) : Value.Undefined);
		}

		bool Reduce(int at, int count, int to, bool back)
		{
			JsFunction f;
			double length;
			int c;

			if (!LengthOf(at, out length) || !FunctionArgument(at, count, 0, out f) || !Reserve(6, out c))
				return false;

			// The result so far, and the registers of the call.
			bool has = count > 1;
			int call = c + 1;

			if (has)
				Stack[c].Set(ref Stack[at + 2]);

			for (double i = 0; i < length; i++)
			{
				double k = back ? length - 1 - i : i;
				bool there;

				if (!ReadAt(at, k, call + 2, out there) || !Work(1))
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
				Stack[call + 3].SetNumber(k);
				Stack[call + 4].Set(ref Stack[at]);

				if (!Call(f, call, 4, c))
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

			// The arguments can have taken items away.
			Value before = Value.Of((double)length);

			if (o.Length != length && !r.SetLength(o, ref before))
				return false;

			return r.Part(o, from, count, out gone) && r.Give(at, gone, count, true, to) && r.PutIn(o, from, count, at + 3, Math.Max(0, n - 2));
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
			JsArray result = r.MakeArray(new Value[0], 0);
			int c;

			if (r.Stack[at].IsNullish)
				return r.FailType("Array.prototype.concat called on null or undefined");

			if (!r.Room(JsArray.Bytes) || !r.Reserve(2, out c))
				return false;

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
					if (!r.SetItem(result, result.Length, ref item))
						return false;

					continue;
				}

				r.Stack[c + 1].Set(ref item);

				if ((!item.IsArray || r.HasProtoItems((JsArray)item.Object)) && !r.Snapshot(c + 1, false) || !r.Append(result, (JsArray)r.Stack[c + 1].Object))
					return false;
			}

			return r.Give(at, result, 0, true, to);
		}

		// All items of an array and its holes at the end of another one.
		bool Append(JsArray to, JsArray from)
		{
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

		bool Flatten(JsArray from, double depth, JsArray to, int nested)
		{
			if (nested > MostNested)
				return Fail("RangeError", "Maximum call stack size exceeded");

			if (!Work(from.Length + 1))
				return false;

			for (int k = 0; k < from.Length; k++)
			{
				ref Value item = ref from.Items[k];

				if (!item.IsHole && !(item.IsArray && depth >= 1 ? Flatten((JsArray)item.Object, depth - 1, to, nested + 1) : SetItem(to, to.Length, ref item)))
					return false;
			}

			return true;
		}

		// ---- looking for something ----

		bool Look(int at, int n, int to, bool includes)
		{
			var o = (JsArray)Stack[at].Object;
			int length = o.Length, k;

			if (!PlaceArgument(at, n, 1, 0, length, true, out k) || !Work(length - k >> 2))
				return false;

			Value wanted = Argument(at, n, 0);
			bool nan = includes && wanted.IsNumber && double.IsNaN(wanted.Number), nothing = includes && wanted.IsUndefined;
			int found = -1;

			for (; k < o.Length && found < 0; k++)
			{
				ref Value item = ref o.Items[k];

				if (Value.StrictEquals(ref item, ref wanted) || nothing && item.IsHole || nan && item.IsNumber && double.IsNaN(item.Number))
					found = k;
			}

			// An argument took the last ones away.
			if (found < 0 && nothing && o.Length < length)
				found = o.Length;

			return Return(to, includes ? Value.Of(found >= 0) : Value.Of((double)found));
		}

		// ---- texts ----

		bool ArrayText(int at, int to)
		{
			int c;

			if (!Reserve(1, out c) || !Get(ref Stack[at], NameOf("join", true), c))
				return false;

			if (Stack[c].IsFunction)
				return Call((JsFunction)Stack[c].Object, at, 0, to);

			return Return(to, Value.Of(Stack[at].IsArray ? "[object Array]" : "[object Object]"));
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
				Value item = Item(o, k);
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

		// ---- sort ----

		// Sorts the array at Stack[at]: what is undefined after everything else, holes at the end. Two lists of places are merged, so nothing gets lost whatever the
		// function says, and equal ones stay in their order.
		bool Sort(int at, int count)
		{
			JsFunction f = null;
			Value by = Argument(at, count, 0);
			var o = (JsArray)Stack[at].Object;
			int c, length = o.Length, there = 0, nothing = 0;

			if (!by.IsUndefined)
			{
				if (!by.IsFunction)
					return FailType("The comparison function must be either a function or undefined: " + TextOf(by));

				f = (JsFunction)by.Object;
			}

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

					if (!ToText(ref item, out texts[k]) || !Room(item.IsText ? 0 : 24 + 2 * texts[k].Length) || !Work(1))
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

			for (int k = 0; k < there + nothing; k++)
			{
				Value item = k < there ? items[order[k]] : Value.Undefined;

				if (!SetItem(o, k, ref item))
					return false;
			}

			for (int k = there + nothing; k < Math.Min(length, o.Length); k++)
				o.Items[k].SetEmpty(Tag.Hole);

			return true;
		}

		// Whether item a belongs after item b. The function is asked about b and a, as V8 does: some give only a truth, which is wrong, but should be the same wrong here.
		bool IsAfter(JsFunction f, Value[] items, string[] texts, int a, int b, int call, out bool after)
		{
			after = false;

			if (!Work(1))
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
