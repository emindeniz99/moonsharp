using System;
using System.Collections.Generic;
using JsEngine.Parsing;

namespace JsEngine
{
	// A literal that is only numbers, texts and other such literals: a table of a game. It is one constant, and one instruction copies it, so its length does not
	// count for the code of the function.
	sealed class DataLiteral : IHeld
	{
		public Value[] Items; // a DataLiteral inside has the Tag.Literal
		public ObjectLiteral Object; // null for an array
		public int Count; // of all values, those inside too

		public const int Fewest = 32; // with less, separate instructions are as good

		public void Visit(MemoryMeter meter)
		{
			meter.Count(80 + (Object != null ? 100 + 8L * Items.Length : 0));
			meter.Add(Items, Items.Length);
		}
	}

	sealed partial class Compiler
	{
		Node m_NoData; // the last thing that is no data: no literal around it needs a look, or each level would look through all inside

		ObjectLiteral m_LastData;

		// The value of e when it is data, else null for what is none.
		bool IsData(Expression e, out Value v, ref int count)
		{
			var a = e as ArrayExpression;
			var o = e as ObjectExpression;
			count++;

			if (a == null && o == null)
			{
				if (IsConstant(e, out v))
					return true;

				m_NoData = e;
				return false;
			}

			v = Value.Undefined;

			if (m_NoData != null && e.Start <= m_NoData.Start && m_NoData.End <= e.End)
				return false;

			int before = count - 1;
			var d = new DataLiteral { Items = new Value[a != null ? a.Elements.Length : o.Properties.Length] };
			// The same names as in the last one, as far as it goes: a table has many of a kind.
			ObjectLiteral like = o != null && m_LastData != null && m_LastData.Keys.Length == o.Properties.Length ? m_LastData : null;
			HashSet<Name> names = null;
			Name[] keys = o == null || like != null ? null : new Name[o.Properties.Length];

			for (int k = 0; k < d.Items.Length; k++)
			{
				Expression one;

				if (a != null)
					one = a.Elements[k];
				else
				{
					var p = o.Properties[k] as Property;
					string key = p == null || p.Computed || p.PropertyKind != PropertyKind.Init || p.Method ? null : KeyText(p.Key);

					if (key == null || Runtime.IndexOf(key) >= 0 || key == "__proto__")
					{
						m_NoData = o.Properties[k];
						return false;
					}

					Name name = m_Runtime.NameOf(key, true);

					if (like != null && like.Keys[k] != name)
					{
						keys = new Name[like.Keys.Length];
						System.Array.Copy(like.Keys, keys, k);
						like = null;
					}

					if (like == null)
					{
						bool isNew = true;

						if (k < 16)
							for (int other = 0; other < k && isNew; other++)
								isNew = keys[other] != name;
						else
							isNew = (names = names ?? new HashSet<Name>(new ArraySegment<Name>(keys, 0, k), ByReference.Comparer)).Add(name);

						if (!isNew)
						{
							m_NoData = o.Properties[k];
							return false;
						}

						keys[k] = name;
					}

					one = p.Value as Expression;
				}

				if (one == null)
					d.Items[k].SetEmpty(Tag.Hole);
				else if (!IsData(one, out d.Items[k], ref count))
					return false;
			}

			if (o != null)
				d.Object = m_LastData = like ?? new ObjectLiteral { Keys = keys };

			d.Count = count - before;
			v = Value.Of(Tag.Literal, d);
			return true;
		}

		// A literal that is worth it as data, into `to`.
		bool Data(Expression e, int to)
		{
			Value v;
			int count = 0;

			// A value takes a character and a comma: what is shorter has too few, and nobody looks at it twice.
			if (e.End - e.Start < 2 * DataLiteral.Fewest || !IsData(e, out v, ref count) || count < DataLiteral.Fewest)
				return false;

			EmitData((DataLiteral)v.Object, to);
			return true;
		}

		void EmitData(DataLiteral d, int to)
		{
			m_K.Add(Value.Of(Tag.Literal, d));
			Emit(Op.Data, to, m_K.Count - 1, 0);
		}

		// The elements from k on that are data, as one array; null when they are few. next: the first one that is not.
		DataLiteral Run(Expression[] elements, int k, out int next)
		{
			var items = new Rows<Value>();
			int count = 1;

			for (next = k; next < elements.Length; next++)
			{
				Value v = Value.Of(Tag.Hole, null);
				int more = 0;

				if (elements[next] != null && !IsData(elements[next], out v, ref more))
					break;

				items.Add(v);
				count += more;
			}

			return items.Count < DataLiteral.Fewest ? null : new DataLiteral { Items = items.ToArray(), Count = count };
		}
	}

	sealed partial class Runtime
	{
		bool CopyData(DataLiteral d, int to)
		{
			return Room(40L * d.Count) && Work(d.Count) && Return(to, Copy(d));
		}

		// As deep as the parser lets a script nest.
		Value Copy(DataLiteral d)
		{
			if (d.Object == null)
			{
				var items = new Value[d.Items.Length];

				for (int k = 0; k < items.Length; k++)
					items[k] = d.Items[k].Is(Tag.Literal) ? Copy((DataLiteral)d.Items[k].Object) : d.Items[k];

				return Value.Of(MakeArray(items, items.Length));
			}

			var o = new PlainObject(d.Object.Shape ?? MakeLiteral(d.Object));
			o.Make(d.Items.Length);

			for (int k = 0; k < d.Items.Length; k++)
				o.At(k) = d.Items[k].Is(Tag.Literal) ? Copy((DataLiteral)d.Items[k].Object) : d.Items[k];

			return Value.Of(o);
		}
	}
}
