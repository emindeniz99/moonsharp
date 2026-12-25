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

		// Message has the place in it. Text is without it, Name the kind, such as TypeError, or null for throw 5. Line and Column count from 1; 0 when nobody
		// knows. ScriptStack has the functions of the script, StackTrace those of C#.
		public string Text { get; }
		public string Name { get; }
		public string File { get; }
		public int Line { get; }
		public int Column { get; }
		public string ScriptStack { get; }

		internal JsException(Runtime runtime, JsError error, Value value, bool stopped) : base(error.Message)
		{
			Text = error.Text ?? error.Message;
			Name = error.Name;
			File = error.File;
			Line = error.Line;
			Column = error.Column;
			ScriptStack = error.ScriptStack ?? error.Message;
			Runtime = runtime;
			Value = value;
			Stopped = stopped;
		}
	}
}
