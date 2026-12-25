using System;

namespace JsEngine.Generated
{
	// The promise that a script gets for a Task of C#. The task can end on any thread, so its end only puts this into a queue, and Engine.Tick settles it.
	public sealed class JsTask
	{
		readonly JsRegistry m_Registry;
		readonly JsObject m_Promise;
		Value m_Value;
		Action m_Read; // asks the task for its result and calls one of the methods below, or throws

		internal JsTask(JsRegistry registry, JsObject promise)
		{
			m_Registry = registry;
			m_Promise = promise;
			m_Value = Value.Undefined;
		}

		// Gives what the awaiter has to call at the end, or null if that is now.
		public Action Begin(bool isCompleted, Action read)
		{
			m_Read = read;

			if (!isCompleted)
				return () => m_Registry.Later(this);

			Settle();
			return null;
		}

		// False: the limit is over, which the next step of the script finds out.
		internal bool Settle()
		{
			Runtime r = m_Registry.Runtime;
			Exception caught;

			try
			{
				m_Read();
				return r.ResolvePromise(m_Promise, m_Value);
			}
			catch (Exception e)
			{
				caught = e;
			}

			r.RejectPromise(m_Promise, m_Registry.Engine.ErrorFor(caught));
			return true;
		}

		public void Set(double value) { m_Value.SetNumber(double.IsNaN(value) ? double.NaN : value); }
		public void Set(bool value) { m_Value.SetBoolean(value); }
		public void Set(string value) { m_Registry.Runtime.SetText(ref m_Value, value); }
		public void SetLong(long value) { m_Value.SetNumber(JsCall.Exactly(value)); }
		public void SetLong(ulong value) { m_Value.SetNumber(JsCall.Exactly(value)); }
		public void Set(JsValue value) { m_Value = value.For(m_Registry.Engine); }
		public void SetNull() { m_Value.SetEmpty(Tag.Null); }
		public void SetObject(object value) { m_Registry.SetObject(ref m_Value, value); }
		public JsItems SetItems(int capacity) { return new JsItems(m_Registry, capacity, false, ref m_Value); }

		public JsFields SetStruct(JsStruct s)
		{
			PlainObject o = m_Registry.Runtime.MakeStruct(s);
			m_Value.SetObject(Tag.Object, o);
			return new JsFields(s, o);
		}
	}
}
