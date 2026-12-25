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

	interface IHeldByHost
	{
		void LetGo();
	}

	// What one engine knows of the types of C#.
	public sealed class JsRegistry
	{
		internal Engine Engine { get; private set; } // null after Dispose
		internal Runtime Runtime { get; private set; }
		readonly Dictionary<Type, JsClass> m_Classes = new Dictionary<Type, JsClass>();
		readonly Dictionary<string, JsClass> m_Named = new Dictionary<string, JsClass>(); // as scripts name them
		readonly Dictionary<Type, JsStruct> m_Structs = new Dictionary<Type, JsStruct>();
		readonly Dictionary<Type, Func<JsFunctionHandle, Delegate>> m_Delegates = new Dictionary<Type, Func<JsFunctionHandle, Delegate>>();
		// The script's object of a C# object whose class is not partial.
		ConditionalWeakTable<object, PlainObject> m_Objects = new ConditionalWeakTable<object, PlainObject>();
		ConditionalWeakTable<JsFunction, JsFunctionHandle> m_Handles = new ConditionalWeakTable<JsFunction, JsFunctionHandle>();

#if UNITY_EDITOR
		// A script has read a property with a struct as a new object: Transform.position.
		internal Action<string> Copied;
#endif

		sealed class Link : IHeldByHost
		{
			public JsRegistry Registry;
			public PlainObject Object;

			void IHeldByHost.LetGo() { Object = null; }

			// Not that of another object: MemberwiseClone copies the link too.
			public bool Is(JsRegistry registry, object o) { return Registry == registry && Object != null && Object.Data == o; }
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

		// What C# can hold of the scripts: functions, and objects with fields of a script's class. C# keeps them; here is only what Dispose needs.
		readonly List<WeakReference<IHeldByHost>> m_Held = new List<WeakReference<IHeldByHost>>();
		int m_NextCleaning = 64;

		internal void Note(IHeldByHost held)
		{
			IHeldByHost alive;

			if (m_Held.Count >= m_NextCleaning)
			{
				m_Held.RemoveAll(h => !h.TryGetTarget(out alive));
				m_NextCleaning = Math.Max(64, 2 * m_Held.Count);
			}

			m_Held.Add(new WeakReference<IHeldByHost>(held));
		}

#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || JSENGINE_HEAP
		// For who asks what keeps an object alive (Heap.cs): the scripts' object of an object of C#, or null.
		internal PlainObject Known(object o)
		{
			PlainObject found;
			return o is IJsExported exported && exported.JsObject is Link link && link.Is(this, o) ? link.Object : m_Objects.TryGetValue(o, out found) ? found : null;
		}

		internal bool IsFor(PlainObject p) { return Known(p.Data) == p; }

		// What C# can hold, if no script does.
		internal void AddHeld(Dictionary<object, string> to)
		{
			foreach (WeakReference<IHeldByHost> one in m_Held)
			{
				IHeldByHost held;

				if (!one.TryGetTarget(out held))
					continue;

				if (held is Link link && link.Object != null)
					to[link.Object] = "C# (the object itself)";
				else if (held is JsFunctionHandle f && f.Function != null)
				{
					to[f.Function] = f.IsListener ? "C# (a listener of an event)" : to.ContainsKey(f.Function) ? to[f.Function] : "C# (a delegate)";

					if (f.This != null)
						to[f.This] = "C# (this of a delegate)";
				}
			}
		}
#endif

		// Events, delegates and objects of C# go on without the scripts, and keep nothing of them: a static event would hold each engine that there ever was.
		internal void Dispose()
		{
			foreach (WeakReference<IHeldByHost> one in m_Held)
			{
				IHeldByHost held;

				if (one.TryGetTarget(out held))
					held.LetGo();
			}

			foreach (JsClass c in m_Classes.Values)
				c.Shape.LetGo();

			foreach (JsStruct s in m_Structs.Values)
				s.LetGo(); // a delegate can have it

			Results.Runtime = null;

			m_Held.Clear();
			m_Classes.Clear();
			m_Named.Clear();
			m_Structs.Clear();
			m_Objects = null;
			m_Handles = null;
			Engine = null;
			Runtime = null;
		}

		// ---- a script's class for an object that C# has made ----

		object m_Waiting; // what the constructor of its exported class gives, in place of a new one
		JsFunction m_WaitingFor; // the class whose super() asks: it can make other objects before

		internal bool IsWaiting { get { return m_Waiting != null && Runtime.NewTarget == m_WaitingFor; } }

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

			if (exported != null && exported.JsObject is Link link && link.Is(this, o) || m_Objects.TryGetValue(o, out found))
				throw new InvalidOperationException("scripts have an object for this one already");

			if (!type.IsConstructor)
				return Runtime.FailType("the value is not a class");

			object before = m_Waiting;
			JsFunction beforeFor = m_WaitingFor;
			bool ok = false;
			m_Waiting = o;
			m_WaitingFor = type;

			try
			{
				ok = Runtime.Construct(type, at, 0, at) && (m_Waiting == null && Runtime.Stack[at].IsObject && ((PlainObject)Runtime.Stack[at].Object).Data == o
					|| Runtime.FailType("the class does not extend one of C#, or its constructor returns something else"));

				if (ok && exported != null && exported.JsObject is Link made && made.Is(this, o))
					Note(made); // it has the fields of a script's class

				return ok;
			}
			finally
			{
				m_Waiting = before;
				m_WaitingFor = beforeFor;

				// The next try can go better.
				if (!ok)
				{
					m_Objects.Remove(o);

					if (exported != null && exported.JsObject is Link half && half.Is(this, o))
						exported.JsObject = null;
				}
			}
		}

		readonly Queue<JsTask> m_Ended = new Queue<JsTask>(); // its own lock: any thread puts one in

		internal void Later(JsTask task)
		{
			lock (m_Ended)
				m_Ended.Enqueue(task);
		}

		// The next task that has ended, whose promise Engine.Tick settles.
		internal JsTask TakeEnded()
		{
			lock (m_Ended)
				return m_Ended.Count == 0 ? null : m_Ended.Dequeue();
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

				if (link != null && link.Is(this, o))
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

			if (exported != null && (link == null || link.Registry.Engine == null || link.Object == null || link.Object.Data != o)) // an engine that is gone needs it no more
				exported.JsObject = new Link { Registry = this, Object = made };
			else
				m_Objects.Add(o, made); // of somebody else, or it belongs to another engine already

			return made;
		}
	}
}
