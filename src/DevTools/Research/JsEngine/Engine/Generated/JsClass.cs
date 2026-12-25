using System;
using System.ComponentModel;

namespace JsEngine.Generated
{
	// What the generator writes for each exported class: its members by number. One for each engine.
	[EditorBrowsable(EditorBrowsableState.Never)]
	public abstract class JsClass
	{
		public readonly string Name;
		public readonly Type Type;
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

		// Calls Method, Property .. of m for each member.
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
	[EditorBrowsable(EditorBrowsableState.Never)]
	public sealed class JsStruct
	{
		public readonly string Name;
		public readonly Type Type;
		internal readonly string[] FieldNames;
		internal Runtime Runtime;
		internal Name[] Fields;
		internal Shape Shape;

		public JsStruct(string name, Type type, params string[] fields)
		{
			Name = name;
			Type = type;
			FieldNames = fields;
		}
	}

	[EditorBrowsable(EditorBrowsableState.Never)]
	public struct JsMembers
	{
		internal Runtime Runtime;
		internal JsClass Class;
		internal JsObject Proto, Constructor;

		public JsTypes Types { get { return Runtime.Types; } }

		public void Method(int member, string name, int length, bool isStatic = false)
		{
			Class.NameMember(member, name);
			Runtime.AddMethod(isStatic ? Constructor : Proto, name, length, Runtime.NativeOf(Class, member));
		}

		// setter -1: it can only be read.
		public void Property(int getter, int setter, string name, bool isStatic = false)
		{
			Class.NameMember(getter, name);

			if (setter >= 0)
				Class.NameMember(setter, name);

			Runtime.AddProperty(isStatic ? Constructor : Proto, name, Runtime.NativeOf(Class, getter), setter < 0 ? null : Runtime.NativeOf(Class, setter));
		}
	}
}
