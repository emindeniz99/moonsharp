using System;
using System.Collections.Generic;

namespace JsEngine
{
	// What the library of the engine was before a script ran. The code of a package asks here: its instructions get other names, by which Runtime.ReadField comes to Read below, and the
	// globals as constants. The code of the game is as it was. What the engine itself asks while it works for a package is not covered: the iterator of an array, toString of an object.
	sealed class Originals
	{
		const string Mark = "original"; // Name.Description of the other names, compared as an object
		readonly Runtime R;
		readonly Dictionary<JsObject, PlainObject> m_Copies = new Dictionary<JsObject, PlainObject>(); // of objects with functions of the library
		readonly Dictionary<Name, Name> m_Twins = new Dictionary<Name, Name>();

		Originals(Runtime runtime) { R = runtime; }

		// One for a runtime. Each package that is added takes what other parts have brought since the last one.
		public static Originals Of(Runtime r)
		{
			var o = r.Originals as Originals;

			if (o == null)
			{
				r.Originals = o = new Originals(r);
				r.ReadOriginal = o.Read;
				r.OriginalMark = Mark;
			}

			o.Take(r.Global);
			return o;
		}

		public void Give(string name, Native native) { R.Define(m_Copies[R.Global], R.NameOf(name, true), Flags.Writable, R.MakeFunction(name, native)); }

		void Take(JsObject o)
		{
			if (o == null || m_Copies.ContainsKey(o))
				return;

			var function = o as JsFunction;

			// length and name alone: a function like most.
			if (function != null && o != R.FunctionProto && R.PropertiesOf(function).Shape.Count <= 2)
			{
				Take(R.Above(o));
				return;
			}

			var copy = new PlainObject(new Shape(null));
			m_Copies[o] = copy;

			// A shape for this object alone, so that a place in the code can remember it.
			if (!o.Shape.IsOwn)
				o.Shape = o.Shape.Copy();

			for (int k = 0; k < o.Shape.Count; k++)
			{
				Name name = o.Shape.KeyOf(k);
				Value v = o.Slot(k);
				R.Define(copy, name, o.Shape.FlagsOf(k), v);

				if (name.Text != null && !m_Twins.ContainsKey(name))
					m_Twins[name] = new Name(name.Text, Mark, name.Hash) { Brand = name };

				if ((o.Shape.FlagsOf(k) & Flags.Accessor) == 0 && v.HasProperties)
					Take((JsObject)v.Object);
			}

			Take(R.Above(o));
		}

		// ---- code ----

		public void PutInto(FunctionCode code)
		{
			var constants = new Rows<Value>(); // not a List: IL2CPP makes 10 KB of code for one of a struct
			PlainObject globals = m_Copies[R.Global];

			for (int k = 0; k < code.Code.Length; k++)
			{
				ref Instr i = ref code.Code[k];
				Name twin;

				if (i.Op == Op.GetField || i.Op == Op.Self)
				{
					if (m_Twins.TryGetValue(code.Names[i.C], out twin))
						code.Names[i.C] = twin;
				}
				else if (i.Op == Op.GetGlobal || i.Op == Op.GetGlobalOr)
				{
					int slot = globals.Shape.Find(code.Names[i.C]), at = code.K.Length + constants.Count;

					if (slot < 0 || (globals.Shape.FlagsOf(slot) & Flags.Accessor) != 0 || at > short.MaxValue)
						continue;

					constants.Add(globals.Slot(slot));
					i = new Instr { Op = Op.LoadK, A = i.A, B = (short)at };
				}
			}

			if (constants.Count > 0)
			{
				var all = new Value[code.K.Length + constants.Count];
				code.K.CopyTo(all, 0);
				Array.Copy(constants.Items, 0, all, code.K.Length, constants.Count);
				code.K = all;
			}

			foreach (FunctionCode inner in code.Functions)
				if (inner.Late != null) // it has no instructions before its first call
					inner.Late.File.Compiled = PutInto;
				else
					PutInto(inner);
		}

		// ---- reading ----

		// v.name as Runtime.ReadField does it, but an object of the library is as it was. The place remembers the copy as the holder, and the loop finds it there the next time.
		bool Read(ref Value v, ref PropertyCache c, Name twin, int to)
		{
			Name name = twin.Brand;

			if (R.IsRemembered(ref v, ref c))
				return R.CallGetter((Accessor)c.Holder.At(c.Slot).Object, v, to);

			JsObject start = R.StartOf(ref v, name, "read");

			if (start == null)
				return false;

			if (start.Shape == c.Shape && c.Epoch == R.Epoch && c.Slot >= 0)
			{
				R.Stack[to].Set(ref (c.Holder != null ? ref c.Holder.At(c.Slot) : ref start.Slot(c.Slot)));
				return true;
			}

			if (R.ReadLength(ref v, name, to))
				return true;

			for (JsObject o = start; o != null; o = R.Above(o))
			{
				PlainObject copy;
				int slot = m_Copies.TryGetValue(o, out copy) ? copy.Shape.Find(name) : -1;
				JsObject holder = slot >= 0 ? copy : o;

				if (slot < 0)
					slot = o.Shape.Find(name);

				if (slot < 0)
					continue;

				// Two functions can have the same shape and other values, so what start has itself is remembered as its own, or if nothing else has its shape.
				bool isKept = o == start ? holder == o || start.Shape.IsOwn : !start.Shape.IsOwn && holder is PlainObject;

				if ((holder.Shape.FlagsOf(slot) & Flags.Accessor) != 0)
				{
					if (isKept && o != start)
						Runtime.RememberAccessor(ref c, start.Shape, (PlainObject)holder, slot, R.Epoch);

					return R.CallGetter((Accessor)holder.Slot(slot).Object, v, to);
				}

				if (isKept)
					Runtime.Remember(ref c, start.Shape, holder == start ? null : (PlainObject)holder, slot, null, R.Epoch);

				R.Stack[to].Set(ref holder.Slot(slot));
				return true;
			}

			return R.Get(ref v, name, to); // nowhere, or behind a proxy
		}
	}
}
