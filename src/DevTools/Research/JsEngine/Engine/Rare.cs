using System;
using System.Collections.Generic;

namespace JsEngine
{
	// The instructions that do not need to be in the loop.
	sealed partial class Runtime
	{
		// Room for count values after everything that is in use.
		bool Spare(int count, out int at)
		{
			at = Top();
			return at + count <= Stack.Length || Grow(at + count);
		}

		// On: the next instruction; Wrong: an error; To: another frame goes on; Out: the frame that C# called has ended.
		enum Went { On, Wrong, To, Out }

		Went Outside(ref Instr i, FunctionCode function, int bp, int pc)
		{
			if (i.Op == Op.HandOver)
				return HandOverItems(bp + i.B, i.C) ? Went.To : Went.On;

			if (i.Op > Op.AsyncFail)
				return Rare(ref i, function, bp) ? Went.On : Went.Wrong;

			// Those that leave the function.
			m_Frames[m_FrameCount - 1].Pc = pc;

			if (!Suspend(ref i, function, bp))
				return Went.Wrong;

			ref Frame frame = ref m_Frames[--m_FrameCount];

			if (frame.FromHost)
				return Went.Out;

			Stack[m_Frames[m_FrameCount - 1].Base + frame.Result].Set(ref m_Result);
			return Went.To;
		}

		bool Rare(ref Instr i, FunctionCode function, int bp)
		{
			int a = bp + i.A;
			JsFunction self = m_Frames[m_FrameCount - 1].Function;
			// B or C can be the number of a name instead, beyond the end of the stack.
			Value b = i.B < 0 ? function.K[~i.B] : bp + i.B < Stack.Length ? Stack[bp + i.B] : default(Value), c = i.C < 0 ? function.K[~i.C] : bp + i.C < Stack.Length ? Stack[bp + i.C] : default(Value);

			switch (i.Op)
			{
				case Op.SloppyThis:
					if (Stack[bp].IsNullish)
						Stack[bp].SetObject(Tag.Object, Global);

					return true;
				case Op.Callee:
					return Return(a, Value.Of(self));
				case Op.CheckThis:
					return !Stack[bp].IsHole || Fail("ReferenceError", "Must call super constructor in derived class before accessing 'this' or returning from derived constructor");
				case Op.SetHome:
					((JsFunction)Stack[a].Object).Home = ObjectOf(ref b);
					return true;
				case Op.SuperConstructor:
					return Return(a, ValueOf((i.N != 0 ? (JsFunction)b.Object : self).Shape.Proto));
				case Op.GetNewTarget:
					{
						ref Frame frame = ref m_Frames[m_FrameCount - 1];
						return Return(a, frame.Constructs ? Value.Of(frame.NewTarget) : Value.Undefined);
					}
				case Op.GetSuper:
					{
						int at;
						Name name;

						if (!KeyOf(ref c, false, out at, out name))
							return false;

						return GetFrom(self.Home.Shape.Proto, b, at >= 0 ? NameOf(NumberText(at), false) : name, a);
					}
				case Op.GetGlobalOr:
					{
						Name name = function.Names[i.C];
						bool found = m_ScriptVariables.ContainsKey(name.Text);

						for (JsObject o = Global; o != null && !found; o = o.Shape.Proto)
							found = o.Shape.Find(name) >= 0;

						return found ? ReadGlobal(ref function.Caches[i.C], name, a) : Return(a, Value.Undefined);
					}
				case Op.DeclareGlobal:
					{
						Name name = function.Names[i.B];
						int slot = Global.Shape.Find(name);

						if (i.N == 0)
						{
							if (slot < 0)
							{
								if (Global.IsClosed)
									return FailType("Cannot declare global variable '" + name + "'");

								AddProperty(Global, name, function.Eval ? Flags.All : Flags.Writable | Flags.Enumerable, Value.Undefined);
							}

							return true;
						}

						Flags flags = slot >= 0 ? Global.Shape.FlagsOf(slot) : Flags.All;

						if (slot < 0 && Global.IsClosed || slot >= 0 && (flags & Flags.Configurable) == 0 && (flags & (Flags.Accessor | Flags.Writable | Flags.Enumerable)) != (Flags.Writable | Flags.Enumerable))
							return FailType("Cannot declare global function '" + name + "'");

						if ((flags & Flags.Configurable) != 0)
							flags = function.Eval ? Flags.All : Flags.Writable | Flags.Enumerable;

						Define(Global, name, flags, c);
						return true;
					}
				case Op.SetThis:
					{
						// 0: R(0); 1: also the cell R(C), for arrow functions; 2: in such an arrow, the variable C of the closure.
						Cell cell = i.N == 0 ? null : i.N == 1 ? (Cell)c.Object : self.Cells[i.C];

						if (cell != null ? !cell.Value.IsHole : !Stack[bp].IsHole)
							return Fail("ReferenceError", "Super constructor may only be called once");

						if (cell != null)
							cell.Value.Set(ref b);

						return i.N == 2 || Return(bp, b);
					}
				case Op.ThisBack:
					Stack[bp].Set(ref ((Cell)b.Object).Value);
					return true;
				case Op.AsyncDelegate:
					return DelegateAsync(a, bp + i.B);
				case Op.AsyncDelegated:
					return DelegatedAsync(a, bp + i.B);
				case Op.DefineElem:
					return DefineElement(ObjectOf(ref Stack[a]), ref b, ref c);
				case Op.Method:
					{
						JsObject target = ObjectOf(ref Stack[a]);
						var f = (JsFunction)c.Object;
						int at;
						Name name;

						if ((i.N & 12) == 0)
							target = (JsObject)target.Slot(target.Shape.Find(NamePrototype)).Object;

						if (!KeyOf(ref b, true, out at, out name))
							return false;

						if (at >= 0)
						{
							Flags flags, enumerable = (i.N & 8) != 0 ? Flags.Enumerable : Flags.None;
							Value found;
							f.Home = target;

							if (string.IsNullOrEmpty(f.Name))
								f.Name = NumberText(at);

							if ((i.N & 3) == 0)
								return DefineOwn(target, at, null, Flags.Writable | Flags.Configurable | enumerable, c);

							bool before = GetOwn(target, at, null, out flags, out found) && (flags & Flags.Accessor) != 0;
							var pair = new Accessor { Getter = before ? ((Accessor)found.Object).Getter : null, Setter = before ? ((Accessor)found.Object).Setter : null };

							if ((MemberKind)(i.N & 3) == MemberKind.Getter)
								pair.Getter = f;
							else
								pair.Setter = f;

							Charge(32);
							return DefineOwn(target, at, null, Flags.Configurable | Flags.Accessor | enumerable, Value.Of(Tag.Literal, pair));
						}

						if (string.IsNullOrEmpty(f.Name))
							f.Name = name.Text ?? "[" + name.Description + "]";

						AddMethod(target, name, f, (MemberKind)(i.N & 3), (i.N & 8) != 0 ? Flags.Enumerable : Flags.None);
						return true;
					}
				case Op.SetProto:
					return !b.HasProperties && !b.Is(Tag.Null) || SetPrototype(ObjectOf(ref Stack[a]), ObjectOf(ref b));
				case Op.CopyProperties:
					return CopyProperties(ObjectOf(ref Stack[a]), b, null);
				case Op.RestProperties:
					{
						var but = new HashSet<object>();
						int at;
						Name name;

						for (int k = 0; k < i.N; k++)
						{
							if (!KeyOf(ref Stack[bp + i.C + k], true, out at, out name))
								return false;

							but.Add(at >= 0 ? NameOf(NumberText(at), true) : name);
						}

						Charge(PlainObject.Bytes);
						var rest = new PlainObject(ObjectShape);
						Stack[a].SetObject(Tag.Object, rest);
						return CopyProperties(rest, b, but);
					}
				case Op.CheckObject:
					return !Stack[a].IsNullish || FailType("Cannot destructure '" + TextOf(Stack[a]) + "' as it is " + TextOf(Stack[a]) + ".");
				case Op.IteratorNext:
					{
						int step = StepIterator(a, bp + i.B);

						if (step == 0)
							Stack[bp + i.B].SetEmpty(Tag.Undefined);

						return step >= 0;
					}
				case Op.IteratorRest:
					return RestOf(a, bp + i.B);
				case Op.IteratorClose:
					if (i.N == 0)
						return CloseIterator(a, false);

					Error = b;
					m_IsNew = false;
					return CloseIterator(a, true);
				case Op.StartAsync:
					Stack[bp + function.Generator].SetObject(Tag.Literal, new Generator { Function = self, State = GeneratorState.Running, Promise = NewPromise() });
					return true;
				case Op.Delegate:
					return Delegate(a, bp + i.B);
				case Op.AsyncOpen:
					return OpenAsync(a);
				case Op.AsyncNext:
					return NextAsync(a, bp + i.B);
				case Op.AsyncValue:
					return ValueAsync(a, bp + i.B);
				case Op.AsyncClose:
					return CloseAsync(a, bp + i.B);
				case Op.KeysIn:
					return KeysIn(a);
				case Op.AddList:
					{
						var list = (JsArray)Stack[a].Object;

						if (!ToList(bp + i.B))
							return false;

						var from = (JsArray)Stack[bp + i.B].Object;
						int count = from.Length;

						for (int k = 0; k < count; k++)
							if (!SetItem(list, list.Length, ref Item(from, k)))
								return false;

						return Work(count >> 2);
					}
				case Op.Import:
					{
						string specifier;

						if (!ToText(ref b, out specifier))
						{
							if (m_Stopped)
								return false;

							JsObject failed = NewPromise();
							RejectPromise(failed, Error);
							return Return(a, Value.Of(failed));
						}

						return Import(specifier, (string)c.Object, a);
					}
				default: // Op.Power
					return Arithmetic(11, ref b, ref c, a);
			}
		}

		bool DefineElement(JsObject o, ref Value key, ref Value value)
		{
			int at;
			Name name;

			if (!KeyOf(ref key, true, out at, out name))
				return false;

			return DefineOwn(o, at, name, Flags.All, value);
		}

		// The own names that Object.keys gives, as texts. seen: leave out what is in it, and put all names there.
		// all: also those that are not enumerable, and the length of an array: Object.getOwnPropertyNames.
		bool OwnKeys(JsObject o, List<Value> items, HashSet<string> seen, bool all = false)
		{
			JsArray elements = ElementsOf(o);
			int before = items.Count;
			List<int> places = null; // those that are not in Items

			var far = elements != null ? elements.Data as Dictionary<int, Value> : null;

			if (far != null)
				places = new List<int>(far.Keys);

			if (o.HasOdd)
			{
				places = places ?? new List<int>();

				for (int k = 0; k < o.Shape.Count; k++)
					if (o.Shape.KeyOf(k).Index >= 0)
					{
						if (all || (o.Shape.FlagsOf(k) & Flags.Enumerable) != 0)
							places.Add(o.Shape.KeyOf(k).Index);
						else if (seen != null)
							seen.Add(o.Shape.KeyOf(k).Text);
					}
			}

			if (places != null)
				places.Sort();

			int next = 0;

			for (int k = 0; elements != null && k < elements.Length; k++)
			{
				if ((k & 1023) == 0 && !Room(48 * Math.Min(1024, elements.Length - k)))
					return false;

				bool odd = places != null && next < places.Count && places[next] == k;

				if (odd)
					next++;

				if ((odd || !elements.Items[k].IsHole) && (seen == null || seen.Add(NumberText(k))))
					items.Add(Value.Of(NumberText(k)));
			}

			for (; places != null && next < places.Count; next++)
				if (seen == null || seen.Add(NumberText(places[next])))
					items.Add(Value.Of(NumberText(places[next])));

			if (all && o.Kind == ObjectKind.Array)
				items.Add(Value.Of(NameLength.Text));

			for (int k = 0; k < o.Shape.Count; k++)
			{
				Name name = o.Shape.KeyOf(k);

				if (name.Text != null && name.Index < 0 && (seen == null || seen.Add(name.Text)) && (all || (o.Shape.FlagsOf(k) & Flags.Enumerable) != 0))
					items.Add(Value.Of(name.Text));
			}

			Charge(16 * (items.Count - before));
			return Work(items.Count - before);
		}

		bool KeysIn(int at)
		{
			var items = new List<Value>();

			if (Stack[at].IsText)
			{
				int length = Rope.LengthOf(Stack[at].Object);

				if (!Room(48L * length) || !Work(length))
					return false;

				for (int k = 0; k < length; k++)
					items.Add(Value.Of(NumberText(k)));
			}
			else if (Stack[at].HasProperties)
			{
				var seen = new HashSet<string>();

				for (JsObject o = ObjectOf(ref Stack[at]); o != null; o = o.Shape.Proto)
					if (!OwnKeys(o, items, seen))
						return false;
			}

			return Return(at, Value.Of(MakeArray(items.ToArray(), items.Count)));
		}

		// The own enumerable properties of a value into another object, but for some names.
		bool CopyProperties(JsObject to, Value from, HashSet<object> but)
		{
			int at;

			if (from.IsText)
			{
				string s = Rope.TextOf(from.Object);

				if (!Room(JsArray.Bytes + 40L * s.Length) || !Work(s.Length))
					return false;

				var items = new Value[s.Length];

				for (int k = 0; k < items.Length; k++)
					items[k].SetObject(Tag.String, Character(s[k]));

				from = Value.Of(MakeArray(items, items.Length));
			}

			JsObject o = ObjectOf(ref from);

			if (o == null)
				return true;

			var keys = new List<Value>();

			if (!OwnKeys(o, keys, null))
				return false;

			// A symbol is a name here too.
			for (int k = 0; k < o.Shape.Count; k++)
				if (o.Shape.KeyOf(k).Text == null && !o.Shape.KeyOf(k).IsPrivate && (o.Shape.FlagsOf(k) & Flags.Enumerable) != 0)
					keys.Add(Value.Of(Tag.Symbol, o.Shape.KeyOf(k)));

			foreach (Value one in keys)
			{
				Value key = one;

				if (but != null && but.Contains(key.IsText ? NameOf((string)key.Object, true) : key.Object))
					continue;

				if (!Spare(1, out at) || !ReadElement(ref from, ref key, at) || !DefineElement(to, ref key, ref Stack[at]))
					return false;
			}

			return true;
		}
	}
}
