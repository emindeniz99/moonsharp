using System;
using System.ComponentModel;

namespace JsEngine
{
	// Scripts may use the public members of this class, struct, enum or delegate type. At an assembly it names a type of somebody else, such as Vector3.
	[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Enum | AttributeTargets.Delegate | AttributeTargets.Interface | AttributeTargets.Assembly, AllowMultiple = true, Inherited = false)]
	public sealed class JsExportAttribute : Attribute
	{
		public JsExportAttribute() { }
		public JsExportAttribute(params Type[] types) { Types = types; }
		public Type[] Types { get; }
	}

	// Not for scripts, although it is public.
	[AttributeUsage(AttributeTargets.Constructor | AttributeTargets.Method | AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Event)]
	public sealed class JsHiddenAttribute : Attribute { }

	// The name that scripts use, in place of the C# name with a small first letter.
	[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Enum | AttributeTargets.Method | AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Event)]
	public sealed class JsNameAttribute : Attribute
	{
		public JsNameAttribute(string name) { Name = name; }
		public string Name { get; }
	}

	// The generator adds it to exported classes that are partial: the script's object for this one lies in it, so finding it takes no table.
	[EditorBrowsable(EditorBrowsableState.Never)]
	public interface IJsExported
	{
		object JsObject { get; set; }
	}

	// An error that no try of a script caught.
	public sealed class JsException : Exception
	{
		internal readonly Runtime Runtime;
		internal readonly Value Value;
		internal readonly bool Stopped; // by a limit of the host

		internal JsException(Runtime runtime, string message, Value value, bool stopped) : base(message)
		{
			Runtime = runtime;
			Value = value;
			Stopped = stopped;
		}
	}
}
