using System;

namespace JsEngine.Generated
{
	// A function of a script, held by C#.
	public sealed class JsFunctionHandle : IHeldByHost
	{
		public JsRegistry Registry { get; }
		internal Runtime Runtime { get; private set; } // these are null when the engine is gone
		internal JsFunction Function { get; private set; }
		internal PlainObject This { get; private set; }
		Func<JsFunctionHandle, Delegate> m_Make;
		Delegate m_Delegate;
		readonly bool m_IsListener;
		JsFunctionHandle m_Next; // for another delegate type, or as a listener

		internal JsFunctionHandle(JsRegistry registry, JsFunction function, PlainObject self = null, bool isListener = false)
		{
			Registry = registry;
			Function = function;
			Runtime = registry.Runtime;
			This = self;
			m_IsListener = isListener;
			registry.Note(this);
		}

		void IHeldByHost.LetGo()
		{
			Runtime = null;
			Function = null;
			This = null;
		}

		// The engine was disposed: a function that C# still has, in an event for example, does nothing any more and gives default. Else a script that is loaded again would answer twice.
		public bool IsGone { get { return Runtime == null; } }

		internal bool IsListener { get { return m_IsListener; } }

		// The same delegate for the same function, so that C# can remove what it added.
		internal Delegate To(Func<JsFunctionHandle, Delegate> make, bool isListener = false)
		{
			JsFunctionHandle h = this;

			while (h.m_IsListener != isListener || !ReferenceEquals(h.m_Make, make) && h.m_Make != null)
			{
				if (h.m_Next == null)
					h.m_Next = new JsFunctionHandle(Registry, Function, This, isListener);

				h = h.m_Next;
			}

			if (h.m_Make == null)
			{
				h.m_Make = make;
				h.m_Delegate = make(h);
			}

			return h.m_Delegate;
		}
	}

	// A call from C# to a script, for generated code: the arguments, Run, one End. An error of the script is a JsException.
	public struct JsInvoke
	{
		readonly JsFunctionHandle m_Handle; // the only reference, as in JsCall
		readonly int m_Count;
		Entry m_Entry;

		int m_At { get { return m_Entry.At; } }

		public JsInvoke(JsFunctionHandle f, int count)
		{
			m_Handle = f;
			m_Count = count;
#if UNITY_EDITOR || DEVELOPMENT_BUILD || JS_THREADS
			f.Registry.Engine.HoldForCall();
			m_IsHeld = true;
#endif
			Runtime r = f.Registry.Engine.Used;
			m_Entry = r.Open();

			if (!r.HasRoom(m_Entry.At + count + 2))
				throw Failed();

			if (f.This == null)
				r.Stack[m_Entry.At].SetEmpty(Tag.Undefined);
			else
				r.Stack[m_Entry.At].SetObject(Tag.Object, f.This);
		}

		public void Set(int k, double value) { m_Handle.Runtime.Stack[m_At + 1 + k].SetNumber(double.IsNaN(value) ? double.NaN : value); }
		public void Set(int k, bool value) { m_Handle.Runtime.Stack[m_At + 1 + k].SetBoolean(value); }

		public void Set(int k, string value) { m_Handle.Runtime.SetText(ref m_Handle.Runtime.Stack[m_At + 1 + k], value); }
		public void SetObject(int k, object value) { m_Handle.Registry.SetObject(ref m_Handle.Runtime.Stack[m_At + 1 + k], value); }
		public void SetLong(int k, long value) { m_Handle.Runtime.Stack[m_At + 1 + k].SetNumber(JsCall.Exactly(value)); }
		public void SetLong(int k, ulong value) { m_Handle.Runtime.Stack[m_At + 1 + k].SetNumber(JsCall.Exactly(value)); }
		public void Set(int k, JsValue value) { m_Handle.Runtime.Stack[m_At + 1 + k] = value.For(m_Handle.Registry.Engine); }
		public void SetNull(int k) { m_Handle.Runtime.Stack[m_At + 1 + k].SetEmpty(Tag.Null); }
		public JsItems SetItems(int k, int capacity) { return new JsItems(m_Handle.Registry, capacity, false, ref m_Handle.Runtime.Stack[m_At + 1 + k]); }

		public JsFields SetStruct(int k, JsStruct s)
		{
			PlainObject o = m_Handle.Runtime.MakeStruct(s);
			m_Handle.Runtime.Stack[m_At + 1 + k].SetObject(Tag.Object, o);
			return new JsFields(s, o);
		}

		public void Run()
		{
			Engine engine = m_Handle.Registry.Engine;
			int before = engine.Enter();
			bool ok, returned = false;

			try
			{
				ok = m_Handle.Runtime.Call(m_Handle.Function, m_At, m_Count, m_At);
				returned = true;
			}
			finally
			{
				engine.Leave(before);

				// An exception of the host's console or loader: what was running is gone.
				if (!returned)
					m_Handle.Runtime.Abandon(ref m_Entry);
			}

			if (!ok)
				throw Failed();
		}

		// For a function without a result. An error in a listener goes to EngineOptions.UnhandledError, if there is one: who raises the event does not expect it, and
		// the other listeners are not to miss it.
		public void RunToEnd()
		{
			Action<JsException> report = m_Handle.IsListener ? m_Handle.Registry.Engine.UnhandledError : null;

			if (report == null)
				Run();
			else
			{
				try
				{
					Run();
				}
				catch (JsException e)
				{
					report(e);
					return;
				}
			}

			End();
		}

		// The error of the runtime, for C#.
		public JsException Failed()
		{
			Runtime r = m_Handle.Runtime;
			JsException e = r.ExceptionFor(m_Handle.Registry.Engine, r.Error, r.IsStopped);
			End();
			return e;
		}

		public void End()
		{
			m_Handle.Runtime.Close(ref m_Entry);
#if UNITY_EDITOR || DEVELOPMENT_BUILD || JS_THREADS
			LetGo();
#endif
		}

#if UNITY_EDITOR || DEVELOPMENT_BUILD || JS_THREADS
		bool m_IsHeld;

		// Also what generated code does after an exception, wherever it was.
		public void LetGo()
		{
			if (m_IsHeld)
				m_Handle.Registry.Engine.LetGoOfCall();

			m_IsHeld = false;
		}
#endif

		// null or undefined: then it is the end of the call too.
		public bool EndsWithNothing()
		{
			if (!m_Handle.Runtime.Stack[m_At].IsNullish)
				return false;

			End();
			return true;
		}

		// The result as argument 0, for the readers of lists. After them comes End, or the error is Failed.
		public JsCall Result()
		{
			m_Handle.Runtime.CloseItems(m_At + 1);
			return new JsCall(m_Handle.Registry.Results, 0, m_At - 1, 1, 0);
		}

		public double EndAsNumber()
		{
			Value v = Take();
			return v.IsNumber ? v.Number : throw Wrong("a number", v);
		}

		public double EndAsWhole(double least, double most)
		{
			Value v = Take();
			return v.IsNumber && v.Number >= least && v.Number <= most && v.Number == Math.Floor(v.Number) ? v.Number
				: throw Wrong("a whole number from " + Numerals.ToText(least) + " to " + Numerals.ToText(most), v);
		}

		public JsValue EndAsValue() { return new JsValue(m_Handle.Registry.Engine, Take()); }

		public bool EndAsBoolean()
		{
			Value v = Take();
			return v.IsBoolean ? v.IsTrue : throw Wrong("true or false", v);
		}

		public string EndAsString()
		{
			Value v = Take();
			return v.IsText ? Rope.TextOf(v.Object) : v.IsNullish ? null : throw Wrong("a text", v);
		}

		// The C# object of what the script returned; null for null and undefined.
		public object EndAsObject()
		{
			Value v = Take();
			return v.IsObject && ((PlainObject)v.Object).Data != null ? ((PlainObject)v.Object).Data : v.IsNullish ? null : throw Wrong("an object of C#", v);
		}

		public JsFields EndAsStruct(JsStruct s)
		{
			Value v = Take();
			return v.IsObject ? new JsFields(s, (PlainObject)v.Object) : throw Wrong("a " + s.Name, v);
		}

		// For a result of another class than the delegate says, or an error in a field.
		public JsException Wrong(string wanted)
		{
			Runtime r = m_Handle.Runtime;
			return r.ExceptionFor(m_Handle.Registry.Engine, r.NewTypeError("the function " + m_Handle.Function.Name + " did not return " + wanted), false);
		}

		JsException Wrong(string wanted, Value v)
		{
			return Wrong(wanted + " but " + (v.IsUndefined ? "nothing" : v.HasProperties ? "an object" : m_Handle.Runtime.TextOf(v)));
		}

		Value Take()
		{
			Value v = m_Handle.Runtime.Stack[m_At];
			End();
			return v;
		}
	}
}
