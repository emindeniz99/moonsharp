using System;

namespace MoonSharp.Interpreter
{
	/// <summary>
	/// Shows scripts a member of a class of Unity or Godot that they do not see otherwise: a method that calls C# by a name
	/// in text, such as SendMessage, Invoke or StartCoroutine(string), or a static member that a class inherits, such as
	/// Destroy. On your class, or on the assembly for a class that you cannot edit:
	/// <c>[assembly: MoonSharpShowMember(typeof(GameObject), "SendMessage")]</c>. It holds for derived classes too.
	/// <see cref="MoonSharpHideMemberAttribute"/> for the same name wins. In code: <see cref="UserData.ShowMember"/>.
	/// </summary>
	[AttributeUsage(AttributeTargets.Class | AttributeTargets.Assembly, Inherited = true, AllowMultiple = true)]
	public sealed class MoonSharpShowMemberAttribute : Attribute
	{
		/// <summary>
		/// Gets the name of the member to be shown.
		/// </summary>
		public string MemberName { get; private set; }

		/// <summary>
		/// Initializes a new instance of the <see cref="MoonSharpShowMemberAttribute"/> class.
		/// </summary>
		/// <param name="memberName">Name of the member to show, with all its overloads.</param>
		public MoonSharpShowMemberAttribute(string memberName)
		{
			MemberName = memberName;
		}

		/// <summary>
		/// Gets the class that has the member, or null for the class that the attribute is on.
		/// </summary>
		public Type Type { get; private set; }

		/// <summary>
		/// Initializes a new instance of the <see cref="MoonSharpShowMemberAttribute"/> class, for an assembly.
		/// </summary>
		/// <param name="type">The class.</param>
		/// <param name="memberName">Name of the member to show on it and on classes that derive from it, with all its overloads.</param>
		public MoonSharpShowMemberAttribute(Type type, string memberName)
		{
			Type = type;
			MemberName = memberName;
		}
	}
}
