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
			m_Pc = pc;

			if (i.Op == Op.HandOver)
				return HandOverItems(bp + i.B, i.C) ? Went.To : Went.On;

			if (i.Op > Op.AsyncFail)
				return Rare(ref i, function, bp) ? Went.On : Went.Wrong;

			// Those that leave the function.
			m_Frames[m_FrameCount - 1].Pc = pc;

			if (i.Op == Op.Trap)
			{
				int island = m_Debugger.Reached(function, pc);
				m_Frames[m_FrameCount - 1].Pc = island;
				return Went.To;
			}

			if (!Suspend(ref i, function, bp))
				return Went.Wrong;

			ref Frame frame = ref m_Frames[--m_FrameCount];

			if (frame.FromHost)
				return Went.Out;

			if (frame.Steps)
				return HasStepped(GeneratorIn(function, bp), frame.Result) ? Went.To : Went.Wrong;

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
					else if (!Stack[bp].HasProperties)
					{
						JsObject boxed;

						if (!ToObject(Stack[bp], out boxed))
							return false;

						Stack[bp] = Value.Of(boxed);
					}

					return true;
				case Op.Callee:
					return Return(a, self);
				case Op.Made:
					HeapRecorder.Made(ref Stack[a], i.B + (i.C << 15));
					return true;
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

						JsObject from = self.Home.Shape.Proto;

						if (!KeyOf(ref c, true, out at, out name))
							return false;

						if (from == null)
							return FailType("Cannot read properties of null (reading '" + KeyText(at, name) + "')");

						return at >= 0 ? GetKey(from, at, null, b, a) : GetFrom(from, b, name, a);
					}
				case Op.SetSuper:
					{
						int at;
						Name name;
						bool done;

						JsObject from = self.Home.Shape.Proto;

						if (!KeyOf(ref b, true, out at, out name))
							return false;

						if (from == null)
							return FailType("Cannot set properties of null (setting '" + KeyText(at, name) + "')");

						return SetWithReceiver(from, at, name, c, Stack[a], out done) && (done || Refuse("Cannot assign to read only property '" + KeyText(at, name) + "' of object"));
					}
				case Op.CheckResult:
					m_Leaves = !b.HasProperties && !b.IsUndefined;
					return !m_Leaves || FailType("Derived constructors may only return object or undefined");
				case Op.GetGlobalOr:
					{
						Name name = function.Names[i.C];
						bool found = m_ScriptVariables.ContainsKey(name.Text);

						if (!found && !HasGlobal(name, out found))
							return false;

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

						if (i.N == 2)
							return true;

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
					{
						int at;
						Name name;

						if (i.N == 1)
						{
							if (!KeyOf(ref b, true, out at, out name))
								return false;

							NameFunction((JsFunction)c.Object, at, name, "");
							b = at >= 0 ? Value.Of((double)at) : KeyValue(name);
						}

						return DefineElement(ObjectOf(ref Stack[a]), ref b, ref c);
					}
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

						// A method with a number as its name is found among the elements.
						if (at >= 0)
						{
							f.Home = target;
							NameFunction(f, at, null, s_Prefixes[i.N & 3]);
							bool isMethod = (i.N & 3) == (int)MemberKind.Method, isGetter = (i.N & 3) == (int)MemberKind.Getter, done;
							var d = new Descriptor { Flags = Flags.Configurable | (isMethod ? Flags.Writable : 0) | ((i.N & 8) != 0 ? Flags.Enumerable : 0) };
							d.Has = Parts.Configurable | Parts.Enumerable | (isMethod ? Parts.Writable | Parts.Value : isGetter ? Parts.Getter : Parts.Setter);
							d.Value = c;
							d.Getter = f;
							d.Setter = f;
							return DefineOwn(target, at, null, ref d, true, out done);
						}

						if (!CanDefine(target, name))
							return false;

						NameFunction(f, -1, name, s_Prefixes[i.N & 3]);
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
						int at, first = bp + i.C, count = i.N >= 0 ? i.N : Math.Min(function.FrameSize, (int)Stack[first++].Number);
						Name name;

						for (int k = 0; k < count; k++)
						{
							if (!KeyOf(ref Stack[first + k], true, out at, out name))
								return false;

							but.Add(at >= 0 ? NameOf(NumberText(at), true) : name);
						}

						Charge(PlainObject.Bytes);
						var rest = new PlainObject(ObjectShape);
						Stack[a].SetObject(Tag.Object, rest);
						return CopyProperties(rest, b, but);
					}
				case Op.CheckObject:
					return !Stack[a].IsNullish || NotTakenApart(ref Stack[a], null);
				case Op.IteratorNext:
					{
						int step = StepIterator(a, bp + i.B, false, i.C != 0);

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
				case Op.MakeArguments:
					{
						int first, count = ArgumentsAt(out first);
						Stack[a].SetObject(Tag.Object, ArgumentsOf(self, first, count));
						return true;
					}
				case Op.MapArguments:
					{
						var o = (JsArray)((PlainObject)Stack[a].Object).Data;
						int count = Math.Min(i.C, o.Length);

						if (count == 0)
							return true;

						Charge(80 * count);
						OddItems odd = MakeOdd(o);

						// Of two parameters with one name the last has the cell.
						for (int k = 0; k < count; k++)
						{
							var cell = Stack[bp + i.B + k].Object as Cell;

							if (cell == null || !Stack[bp + i.B + k].Is(Tag.Cell))
								continue;

							o.Items[k].SetEmpty(Tag.Hole);
							odd.Set(k, Flags.All, new Accessor { Cell = cell });
						}

						return true;
					}
				case Op.Brand:
					{
						JsObject o = ObjectOf(ref Stack[a]);
						Name brand = function.Names[i.B];

						if (o.Shape.Find(brand) >= 0)
							return FailType("Cannot initialize private methods of class " + (self.IsClass ? self.Name + " " : "") + "twice on the same object");

						if (o.IsClosed)
							return FailType("Cannot define private methods, object is not extensible");

						AddProperty(o, brand, Flags.None, ValueOf(self.Home));
						return true;
					}
				case Op.MemberClosure:
					Stack[a].SetObject(Tag.Function, MakeClosure(CodeFor(function.Functions[i.B], c.Object as Dictionary<Name, Name>), bp, self.Cells, self));
					return true;
				case Op.StartAsync:
					Stack[bp + function.Generator].SetObject(Tag.Literal, new Generator { Function = self.ForLater(), State = GeneratorState.Running, Promise = NewPromise() });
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
					return i.C == 0 ? CloseAsync(a, bp + i.B) : i.C == 3 ? Stack[a + 2].IsTrue || b.HasProperties || FailType("Iterator result " + TextOf(b) + " is not an object") : CloseRejected(a, i.C == 2 ? bp + i.B + 1 : -1);
				case Op.KeysIn:
					return KeysIn(a);
				case Op.Data:
					return CopyData((DataLiteral)function.K[i.B].Object, a);
				case Op.AddList:
					{
						var list = (JsArray)Stack[a].Object;

						if (i.N == 0 && !ToList(bp + i.B))
							return false;

						var from = (JsArray)Stack[bp + i.B].Object;
						int count = from.Length;

						// The holes of a literal stay holes; those of a list that was spread are undefined.
						for (int k = 0; k < count; k++)
							if (!SetItem(list, list.Length, ref i.N == 1 ? ref from.Items[k] : ref Item(from, k)))
								return false;

						return Work(count >> 2);
					}
				case Op.Import:
					{
						string specifier, type = null;

						if ((specifier = ToText(ref b)) == null || !TypeOf(ref Stack[bp + i.B + 1], out type))
						{
							if (m_Stopped)
								return false;

							JsObject failed = NewPromise();
							RejectPromise(failed, Error);
							return Return(a, failed);
						}

						// A file can be loaded under another name than the one that it was compiled with.
						return Import(specifier, type, function.From == null ? (string)c.Object : function.From.Importer, a, true);
					}
				case Op.Using:
					{
						if (i.N == 0)
						{
							Charge(PlainObject.Bytes + 100);
							return Return(a, new PlainObject(m_DisposerShape) { Data = new Disposer() });
						}

						var d = (Disposer)((PlainObject)Stack[a].Object).Data;

						if (i.N < 3)
							return AddDisposal(d, b, i.N == 2);

						AddError(d, b);
						return true;
					}
				case Op.FindName:
					return FindName(b, function.Names[i.C], a);
				case Op.GetHeld:
					return GetHeld(b, function.Names[i.C], i.N != 0, a);
				case Op.ToOperand:
					{
						Value simple = Stack[a];

						if (!simple.HasProperties && !(i.B != 0 && simple.Is(Tag.Symbol)))
							return true;

						string text = null;

						if (i.B != 0 ? (text = ToText(ref simple)) == null : !ToPrimitive(ref Stack[a], false, out simple, "default"))
							return false;

						return Return(a, i.B != 0 ? Value.Of(text) : simple);
					}
				case Op.SetHeld:
					return SetHeld(Stack[a], function.Names[i.B], c);
				case Op.HeldThis:
					return Return(a, b.IsObject && ((PlainObject)b.Object).Data is EvalVariables ? Value.Undefined : b);
				case Op.ToObject:
					{
						JsObject o;
						return ToObject(Stack[a], out o) && Return(a, ValueOf(o));
					}
				case Op.EvalVariables:
					Charge(PlainObject.Bytes);
					return Return(a, new PlainObject(NewRoot(null)) { Data = new EvalVariables() });
				case Op.DeclareIn:
					{
						JsObject o = ObjectOf(ref Stack[a]);

						// 2: only if it is not there
						if (i.N == 1 || o.Shape.Find(function.Names[i.B]) < 0)
							Define(o, function.Names[i.B], Flags.All, i.N != 0 ? c : Value.Undefined);

						return true;
					}
				case Op.IsEval:
					return Return(a, b.IsFunction && b.Object == m_Eval);
				case Op.DirectEval:
					return DirectEval(function.Sites[function.Code[m_Pc].A], bp, b, i.N != 0, i.B, bp + i.C, a);
				case Op.Site:
					return true;
				case Op.Steps:
					return Work(i.A);
				case Op.UsingEnd:
					return EndUsing(a, bp + i.B, bp + i.C);
				default: // Op.Power
					return Arithmetic(11, ref b, ref c, a);
			}
		}

		static readonly string[] s_Prefixes = { "", "get ", "set " };

		// What has no name gets that of its key. A class can have a static `name` already.
		void NameFunction(JsFunction f, int at, Name key, string prefix)
		{
			if (!string.IsNullOrEmpty(f.Name))
				return;

			string text = prefix + (at >= 0 ? NumberText(at) : key.Text ?? (key.Description != null ? "[" + key.Description + "]" : ""));
			int slot = f.Shape != null ? f.Shape.Find(NameName) : -1;

			if (slot >= 0 && (f.Shape.FlagsOf(slot) != Flags.Configurable || !f.Slot(slot).IsText))
				return;

			f.Name = text;

			if (slot >= 0)
				Define(f, NameName, Flags.Configurable, Value.Of(text));
		}

		bool DefineElement(JsObject o, ref Value key, ref Value value)
		{
			int at;
			Name name;

			if (!KeyOf(ref key, true, out at, out name))
				return false;

			// With an accessor at a place somewhere: one of a prototype must not get the value.
			if (m_HasProxy && ProxyOf(o) != null || at >= 0 && m_HasOdd)
			{
				bool done;
				var d = new Descriptor { Has = Parts.Value | (Parts)Flags.All, Flags = Flags.All, Value = value };
				return DefineOwn(o, at, name, ref d, true, out done);
			}

			if (at >= 0 && !(o.Kind == ObjectKind.View && at >= ((ElementView)o.Data).Length))
				return SetElement(o, at, ref value);

			if (o.Kind == ObjectKind.View && (at >= 0 || IsNumeral(name)))
				return FailType("Invalid typed array index");

			if (!CanDefine(o, name))
				return false;

			Define(o, name, Flags.All, value);
			return true;
		}

		// static ["prototype"] of a class is none.
		bool CanDefine(JsObject o, Name name)
		{
			int slot = o.Shape.Find(name);

			if (slot < 0)
				return !o.IsClosed || FailType("Cannot define property " + name + ", object is not extensible");

			return (o.Shape.FlagsOf(slot) & Flags.Configurable) != 0 || FailType(name == NamePrototype && o is JsFunction && ((JsFunction)o).IsClass ? "Classes may not have a static property named 'prototype'" : "Cannot redefine property: " + name);
		}

		// The slots of the names that are whole numbers too large for a place, the smallest first; null if there are none, as nearly always.
		List<int> FarNames(JsObject o)
		{
			List<int> far = null;

			for (int k = 0; m_Names.HasFar && k < o.Shape.Count; k++)
				if (Names.IsFar(o.Shape.KeyOf(k).Text))
					(far = far ?? new List<int>()).Add(k);

			if (far != null)
				far.Sort((x, y) => string.CompareOrdinal(o.Shape.KeyOf(x).Text, o.Shape.KeyOf(y).Text)); // as many digits each

			return far;
		}

		// The own names that Object.keys gives, as texts. seen: leave out what is in it, and put all names there.
		public bool OwnKeys(JsObject o, Rows<Value> items, HashSet<string> seen)
		{
			if (o.Data is NamespaceCells)
				foreach (KeyValuePair<Name, Cell> one in ((NamespaceCells)o.Data).Cells)
					if (!IsThere((NamespaceCells)o.Data, one.Key))
						return false;

			JsArray elements = ElementsOf(o);
			int before = items.Count, viewed = o.Kind == ObjectKind.View ? ((ElementView)o.Data).Length : 0;

			if (viewed > 0 && (!Room(48L * viewed) || !Work(viewed)))
				return false;

			for (int k = 0; k < viewed; k++)
				if (seen == null || seen.Add(NumberText(k)))
					items.Add(Value.Of(NumberText(k)));

			if (m_HasProxy && ProxyOf(o) != null)
				return EnumerableKeys(o, items, seen);

			var far = elements != null ? elements.Data as FarItems : null;

			for (int k = 0; elements != null && far == null && k < elements.Near; k++)
			{
				if ((k & 1023) == 0 && !Room(48 * Math.Min(1024, elements.Near - k)))
					return false;

				if ((!elements.Items[k].IsHole || elements.Odd != null && elements.Odd.AccessorAt(k) != null) && (seen == null || seen.Add(NumberText(k))) && (elements.Odd == null || (elements.Odd.FlagsOf(k) & Flags.Enumerable) != 0))
					items.Add(Value.Of(NumberText(k)));
			}

			if (far != null)
			{
				var places = new List<int>();

				if (!PlacesOf(o, places))
					return false;

				foreach (int place in places)
					if ((seen == null || seen.Add(NumberText(place))) && (elements.Odd == null || (elements.Odd.FlagsOf(place) & Flags.Enumerable) != 0))
						items.Add(Value.Of(NumberText(place)));
			}

			List<int> first = FarNames(o);

			for (int at = first != null ? -first.Count : 0; at < o.Shape.Count; at++)
			{
				int k = at < 0 ? first[first.Count + at] : at;
				string text = o.Shape.KeyOf(k).Text;

				if (at >= 0 && first != null && Names.IsFar(text))
					continue;

				if (text != null && (seen == null || seen.Add(text)) && (o.Shape.FlagsOf(k) & Flags.Enumerable) != 0)
					items.Add(Value.Of(text));
			}

			Charge(16 * (items.Count - before));
			return Work(items.Count - before);
		}

		// The same for a proxy.
		bool EnumerableKeys(JsObject o, Rows<Value> items, HashSet<string> seen)
		{
			var keys = new Rows<Value>();

			if (!OwnKeysOf(o, keys, true, false))
				return false;

			for (int k = 0; k < keys.Count; k++)
			{
				int place;
				Name name;
				Descriptor d;
				bool found;

				if (!KeyOf(ref keys.Items[k], true, out place, out name) || !FindOwn(o, place, name, out d, out found))
					return false;

				if (found && (seen == null || seen.Add((string)keys.Items[k].Object)) && (d.Flags & Flags.Enumerable) != 0)
					items.Add(keys.Items[k]);
			}

			return true;
		}

		JsObject m_QuietProto;
		int m_QuietEpoch;

		// Whether for-in finds nothing on the prototypes, as is usual: then no name can come twice.
		bool HasQuietProtos(JsObject o)
		{
			if (o.Shape == null || m_HasProxy)
				return false;

			JsObject proto = o.Shape.Proto;
			bool isKnown = proto != null && ReferenceEquals(proto, m_QuietProto) && m_QuietEpoch == Epoch;

			for (JsObject p = proto; p != null; p = p.Shape.Proto)
			{
				// The prototype of arrays is one, and that of functions a function.
				if (p.Data != null || p is JsArray array && (array.Length != 0 || array.Odd != null) || p.Shape == null)
					return false;

				for (int k = 0; k < p.Shape.Count && !isKnown; k++)
					if ((p.Shape.FlagsOf(k) & Flags.Enumerable) != 0 && p.Shape.KeyOf(k).Text != null)
						return false;
			}

			if (!isKnown)
				m_QuietProto = proto;

			m_QuietEpoch = Epoch;
			return true;
		}

		// Only names, each with a value: no elements, no getters, nothing of the library.
		static bool IsRecord(JsObject o)
		{
			if (o.Data != null || o.Kind != ObjectKind.Plain)
				return false;

			for (int k = 0; k < o.Shape.Count; k++)
				if ((o.Shape.FlagsOf(k) & Flags.Accessor) != 0)
					return false;

			return true;
		}

		// For for-in over a number or a text: what its prototypes have, which is nothing until a script gives them something.
		bool KeysAbove(JsObject o, Rows<Value> items)
		{
			HashSet<string> seen = null;

			for (; o != null; o = Above(o))
			{
				if (seen == null && ElementsOf(o) == null && HasNoKeys(o))
					continue;

				seen = seen ?? new HashSet<string>();

				if (!Work(1) || !OwnKeys(o, items, seen))
					return false;
			}

			return true;
		}

		static bool HasNoKeys(JsObject o)
		{
			for (int k = 0; k < o.Shape.Count; k++)
				if ((o.Shape.FlagsOf(k) & Flags.Enumerable) != 0)
					return false;

			return true;
		}

		bool KeysIn(int at)
		{
			var items = new Rows<Value>();
			JsObject below = null;
			HashSet<string> known = null;

			if (Stack[at].IsText)
			{
				int length = Rope.LengthOf(Stack[at].Object);

				if (!Room(48L * length) || !Work(length))
					return false;

				for (int k = 0; k < length; k++)
					items.Add(Value.Of(NumberText(k)));

				if (!KeysAbove(StringProto, items))
					return false;
			}
			else if (!Stack[at].HasProperties && !Stack[at].IsNullish)
			{
				if (!KeysAbove(StartOf(ref Stack[at], null, "read"), items))
					return false;
			}
			else if (Stack[at].HasProperties && HasQuietProtos(ObjectOf(ref Stack[at])))
			{
				if (!Work(1) || !OwnKeys(ObjectOf(ref Stack[at]), items, null))
					return false;
			}
			else if (Stack[at].HasProperties)
			{
				var seen = new HashSet<string>();

				for (JsObject o = ObjectOf(ref Stack[at]); o != null;)
				{
					if (!Work(1) || !OwnKeys(o, items, seen))
						return false;

					// A proxy among the prototypes is asked when the loop comes to it.
					if (EndsAtProxy(o))
					{
						below = o;
						known = seen;
						break;
					}

					o = Above(o);
				}
			}

			Charge(100 + 16 * items.Count);
			Value from = Stack[at];
			Stack[at] = Value.Of(new PlainObject(ObjectShape) { Data = new KeyIterator { From = from, Keys = items, Below = below, Known = known, Deletes = m_Deletes, Length = from.IsArray ? ((JsArray)from.Object).Size : 0 } });
			Stack[at + 1] = Value.Of(m_StepLibrary);
			return true;
		}

		int m_Deletes; // how many times a script deleted a property, or did something else that can take one away

		// The names that for-in visits: one that is deleted before its turn does not come.
		sealed class KeyIterator : LibraryIterator
		{
			public override Native Next { get { return s_NextKey; } }

			public Value From;
			public Rows<Value> Keys;
			public JsObject Below; // null, or what the next prototype is still to be asked for
			public HashSet<string> Known;
			public int Deletes;
			public double Length; // of an array: it can become shorter in other ways
			int m_Next;

			public override int Step(Runtime r, int to)
			{
				while (true)
				{
					if (m_Next == Keys.Count)
					{
						if (Below == null)
							return 0;

						if (!r.Work(1) || !r.PrototypeOf(Below, out Below) || Below != null && !r.OwnKeys(Below, Keys, Known))
							return -1;

						continue;
					}

					r.Stack[to].Set(ref Keys.Items[m_Next++]);

					int at;

					// The methods of an array make holes without a word.
					if (From.IsArray)
					{
						var o = (JsArray)From.Object;
						at = r.Stack[to].IsText ? IndexOf(Rope.TextOf(r.Stack[to].Object)) : -1;

						if (at >= 0 && at < o.Near && o.Items[at].IsHole)
							at = -2;

						if (at != -2 && Deletes == r.m_Deletes && o.Size >= Length)
							return 1;
					}
					else if (Deletes == r.m_Deletes || !From.HasProperties)
						return 1;

					Name name;
					bool found;

					if (!r.KeyOf(ref r.Stack[to], true, out at, out name) || !r.HasKey(r.ObjectOf(ref From), at, name, out found))
						return -1;

					if (found)
						return 1;
				}
			}

			public override void Visit(MemoryMeter meter)
			{
				meter.Count(100 + 16 * Keys.Items.Length);
				meter.Add(Below);
				meter.Add(From.Object);

				for (int k = m_Next; k < Keys.Count; k++)
					meter.Add(Keys.Items[k].Object);
			}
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

			if (but == null && to.Data == null && to.Kind == ObjectKind.Plain && !to.IsProto && IsRecord(o))
			{
				bool isSame = to.Shape.Count == 0 && to.Shape == o.Shape.Root && !o.Shape.IsOwn;

				for (int k = 0; k < o.Shape.Count && isSame; k++)
					isSame = o.Shape.FlagsOf(k) == Flags.All && !o.Shape.KeyOf(k).IsPrivate;

				if (isSame)
				{
					// A copy has the shape of the one it comes from.
					if (o.Shape.Count > to.Places)
					{
						Charge(16 * o.Slots.Length + 24);
						to.Slots = new Value[o.Slots.Length];
					}

					for (int k = 0; k < o.Shape.Count; k++)
						to.Slot(k).Set(ref o.Slot(k));

					to.Shape = o.Shape;
				}
				else
				{
					// Symbols last, as if they were read from a list of keys.
					for (int symbols = 0; symbols < 2; symbols++)
						for (int k = 0; k < o.Shape.Count; k++)
						{
							Name name = o.Shape.KeyOf(k);

							if ((name.Text == null) == (symbols == 1) && !name.IsPrivate && (o.Shape.FlagsOf(k) & Flags.Enumerable) != 0)
								Define(to, name, Flags.All, o.Slot(k));
						}
				}

				return Work(o.Shape.Count);
			}

			var keys = new Rows<Value>();

			bool isProxy = m_HasProxy && ProxyOf(o) != null;

			if (isProxy ? !OwnKeysOf(o, keys, true, true) : !OwnKeys(o, keys, null))
				return false;

			// A symbol is a name here too.
			for (int k = 0; k < o.Shape.Count; k++)
				if (o.Shape.KeyOf(k).Text == null && !o.Shape.KeyOf(k).IsPrivate && (o.Shape.FlagsOf(k) & Flags.Enumerable) != 0)
					keys.Add(Value.Of(Tag.Symbol, o.Shape.KeyOf(k)));

			bool hasGetter = false;

			for (int k = 0; k < o.Shape.Count; k++)
				hasGetter |= (o.Shape.FlagsOf(k) & Flags.Accessor) != 0;

			for (int next = 0; next < keys.Count; next++)
			{
				Value one = keys.Items[next];
				Value key = one;

				if (but != null && but.Contains(key.IsText ? NameOf((string)key.Object, true) : key.Object))
					continue;

				// A getter before it can have taken it away.
				if (isProxy || hasGetter)
				{
					int place;
					Name name;
					Descriptor d;
					bool found;

					if (!KeyOf(ref key, true, out place, out name) || !FindOwn(o, place, name, out d, out found))
						return false;

					if (!found || (d.Flags & Flags.Enumerable) == 0)
						continue;
				}

				if (!Spare(1, out at) || !ReadElement(ref from, ref key, at) || !DefineElement(to, ref key, ref Stack[at]))
					return false;
			}

			return true;
		}
	}
}
