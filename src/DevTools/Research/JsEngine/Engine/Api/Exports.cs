using System;

namespace JsEngine
{
	/// <summary>
	/// Scripts may use the public members of this class, struct, enum or delegate type. A source generator writes the code for it, and <c>JsExports.AddTo(engine)</c>
	/// gives it to an engine. At an assembly it names types of somebody else: <c>[assembly: JsExport(typeof(Vector3))]</c>.
	/// </summary>
	[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Enum | AttributeTargets.Delegate | AttributeTargets.Interface | AttributeTargets.Assembly, AllowMultiple = true, Inherited = false)]
	public sealed class JsExportAttribute : Attribute
	{
		/// <summary>For the type that it stands at.</summary>
		public JsExportAttribute() { }

		/// <summary>For an assembly: these types.</summary>
		public JsExportAttribute(params Type[] types) { Types = types; }

		/// <summary>The types, null at a type itself.</summary>
		public Type[] Types { get; }
	}

	/// <summary>Not for scripts, although it is public.</summary>
	[AttributeUsage(AttributeTargets.Constructor | AttributeTargets.Method | AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Event)]
	public sealed class JsHiddenAttribute : Attribute { }

	/// <summary>The name that scripts use. Without it a member has its C# name with a small first letter, and a type has its own name.</summary>
	[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Enum | AttributeTargets.Method | AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Event)]
	public sealed class JsNameAttribute : Attribute
	{
		/// <summary>The name for scripts.</summary>
		public JsNameAttribute(string name) { Name = name; }

		/// <summary>The name for scripts.</summary>
		public string Name { get; }
	}
}
