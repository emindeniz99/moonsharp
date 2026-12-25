using System;

namespace JsEngine
{
	/// <summary>
	/// Scripts may use the public members of this class, struct or enum, and this delegate type may be a function of a script. At an assembly it names types of
	/// somebody else: <c>[assembly: JsExport(typeof(Vector3))]</c>.
	/// </summary>
	[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Enum | AttributeTargets.Delegate | AttributeTargets.Interface | AttributeTargets.Assembly, AllowMultiple = true, Inherited = false)]
	public sealed class JsExportAttribute : Attribute
	{
		/// <summary>For the type that it stands at.</summary>
		public JsExportAttribute() { }

		/// <summary>For types of other assemblies.</summary>
		public JsExportAttribute(params Type[] types) { Types = types; }

		/// <summary>The types of other assemblies, or null.</summary>
		public Type[] Types { get; }

		/// <summary>The name of the one type for scripts, if it is to be another one than in C#.</summary>
		public string Name { get; set; }

		/// <summary>The only members of the one type that scripts get, by their names in C#: <c>Only = new[] { nameof(Transform.position) }</c>. Constructors stay.</summary>
		public string[] Only { get; set; }

		/// <summary>More lines for the class in the types for TypeScript, such as methods that a script may have. Put it into <c>#if UNITY_EDITOR</c>.</summary>
		public string TypeScript { get; set; }
	}

	/// <summary>Not for scripts, although it is public.</summary>
	[AttributeUsage(AttributeTargets.Constructor | AttributeTargets.Method | AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Event)]
	public sealed class JsHiddenAttribute : Attribute { }

	/// <summary>The name that scripts use, in place of the C# name with a small first letter.</summary>
	[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Enum | AttributeTargets.Method | AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Event)]
	public sealed class JsNameAttribute : Attribute
	{
		/// <param name="name">The name in scripts.</param>
		public JsNameAttribute(string name) { Name = name; }

		/// <summary>The name in scripts.</summary>
		public string Name { get; }
	}
}
