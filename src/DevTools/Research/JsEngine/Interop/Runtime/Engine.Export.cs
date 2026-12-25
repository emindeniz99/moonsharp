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
#if UNITY_EDITOR || DEVELOPMENT_BUILD || JS_THREADS
			Hold();

			try
			{
#endif
			Runtime r = Used;
			return o == null ? JsValue.Null : new JsValue(this, Value.Of(Registry.ObjectOf(o)));
#if UNITY_EDITOR || DEVELOPMENT_BUILD || JS_THREADS
			}
			finally
			{
				LetGo();
			}
#endif
		}

		/// <summary>
		/// Makes an object of a script's class for an object that C# has already, such as a component that Unity made: what <c>new</c> does, but <c>super()</c> takes this
		/// one and makes none. The class has to extend the exported class of o. From then on it is the script's object for o.
		/// </summary>
		public JsValue Attach(object o, JsValue type)
		{
			if (o == null || type.Type != JsType.Function)
				throw new ArgumentException(o == null ? "no object" : "the value is " + type + " and not a class");

			return new JsValue(this, Outside(Doing.Attach, type.For(this), Value.Undefined, 0, o));
		}

		internal Action<JsException> UnhandledError { get { return m_UnhandledError; } }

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

		// Around all that changes something: Engine.Threads.cs, for the editor and development builds. Without it the calls are left out.
		partial void Hold();
		partial void LetGo();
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
				result = m_Value.IsFunction ? engine.Registry.DelegateOf(engine.Registry.Handle((JsFunction)m_Value.Object), typeof(T)) as T : m_Value.IsObject ? ((PlainObject)m_Value.Object).Data as T : null;

			return result ?? throw Wrong("a " + typeof(T).Name);
		}

		/// <summary>
		/// The method with this name as a delegate that calls it on this object, null if there is none. It is the method of now: another one that the script puts in its
		/// place later is not called. Each call of To makes a new delegate, so keep it.
		/// </summary>
		public T To<T>(string method) where T : Delegate
		{
			JsValue f = Get(method);

			if (f.IsNullish)
				return null;

			if (f.Type != JsType.Function || !m_Value.IsObject)
				throw f.Wrong("a function");

			JsRegistry registry = Owner.Registry;
			return registry.DelegateOf(new JsFunctionHandle(registry, (JsFunction)f.m_Value.Object, (PlainObject)m_Value.Object), typeof(T)) as T ?? throw f.Wrong("a " + typeof(T).Name);
		}
	}
}
