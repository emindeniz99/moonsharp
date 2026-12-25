using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace JsEngine.Generated
{
	// The generator adds it to exported classes that are partial: the script's object for this one lies in it, so finding it takes no table.
	[EditorBrowsable(EditorBrowsableState.Never)]
	public interface IJsExported
	{
		object JsObject { get; set; }
	}

	// The exported types of an engine, and the objects that scripts have for those of C#. JsExports.AddTo fills it.
	[EditorBrowsable(EditorBrowsableState.Never)]
	public sealed class JsTypes
	{
		internal readonly Engine Engine;
		readonly Runtime m_Runtime;
		readonly Dictionary<Type, JsClass> m_Classes = new Dictionary<Type, JsClass>();
		readonly Dictionary<Type, JsStruct> m_Structs = new Dictionary<Type, JsStruct>();
		readonly Dictionary<Type, Func<JsFunctionHandle, Delegate>> m_Delegates = new Dictionary<Type, Func<JsFunctionHandle, Delegate>>();
		// The script's object of a C# object whose class is not partial.
		readonly ConditionalWeakTable<object, PlainObject> m_Objects = new ConditionalWeakTable<object, PlainObject>();
		readonly ConditionalWeakTable<JsFunction, JsFunctionHandle> m_Handles = new ConditionalWeakTable<JsFunction, JsFunctionHandle>();

		sealed class Link
		{
			public JsTypes Types;
			public PlainObject Object;
		}

		internal JsTypes(Engine engine, Runtime runtime)
		{
			Engine = engine;
			m_Runtime = runtime;
		}

		public static JsTypes Of(Engine engine)
		{
			if (engine == null)
				throw new ArgumentNullException(nameof(engine));

			return engine.Used.Types;
		}

		// Structs first, then classes, a base class before those that extend it. A type that is there already stays.
		public void Add(JsStruct s)
		{
			if (!m_Structs.ContainsKey(s.Type))
			{
				m_Structs[s.Type] = s;
				m_Runtime.AddStruct(s);
			}
		}

		public void Add(JsClass c)
		{
			if (m_Classes.ContainsKey(c.Type))
				return;

			m_Classes[c.Type] = c;
			JsClass above = null;
			JsStruct s;

			for (Type t = c.Type.BaseType; t != null && !m_Classes.TryGetValue(t, out above); t = t.BaseType) { }
			m_Structs.TryGetValue(c.Type, out s);
			m_Runtime.AddClass(c, above, s);
		}

		public void Add(Type delegateType, Func<JsFunctionHandle, Delegate> make)
		{
			if (!m_Delegates.ContainsKey(delegateType))
				m_Delegates[delegateType] = make;
		}

		public void AddEnum(string name, string[] names, double[] values) { m_Runtime.AddEnum(name, names, values); }

		public JsStruct StructOf(Type type) { return m_Structs[type]; }

		// Null: the type has no generated code.
		internal Delegate DelegateOf(JsFunction f, Type type)
		{
			Func<JsFunctionHandle, Delegate> make;
			return m_Delegates.TryGetValue(type, out make) ? Handle(f).To(make) : null;
		}

		internal JsFunctionHandle Handle(JsFunction f)
		{
			JsFunctionHandle handle;

			if (!m_Handles.TryGetValue(f, out handle))
				m_Handles.Add(f, handle = new JsFunctionHandle(this, m_Runtime, f));

			return handle;
		}

		// The script's object of a C# object: always the same one, so === works.
		internal PlainObject ObjectOf(object o)
		{
			PlainObject found;
			var exported = o as IJsExported;

			if (exported != null)
			{
				var link = exported.JsObject as Link;

				if (link != null && link.Types == this)
					return link.Object;
			}

			if (m_Objects.TryGetValue(o, out found))
				return found;

			return Make(o, exported);
		}

		PlainObject Make(object o, IJsExported exported)
		{
			JsClass c = null;

			for (Type t = o.GetType(); t != null && !m_Classes.TryGetValue(t, out c); t = t.BaseType) { }

			if (c == null || c.Struct != null)
				throw new InvalidOperationException(o.GetType() + " is not exported to scripts");

			PlainObject made = m_Runtime.MakeExported(c.Shape, o);

			// One that belongs to an engine that is gone is free.
			var link = exported == null ? null : exported.JsObject as Link;

			if (exported != null && (link == null || link.Types.Engine.IsDisposed))
				exported.JsObject = new Link { Types = this, Object = made };
			else
				m_Objects.Add(o, made); // of somebody else, or it belongs to another engine already

			return made;
		}
	}
}
