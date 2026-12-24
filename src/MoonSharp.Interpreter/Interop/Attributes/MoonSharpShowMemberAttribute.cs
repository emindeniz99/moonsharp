using System;

namespace MoonSharp.Interpreter
{
	/// <summary>
	/// Shows scripts a member that a class inherits from a class of Unity or Godot and that they do not see otherwise:
	/// a method that calls C# by a name in text, such as SendMessage, Invoke or StartCoroutine(string), or a static member,
	/// such as Destroy. <see cref="MoonSharpHideMemberAttribute"/> for the same name wins.
	/// </summary>
	[AttributeUsage(AttributeTargets.Class, Inherited = true, AllowMultiple = true)]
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
	}
}
