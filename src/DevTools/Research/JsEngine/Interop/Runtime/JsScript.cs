using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace JsEngine
{
	// The engine for a game: scripts, what they may use, and their functions. One thread at a time.
	public sealed class JsScript
	{
		internal readonly Runtime Runtime;
		readonly Dictionary<Type, JsClass> m_Classes = new Dictionary<Type, JsClass>();
		readonly Dictionary<Type, JsStruct> m_Structs = new Dictionary<Type, JsStruct>();
		readonly Dictionary<Type, Func<JsFunctionHandle, Delegate>> m_Delegates = new Dictionary<Type, Func<JsFunctionHandle, Delegate>>();
		// The script's object of a C# object whose class is not partial.
		readonly ConditionalWeakTable<object, PlainObject> m_Objects = new ConditionalWeakTable<object, PlainObject>();

		sealed class Link
		{
			public JsScript Script;
			public PlainObject Object;
		}

		readonly ConditionalWeakTable<JsFunction, JsFunctionHandle> m_Handles = new ConditionalWeakTable<JsFunction, JsFunctionHandle>();

		public JsScript()
		{
			Runtime = new Runtime { Script = this };
		}

		// The time for one call from C#, 0 for none, and the memory of all scripts in bytes.
		public int TimeLimitMs { get { return Runtime.TimeLimitMs; } set { Runtime.TimeLimitMs = value; } }
		public long MemoryLimit { get { return Runtime.MemoryLimit; } set { Runtime.MemoryLimit = value; } }

		// Runs a program and gives the text of its last value.
		public string Run(string source, bool typeScript = false)
		{
			var program = new JsFunction { Code = Compiler.Compile(Runtime, source, typeScript), Name = "" };
			var call = new JsInvoke(Handle(program), 0);
			call.Run();
			return call.EndAsText();
		}

		// The global function with this name, as a delegate whose type is exported or stands in the signature of something exported. Keep it: this looks it up.
		public T Function<T>(string name) where T : Delegate
		{
			Func<JsFunctionHandle, Delegate> make;
			Name key = Runtime.NameOf(name, false);
			int slot = key == null ? -1 : Runtime.Global.Shape.Find(key);

			if (slot < 0 || !Runtime.Global.Slot(slot).IsFunction)
				throw new ArgumentException("there is no global function '" + name + "'; top-level let, const and class are not global");

			if (!m_Delegates.TryGetValue(typeof(T), out make))
				throw new ArgumentException(typeof(T) + " has no generated code: put [JsExport] on it, or [assembly: JsExport(typeof(..))]");

			return (T)Handle((JsFunction)Runtime.Global.Slot(slot).Object).To(make);
		}

		public void Set(string name, double value) { Set(name, Value.Of(value)); }
		public void Set(string name, bool value) { Set(name, Value.Of(value)); }
		public void Set(string name, string value) { Set(name, value == null ? Value.Null : Value.Of(value)); }

		// An object of an exported class.
		public void Set(string name, object value) { Set(name, value == null ? Value.Null : Value.Of(ObjectOf(value))); }

		void Set(string name, Value value) { Runtime.Define(Runtime.Global, Runtime.NameOf(name, true), Flags.All, value); }

		// ---- for generated code ----

		// Structs first, then classes, a base class before those that extend it. A type that is there already stays.
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void Add(JsStruct s)
		{
			if (!m_Structs.ContainsKey(s.Type))
			{
				m_Structs[s.Type] = s;
				Runtime.AddStruct(s);
			}
		}

		[EditorBrowsable(EditorBrowsableState.Never)]
		public void Add(JsClass c)
		{
			if (m_Classes.ContainsKey(c.Type))
				return;

			m_Classes[c.Type] = c;
			JsClass above = null;
			JsStruct s;

			for (Type t = c.Type.BaseType; t != null && !m_Classes.TryGetValue(t, out above); t = t.BaseType) { }
			m_Structs.TryGetValue(c.Type, out s);
			Runtime.AddClass(this, c, above, s);
		}

		[EditorBrowsable(EditorBrowsableState.Never)]
		public void Add(Type delegateType, Func<JsFunctionHandle, Delegate> make)
		{
			if (!m_Delegates.ContainsKey(delegateType))
				m_Delegates[delegateType] = make;
		}

		[EditorBrowsable(EditorBrowsableState.Never)]
		public void AddEnum(string name, string[] names, double[] values)
		{
			Runtime.AddEnum(name, names, values);
		}

		[EditorBrowsable(EditorBrowsableState.Never)]
		public JsStruct StructOf(Type type) { return m_Structs[type]; }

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

				if (link != null && link.Script == this)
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

			PlainObject made = Runtime.MakeExported(c.Shape, o);

			if (exported != null && exported.JsObject == null)
				exported.JsObject = new Link { Script = this, Object = made };
			else
				m_Objects.Add(o, made); // of somebody else, or it belongs to another JsScript already

			return made;
		}
	}
}
