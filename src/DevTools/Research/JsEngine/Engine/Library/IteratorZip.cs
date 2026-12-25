using System;

namespace JsEngine
{
	// Iterator.concat, zip and zipKeyed.
	sealed partial class Runtime
	{
		enum ZipMode : byte { Shortest, Longest, Strict }

		sealed class ConcatIterator : Helper
		{
			public Value[] Items; // of each: the function that opens it, and itself
			Value m_Inner = Value.Undefined, m_Next = Value.Undefined;
			int m_At;

			protected override void End()
			{
				base.End();
				Items = Array.Empty<Value>();
				m_Inner = m_Next = Value.Undefined;
			}

			protected override int Advance(Runtime r, int c)
			{
				while (true)
				{
					if (m_Inner.IsUndefined)
					{
						if (m_At == Items.Length)
							return 0;

						if (!r.CallWith((JsFunction)Items[m_At].Object, Items[m_At + 1], 0, default(Value), c))
							return -1;

						if (!r.Stack[c].HasProperties)
							return r.FailType(r.ReceiverText(r.Stack[c]) + " is not an iterator") ? 1 : -1;

						if (!r.ReadNext(c))
							return -1;

						m_Inner.Set(ref r.Stack[c]);
						m_Next.Set(ref r.Stack[c + 1]);
						m_At += 2;
					}

					r.Stack[c].Set(ref m_Inner);
					r.Stack[c + 1].Set(ref m_Next);
					int step = r.StepIterator(c, c + 2);

					if (step != 0)
						return step;

					m_Inner = Value.Undefined;

					if (!r.Work(1))
						return -1;
				}
			}

			protected override bool CloseAll(Runtime r, int c)
			{
				r.Stack[c].Set(ref m_Inner);
				r.Stack[c + 1].Set(ref m_Next);
				End();
				return r.CloseIterator(c, false);
			}

			public override void Visit(MemoryMeter meter)
			{
				meter.Count(120 + 16 * Items.Length);
				meter.Add(Items, Items.Length);
				meter.Add(m_Inner.Object);
				meter.Add(m_Next.Object);
			}
		}

		sealed class ZipIterator : Helper
		{
			public JsArray Iterators, Padding, Keys; // Iterators: each with its next; undefined once it has ended. Keys: null for arrays
			public ZipMode Mode;
			int m_Count = -1, m_Open;

			protected override int Advance(Runtime r, int c)
			{
				if (m_Count < 0)
					m_Count = m_Open = Iterators.Length / 2;

				if (m_Count == 0)
					return 0;

				if (!r.Room(JsArray.Bytes + 16L * m_Count))
					return -1;

				JsArray results = r.MakeArray(new Value[m_Count], m_Count);
				r.Stack[c + 3] = Value.Of(results);

				for (int k = 0; k < m_Count; k++)
				{
					if (Iterators.Items[2 * k].IsUndefined)
					{
						results.Items[k].Set(ref Padding.Items[k]);
						continue;
					}

					int step = StepAt(r, c, k, false);

					if (step < 0)
						return CloseOpen(r, c, true) ? 1 : -1;

					if (step > 0)
					{
						results.Items[k].Set(ref r.Stack[c + 2]);
						continue;
					}

					if (Mode == ZipMode.Shortest)
						return CloseOpen(r, c, false) ? 0 : -1;

					if (Mode == ZipMode.Longest)
					{
						if (m_Open == 0)
							return 0;

						results.Items[k].Set(ref Padding.Items[k]);
						continue;
					}

					// All have to end in the same round: the others are only asked whether they do.
					for (int i = 1; k == 0 && i < m_Count; i++)
					{
						step = StepAt(r, c, i, true);

						if (step < 0)
							return CloseOpen(r, c, true) ? 1 : -1;

						if (step > 0)
							k = i;
					}

					if (k == 0)
						return 0;

					r.FailType("The iterators do not have the same length");
					return CloseOpen(r, c, true) ? 1 : -1;
				}

				r.Stack[c + 2] = r.Stack[c + 3];

				if (Keys == null)
					return r.Work(m_Count) ? 1 : -1;

				r.Charge(PlainObject.Bytes + 16 * m_Count);
				var made = new PlainObject(r.NewRoot(null));
				r.Stack[c + 2] = Value.Of(made);

				for (int k = 0; k < m_Count; k++)
					if (!r.CreateProperty(made, Keys.Items[k], results.Items[k]))
						return -1;

				return r.Work(4 * m_Count) ? 1 : -1;
			}

			int StepAt(Runtime r, int c, int k, bool isDropped)
			{
				r.Stack[c + 4].Set(ref Iterators.Items[2 * k]);
				r.Stack[c + 5].Set(ref Iterators.Items[2 * k + 1]);
				int step = r.StepIterator(c + 4, c + 2, false, isDropped);

				if (step <= 0)
					m_Open--;

				// The place in an array moves on.
				Iterators.Items[2 * k].Set(ref r.Stack[c + 4]);
				Iterators.Items[2 * k + 1].Set(ref r.Stack[c + 5]);
				return step;
			}

			bool CloseOpen(Runtime r, int c, bool failed) { return r.CloseIterators(Iterators, c + 4, failed); }

			protected override bool CloseAll(Runtime r, int c)
			{
				m_Count = 0;
				return r.CloseIterators(Iterators, c, false);
			}

			protected override void End()
			{
				base.End();
				m_Count = 0;
			}

			public override void Visit(MemoryMeter meter)
			{
				meter.Count(100);
				meter.Add(Iterators);
				meter.Add(Padding);
				meter.Add(Keys);
			}
		}

		// The last one first. failed: because of an error, which stays the error. False: there is one.
		bool CloseIterators(JsArray all, int c, bool failed)
		{
			bool ok = !failed;

			for (int k = all.Length - 2; k >= 0; k -= 2)
			{
				if (all.Items[k].IsUndefined)
					continue;

				Stack[c].Set(ref all.Items[k]);
				Stack[c + 1].Set(ref all.Items[k + 1]);
				all.Items[k] = Value.Undefined;
				ok = CloseIterator(c, !ok);
			}

			return ok;
		}

		void SetupIteratorZip()
		{
			Method(m_Iterator, "concat", 0, (r, at, n, to) =>
			{
				int c;

				if (!r.Reserve(1, out c) || !r.Room(160 + 32L * n))
					return false;

				var items = new Value[2 * n];

				for (int k = 0; k < n; k++)
				{
					Value item = r.Stack[at + 1 + k];

					if (!item.HasProperties)
						return r.FailType(r.TextOf(item) + " is not an object");

					if (!r.Get(ref item, r.SymbolIterator, c))
						return false;

					if (!r.Stack[c].IsFunction)
						return r.FailType(r.ReceiverText(item) + " is not iterable");

					items[2 * k] = r.Stack[c];
					items[2 * k + 1] = item;
				}

				return r.Return(to, r.MakeIterator(r.m_HelperProto, new ConcatIterator { Items = items }));
			});
			Method(m_Iterator, "zip", 1, (r, at, n, to) => r.Zip(at, n, to, false));
			Method(m_Iterator, "zipKeyed", 1, (r, at, n, to) => r.Zip(at, n, to, true));
		}

		bool Zip(int at, int n, int to, bool isKeyed)
		{
			Value all = Argument(at, n, 0), options = Argument(at, n, 1), padding = Value.Undefined;
			int c, mode;

			if (!all.HasProperties)
				return FailType(TextOf(all) + " is not an object");

			if (!IsOptions(options) || !Reserve(9, out c) || !StringOption(options, "mode", c, out mode, "shortest", "longest", "strict"))
				return false;

			if (mode == (int)ZipMode.Longest)
			{
				if (!Get(ref options, NameOf("padding", true), c))
					return false;

				padding = Stack[c];

				if (!padding.IsUndefined && !padding.HasProperties)
					return FailType("The padding is not an object");
			}

			// c: the iterators, c + 1: the padding, c + 2: the keys, c + 3: an iterator over one of them, c + 5: a value of it, c + 7: to close one.
			JsArray iterators = MakeArray(Array.Empty<Value>(), 0), fill = MakeArray(Array.Empty<Value>(), 0), keys = isKeyed ? MakeArray(Array.Empty<Value>(), 0) : null;
			Charge(3 * JsArray.Bytes + 100);
			Stack[c] = Value.Of(iterators);
			Stack[c + 1] = Value.Of(fill);

			if (isKeyed)
				Stack[c + 2] = Value.Of(keys);

			if (!(isKeyed ? OpenEach(all, iterators, keys, c + 3) : OpenAll(all, iterators, c + 3)))
				return false;

			int count = iterators.Length / 2, step = padding.IsUndefined ? 0 : 1;

			if (step > 0 && !isKeyed)
			{
				Stack[c + 3] = padding;

				if (!OpenIterator(c + 3))
					return CloseIterators(iterators, c + 7, true);
			}

			for (int k = 0; mode == (int)ZipMode.Longest && k < count; k++)
			{
				if (step > 0 && isKeyed && !ReadElement(ref padding, ref keys.Items[k], c + 5) || step > 0 && !isKeyed && (step = StepIterator(c + 3, c + 5)) < 0)
					return CloseIterators(iterators, c + 7, true);

				if (step == 0)
					Stack[c + 5].SetEmpty(Tag.Undefined);

				if (!SetItem(fill, k, ref Stack[c + 5]) || !Work(1))
					return false;
			}

			if (step > 0 && !isKeyed && !CloseIterator(c + 3, false))
				return CloseIterators(iterators, c + 7, true);

			return Return(to, MakeIterator(m_HelperProto, new ZipIterator { Iterators = iterators, Padding = fill, Keys = keys, Mode = (ZipMode)mode }));
		}

		// Iterators over what `all` gives. The registers: an iterator over it, a value, and two to close one.
		bool OpenAll(Value all, JsArray iterators, int c)
		{
			int step;
			Stack[c] = all;

			if (!OpenIterator(c))
				return false;

			while ((step = StepIterator(c, c + 2)) > 0)
				if (!OpenFlat(c + 2, false, "Iterator.zip"))
					return CloseIterators(iterators, c + 4, true) || CloseIterator(c, true);
				else if (!KeepIterator(iterators, c + 2))
					return false;

			return step == 0 || CloseIterators(iterators, c + 4, true);
		}

		bool OpenEach(Value all, JsArray iterators, JsArray keys, int c)
		{
			JsObject o = ObjectOf(ref all);
			var names = new Rows<Value>();

			if (!OwnKeysOf(o, names, true, true))
				return false;

			for (int k = 0; k < names.Count; k++)
			{
				Value key = names.Items[k];
				int place;
				Name name;
				Descriptor d;
				bool found;

				if (!KeyOf(ref key, true, out place, out name) || !FindOwn(o, place, name, out d, out found))
					return CloseIterators(iterators, c + 4, true);

				if (!found || (d.Flags & Flags.Enumerable) == 0)
					continue;

				if (!ReadElement(ref all, ref key, c + 2))
					return CloseIterators(iterators, c + 4, true);

				if (Stack[c + 2].IsUndefined)
					continue;

				if (!SetItem(keys, keys.Length, ref key))
					return false;

				if (!OpenFlat(c + 2, false, "Iterator.zipKeyed"))
					return CloseIterators(iterators, c + 4, true);

				if (!KeepIterator(iterators, c + 2))
					return false;
			}

			return true;
		}

		bool KeepIterator(JsArray iterators, int at) { return SetItem(iterators, iterators.Length, ref Stack[at]) && SetItem(iterators, iterators.Length, ref Stack[at + 1]) && Work(1); }

		// ---- the options of a call, for the functions of bytes too ----

		bool IsOptions(Value options) { return options.IsUndefined || options.HasProperties || FailType("The options are not an object"); }

		// which: the place among the allowed ones, 0 if there is none.
		bool StringOption(Value options, string name, int c, out int which, params string[] allowed)
		{
			which = 0;

			if (options.IsUndefined)
				return true;

			if (!Get(ref options, NameOf(name, true), c))
				return false;

			if (Stack[c].IsUndefined)
				return true;

			which = Stack[c].IsText ? Array.IndexOf(allowed, Rope.TextOf(Stack[c].Object)) : -1;
			return which >= 0 || FailType("The option " + name + " is not one of: " + string.Join(", ", allowed));
		}
	}
}
