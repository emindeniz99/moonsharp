using System;

namespace JsEngine.Generated
{
	// What the generator writes for each exported class: its members by number. One for each engine.
	public abstract class JsClass
	{
		public readonly string Name;
		public readonly Type Type;
		internal JsRegistry Registry;
		internal Runtime Runtime;
		internal Shape Shape;
		internal JsStruct Struct; // of a struct that is exported
		internal JsFunction Constructor;
		string[] m_Members = new string[8];

		protected JsClass(string name, Type type)
		{
			Name = name;
			Type = type;
		}

		// Calls m.Add.
		public abstract void AddMembers(JsMembers m);

		// Calls the member. False: the error is set.
		public abstract bool Invoke(int member, ref JsCall c);

		internal void NameMember(int member, string name)
		{
			if (member >= m_Members.Length)
				Array.Resize(ref m_Members, 2 * member);

			m_Members[member] = name;
		}

		internal string MemberName(int member) { return Name + (m_Members[member] == null ? "" : "." + m_Members[member]); }
	}

	// An exported struct: a script has it as an object with its fields, a copy like each value of a struct.
	public sealed class JsStruct
	{
		public readonly string Name;
		public readonly Type Type;
		internal readonly string[] FieldNames;
		internal Runtime Runtime;
		internal Name[] Fields;
		internal Shape Shape;
		internal PlainObject Passing; // Runtime.StructFor

		public JsStruct(string name, Type type, params string[] fields)
		{
			Name = name;
			Type = type;
			FieldNames = fields;
		}

		internal void LetGo()
		{
			Shape.LetGo();
			Runtime = null;
			Passing = null;
		}
	}

	public struct JsMembers
	{
		internal Runtime Runtime;
		internal JsClass Class;
		internal JsObject Proto, Constructor;

		public JsRegistry Registry { get { return Class.Registry; } }

		// A line for each member, in the order of their numbers from 1 on: what it is (m a method, p a property, r one that can only be read, q and s the same for a struct, with
		// a method getName(into) beside them; a capital for static), how
		// many arguments it takes, and its name. p and q have two numbers. One text takes less room than a call for each.
		public void Add(string members)
		{
			int member = 1;

			foreach (string line in members.Split('\n'))
			{
				string name = line.Substring(2);
				char kind = char.ToLowerInvariant(line[0]);
				JsObject o = kind == line[0] ? Proto : Constructor;
				int first = member++;
				Class.NameMember(first, name);

				if (kind == 'm')
				{
					Runtime.AddMethod(o, name, line[1] - '0', Runtime.NativeOf(Class, first));
					continue;
				}

				Native setter = null;

				if (kind == 'p' || kind == 'q')
				{
					Class.NameMember(member, name);
					setter = Runtime.NativeOf(Class, member++);
				}

				Native getter = Runtime.NativeOf(Class, first);
				Runtime.AddProperty(o, name, getter, setter);

				if (kind == 'q' || kind == 's')
					Runtime.AddMethod(o, "get" + char.ToUpperInvariant(name[0]) + name.Substring(1), 1, getter);
			}
		}
	}
}
