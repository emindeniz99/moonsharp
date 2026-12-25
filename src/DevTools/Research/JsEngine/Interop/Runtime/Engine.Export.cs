using System;
using JsEngine.Generated;

namespace JsEngine
{
	public sealed partial class Engine
	{
		JsRegistry m_Registry;

		// The exported types of this engine.
		internal JsRegistry Registry { get { return m_Registry ?? (m_Registry = new JsRegistry(this, Used)); } }

		/// <summary>
		/// The object that scripts have for an object of a class with <see cref="JsExportAttribute"/>, always the same one. JsExports.AddTo(engine), which the generator
		/// writes, has to come first. <see cref="JsValue.To{T}"/> gives the object of C# back.
		/// </summary>
		public JsValue Export(object o)
		{
			Runtime r = Used;
			return o == null ? JsValue.Null : new JsValue(this, Value.Of(Registry.ObjectOf(o)));
		}

		// The error that a promise is rejected with for an exception of C#.
		internal Value ErrorFor(Exception e)
		{
			var ours = e as JsException;
			return ours != null && ours.Value.Type != JsType.Undefined && ours.Value.IsFree(this) ? ours.Value.For(this) : Used.ErrorOf(e);
		}

		// Around a call that does not come through Outside.
		internal int Enter()
		{
			int before = m_Thread;

			if (before == 0) // else Used has seen that it is this thread
				m_Thread = Environment.CurrentManagedThreadId;

			return before;
		}

		internal void Leave(int before) { m_Thread = before; }
	}

	public readonly partial struct JsValue
	{
		/// <summary>
		/// The object of C# that <see cref="Engine.Export"/> gave to scripts, or a function of a script as a delegate whose type has <see cref="JsExportAttribute"/>
		/// or stands in the signature of something that has it. null stays null; anything else is an exception. Keep the delegate: a call of it looks nothing up.
		/// </summary>
		public T To<T>() where T : class
		{
			if (Type == JsType.Null)
				return null;

			var engine = m_Owner as Engine;
			T result = null;

			if (engine != null)
				result = m_Value.IsFunction ? engine.Registry.DelegateOf((JsFunction)m_Value.Object, typeof(T)) as T : m_Value.IsObject ? ((PlainObject)m_Value.Object).Data as T : null;

			return result ?? throw Wrong("a " + typeof(T).Name);
		}
	}
}
