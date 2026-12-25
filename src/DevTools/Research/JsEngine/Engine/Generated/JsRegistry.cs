using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

// Everything in this namespace is for the code that the generator writes. It is public because that code lies in another assembly, and can change with the generator.
namespace JsEngine.Generated
{
	// The generator adds it to exported classes that are partial: the script's object for this one lies in it, so finding it takes no table.
	public interface IJsExported
	{
		object JsObject { get; set; }
	}

	// What one engine knows of the types of C#.
	public sealed class JsRegistry
	{
		internal readonly Engine Engine;
		internal readonly Runtime Runtime;
		readonly Dictionary<Type, JsClass> m_Classes = new Dictionary<Type, JsClass>();
		readonly Dictionary<string, JsClass> m_Named = new Dictionary<string, JsClass>(); // as scripts name them
		readonly Dictionary<Type, JsStruct> m_Structs = new Dictionary<Type, JsStruct>();
		readonly Dictionary<Type, Func<JsFunctionHandle, Delegate>> m_Delegates = new Dictionary<Type, Func<JsFunctionHandle, Delegate>>();
		// The script's object of a C# object whose class is not partial.
		readonly ConditionalWeakTable<object, PlainObject> m_Objects = new ConditionalWeakTable<object, PlainObject>();
		readonly ConditionalWeakTable<JsFunction, JsFunctionHandle> m_Handles = new ConditionalWeakTable<JsFunction, JsFunctionHandle>();

#if UNITY_EDITOR
		// A script has read a property with a struct as a new object: Transform.position.
		internal Action<string> Copied;
#endif

		sealed class Link
		{
			public JsRegistry Registry;
			public PlainObject Object;
		}

		internal JsRegistry(Engine engine, Runtime runtime)
		{
			Engine = engine;
			Runtime = runtime;
			Results = new ResultClass { Registry = this, Runtime = runtime };
		}

		public static JsRegistry Of(Engine engine) { return engine.Registry; }

		// Structs first, then classes, a base class before those that extend it. A type that is there already stays.
		public void Add(JsStruct s)
		{
			if (!m_Structs.ContainsKey(s.Type))
			{
				m_Structs[s.Type] = s;
				Runtime.AddStruct(s);
			}
		}

		public void Add(JsClass c)
		{
			JsClass same;

			if (m_Named.TryGetValue(c.Name, out same) && same.Type != c.Type)
				throw new InvalidOperationException("two classes have the name " + c.Name + " for scripts: " + same.Type.AssemblyQualifiedName.Split(',')[0] + " of " + same.Type.Assembly.GetName().Name + " and "
					+ c.Type.FullName + " of " + c.Type.Assembly.GetName().Name + ". [JsName(\"..\")] gives one of them another name");

			// Another assembly has the type too, perhaps with other members.
			if (m_Classes.TryGetValue(c.Type, out same))
			{
				Runtime.AddMore(same, c);
				return;
			}

			m_Classes[c.Type] = m_Named[c.Name] = c;
			JsClass above = null;
			JsStruct s;

			for (Type t = c.Type.BaseType; t != null && !m_Classes.TryGetValue(t, out above); t = t.BaseType) { }
			m_Structs.TryGetValue(c.Type, out s);
			Runtime.AddClass(this, c, above, s);
		}

		public void Add(Type delegateType, Func<JsFunctionHandle, Delegate> make)
		{
			if (!m_Delegates.ContainsKey(delegateType))
				m_Delegates[delegateType] = make;
		}

		public void AddEnum(string name, string[] names, double[] values)
		{
			Runtime.AddEnum(name, names, values);
		}

		public JsStruct StructOf(Type type) { return m_Structs[type]; }

		// The functions of scripts that events of C# have. The event keeps them; here is only what Dispose needs.
		readonly List<WeakReference<JsFunctionHandle>> m_Listeners = new List<WeakReference<JsFunctionHandle>>();
		int m_NextCleaning = 64;

		internal void Listen(JsFunctionHandle handle)
		{
			JsFunctionHandle alive;

			if (m_Listeners.Count >= m_NextCleaning)
			{
				m_Listeners.RemoveAll(l => !l.TryGetTarget(out alive));
				m_NextCleaning = Math.Max(64, 2 * m_Listeners.Count);
			}

			m_Listeners.Add(new WeakReference<JsFunctionHandle>(handle));
		}

		// Events of C# go on without the scripts, and keep nothing of them.
		internal void Dispose()
		{
			foreach (WeakReference<JsFunctionHandle> listener in m_Listeners)
			{
				JsFunctionHandle handle;

				if (listener.TryGetTarget(out handle))
					handle.Function = null;
			}

			m_Listeners.Clear();
		}

		// ---- a script's class for an object that C# has made ----

		object m_Waiting; // what the constructor of its exported class gives, in place of a new one

		internal bool IsWaiting { get { return m_Waiting != null; } }

		internal object TakeWaiting(JsClass c)
		{
			object o = m_Waiting;
			m_Waiting = null;
			return c.Type.IsInstanceOfType(o) ? o : throw new InvalidCastException("the class extends " + c.Name + ", which " + o.GetType() + " is not");
		}

		internal bool Attach(JsFunction type, object o, int at)
		{
			PlainObject found;
			var exported = o as IJsExported;

			if (exported != null && exported.JsObject is Link link && link.Registry == this || m_Objects.TryGetValue(o, out found))
				throw new InvalidOperationException("scripts have an object for this one already");

			if (!type.IsConstructor)
				return Runtime.FailType("the value is not a class");

			m_Waiting = o;

			try
			{
				return Runtime.Construct(type, at, 0, at) && (m_Waiting == null && Runtime.Stack[at].IsObject && ((PlainObject)Runtime.Stack[at].Object).Data == o
					|| Runtime.FailType("the class does not extend one of C#, or its constructor returns something else"));
			}
			finally
			{
				m_Waiting = null;
			}
		}

		readonly List<JsTask> m_Ended = new List<JsTask>(); // its own lock: any thread puts one in

		internal void Later(JsTask task)
		{
			lock (m_Ended)
				m_Ended.Add(task);
		}

		// Settles the promises of the tasks that have ended.
		internal void Settle()
		{
			JsTask[] ended;

			lock (m_Ended)
			{
				if (m_Ended.Count == 0)
					return;

				ended = m_Ended.ToArray();
				m_Ended.Clear();
			}

			foreach (JsTask task in ended)
				task.Settle();
		}

		internal void SetObject(ref Value to, object value)
		{
			if (value == null)
				to.SetEmpty(Tag.Null);
			else
				to.SetObject(Tag.Object, ObjectOf(value));
		}

		// Stands for the class of a member where a function of a script gave the value.
		internal readonly JsClass Results;

		sealed class ResultClass : JsClass
		{
			public ResultClass() : base("", null) { }
			public override void AddMembers(JsMembers m) { }
			public override bool Invoke(int member, ref JsCall c) { return false; }
		}

		// The class with this name in scripts, or the one that the class of a script stands for; null if there is none.
		internal Type TypeOf(JsValue name)
		{
			JsClass found = null;

			if (name.Type == JsType.String)
				m_Named.TryGetValue(name.AsString(), out found);
			else
				foreach (JsClass c in m_Named.Values)
					if (name.Type == JsType.Function && c.Constructor == name.For(Engine).Object)
						found = c;

			return found == null ? null : found.Type;
		}

		// Null for a type without generated code.
		internal Delegate DelegateOf(JsFunctionHandle f, Type type)
		{
			Func<JsFunctionHandle, Delegate> make;
			return m_Delegates.TryGetValue(type, out make) ? f.To(make) : null;
		}

		internal JsFunctionHandle Handle(JsFunction f)
		{
			JsFunctionHandle handle;

			if (!m_Handles.TryGetValue(f, out handle))
				m_Handles.Add(f, handle = new JsFunctionHandle(this, f));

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

				if (link != null && link.Registry == this)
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
				throw new InvalidOperationException(o.GetType() + (c == null ? " is not exported to scripts: [JsExport], and JsExports.AddTo(engine)" : " is a struct, which a script has only as an argument, a result or a property"));

			PlainObject made = Runtime.MakeExported(c.Shape, o);
			var link = exported == null ? null : exported.JsObject as Link;

			if (exported != null && (link == null || link.Registry.Engine.IsDisposed)) // an engine that is gone needs it no more
				exported.JsObject = new Link { Registry = this, Object = made };
			else
				m_Objects.Add(o, made); // of somebody else, or it belongs to another engine already

			return made;
		}
	}
}
