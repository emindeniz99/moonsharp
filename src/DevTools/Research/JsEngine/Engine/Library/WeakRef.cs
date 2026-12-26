#if !JSENGINE_NO_WEAKREF || JSENGINE_WEB // a tick of a Unity game: LeftOut.cs
using System;
using System.Collections.Generic;

namespace JsEngine
{
	// WeakRef and FinalizationRegistry. Both see what the collector of .NET does: nothing goes until it has run, and Unity's, which looks at the stack without
	// knowing what is a pointer there, may keep an object for any time. A cleanup function runs in RunJobs, once the collector has run since the last look.
	sealed partial class Runtime
	{
		// What a job has seen alive stays until the next one: deref() gives the same all the time.
		HashSet<object> m_Kept; // null until there is a WeakRef
		List<Registry> m_Registries; // those that wait for something; null until there is one
		int m_Collections = -1;

		sealed class Reference
		{
			public WeakReference<object> Target;
			public Tag Tag;
		}

		sealed class Registry : IHeld
		{
			public JsFunction Cleanup;
			public readonly List<Registration> All = new List<Registration>();

			public void Visit(MemoryMeter meter)
			{
				meter.Count(100 + 120L * All.Count);
				meter.Add(Cleanup);

				foreach (Registration one in All)
					meter.Add(one.Holds.Object);
			}
		}

		sealed class Registration
		{
			public WeakReference<object> Target, Token;
			public Value Holds;
		}

		// An object, or a symbol that Symbol.for does not give to everyone.
		bool CanBeWeak(ref Value v)
		{
			if (v.HasProperties)
				return true;

			Name known;
			return v.Is(Tag.Symbol) && !(((Name)v.Object).Description is string text && m_SymbolsByKey != null && m_SymbolsByKey.TryGetValue(text, out known) && known == v.Object);
		}

		bool Keep(object o)
		{
			m_Kept = m_Kept ?? new HashSet<object>(ByReference.Comparer);
			return !m_Kept.Add(o) || Room(40);
		}

		void VisitWeak(MemoryMeter meter)
		{
			// Until the next job only: for who looks for a leak a WeakRef holds nothing.
			if (m_Kept != null && meter.IsForLimit)
			{
				meter.Count(40L * m_Kept.Count);

				foreach (object o in m_Kept)
					meter.Add(o);
			}

			for (int k = 0; m_Registries != null && k < m_Registries.Count; k++)
				m_Registries[k].Visit(meter);
		}

		// False: there was nothing to do. Asked when no job is left.
		bool AddCleanups()
		{
			m_Kept?.Clear();

			if (m_Registries == null || m_Registries.Count == 0 || GC.CollectionCount(0) == m_Collections)
				return false;

			m_Collections = GC.CollectionCount(0);
			bool any = false;

			for (int k = m_Registries.Count - 1; k >= 0; k--)
			{
				Registry one = m_Registries[k];
				int left = 0;

				for (int j = 0; j < one.All.Count; j++)
				{
					Registration x = one.All[j];
					object target;

					if (x.Target.TryGetTarget(out target))
						one.All[left++] = x;
					else
					{
						AddJob(new Job { Function = one.Cleanup, Value = x.Holds, HasValue = true });
						any = true;
					}
				}

				Charge(one.All.Count >> 3);
				one.All.RemoveRange(left, one.All.Count - left);

				if (left == 0)
					m_Registries.RemoveAt(k);
			}

			return any;
		}

		void SetupWeakRef()
		{
			JsObject proto = NewProto(), registry = NewProto();
			Constructor("WeakRef", 1, proto, (r, at, n, to) =>
			{
				Value v = r.Argument(at, n, 0);

				if (r.NewTarget == null)
					return r.FailType("Constructor WeakRef requires 'new'");

				if (!r.CanBeWeak(ref v))
					return r.FailType("WeakRef: invalid target");

				r.Charge(PlainObject.Bytes + 80);
				return r.Keep(v.Object) && r.Return(to, new PlainObject(r.RootOf(proto)) { Data = new Reference { Target = new WeakReference<object>(v.Object), Tag = v.Type } });
			});
			Method(proto, "deref", 0, (r, at, n, to) =>
			{
				Reference x;
				object target;

				if (!r.ThisData(at, "WeakRef.prototype.deref", out x))
					return false;

				return !x.Target.TryGetTarget(out target) ? r.Return(to, Value.Undefined) : r.Keep(target) && r.Return(to, Value.Of(x.Tag, target));
			});
			Define(proto, SymbolToStringTag, Flags.Configurable, Value.Of("WeakRef"));

			Constructor("FinalizationRegistry", 1, registry, (r, at, n, to) =>
			{
				if (r.NewTarget == null)
					return r.FailType("Constructor FinalizationRegistry requires 'new'");

				Value f = r.Argument(at, n, 0);

				if (!f.IsFunction)
					return r.FailType("FinalizationRegistry: cleanup must be callable");

				r.Charge(PlainObject.Bytes + 100);
				return r.Return(to, new PlainObject(r.RootOf(registry)) { Data = new Registry { Cleanup = (JsFunction)f.Object } });
			});
			Method(registry, "register", 2, (r, at, n, to) =>
			{
				Registry x;
				Value target = r.Argument(at, n, 0), holds = r.Argument(at, n, 1), token = r.Argument(at, n, 2);

				if (!r.ThisData(at, "FinalizationRegistry.prototype.register", out x))
					return false;

				if (!r.CanBeWeak(ref target))
					return r.FailType("FinalizationRegistry.prototype.register: invalid target");

				if (SameValue(ref target, ref holds))
					return r.FailType("FinalizationRegistry.prototype.register: target and holdings must not be same");

				if (!token.IsUndefined && !r.CanBeWeak(ref token))
					return r.FailType("Invalid unregisterToken ('" + r.TextOf(token) + "')");

				if (!r.Room(120))
					return false;

				if (x.All.Count == 0)
					(r.m_Registries = r.m_Registries ?? new List<Registry>()).Add(x);

				x.All.Add(new Registration { Target = new WeakReference<object>(target.Object), Token = token.IsUndefined ? null : new WeakReference<object>(token.Object), Holds = holds });
				return r.Return(to, Value.Undefined);
			});
			Method(registry, "unregister", 1, (r, at, n, to) =>
			{
				Registry x;
				Value token = r.Argument(at, n, 0);

				if (!r.ThisData(at, "FinalizationRegistry.prototype.unregister", out x))
					return false;

				if (!r.CanBeWeak(ref token))
					return r.FailType("Invalid unregisterToken ('" + r.TextOf(token) + "')");

				int left = 0, all = x.All.Count;

				for (int k = 0; k < all; k++)
				{
					object other;

					if (x.All[k].Token == null || !x.All[k].Token.TryGetTarget(out other) || other != token.Object)
						x.All[left++] = x.All[k];
				}

				x.All.RemoveRange(left, all - left);

				if (left == 0)
					r.m_Registries?.Remove(x);

				return r.Work(all) && r.Return(to, left < all);
			});
			Define(registry, SymbolToStringTag, Flags.Configurable, Value.Of("FinalizationRegistry"));
		}
	}
}
#else // left out
using System.Collections.Generic;

namespace JsEngine
{
#pragma warning disable 0649 // nobody makes one
	sealed partial class Runtime
	{
		sealed class Registry { }
		HashSet<object> m_Kept;
		List<Registry> m_Registries;

		// For WeakMap and WeakSet, which are there.
		bool CanBeWeak(ref Value v)
		{
			if (v.HasProperties)
				return true;

			Name known;
			return v.Is(Tag.Symbol) && !(((Name)v.Object).Description is string text && m_SymbolsByKey != null && m_SymbolsByKey.TryGetValue(text, out known) && known == v.Object);
		}

		void VisitWeak(MemoryMeter meter) { }
		bool AddCleanups() { return false; }
		void SetupWeakRef() { }
	}
#pragma warning restore 0649
}
#endif
