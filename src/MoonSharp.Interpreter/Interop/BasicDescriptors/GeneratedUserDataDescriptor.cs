using System;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;

namespace MoonSharp.Interpreter.Interop.BasicDescriptors
{
	/// <summary>
	/// The base of the descriptors that MoonSharp.SourceGenerator writes. A class derived from it only adds members: the
	/// interpreter does not look for overrides of the methods of <see cref="DispatchingUserDataDescriptor"/> and may go
	/// past them. Derive a descriptor of your own from <see cref="DispatchingUserDataDescriptor"/>.
	/// </summary>
	[EditorBrowsable(EditorBrowsableState.Never)]
	public abstract class GeneratedUserDataDescriptor : DispatchingUserDataDescriptor
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="GeneratedUserDataDescriptor"/> class.
		/// </summary>
		/// <param name="type">The type this descriptor refers to.</param>
		protected GeneratedUserDataDescriptor([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] Type type) // for OldBindings
			: base(type)
		{
			IsOldBinding = true;
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="GeneratedUserDataDescriptor"/> class.
		/// </summary>
		/// <param name="type">The type this descriptor refers to.</param>
		/// <param name="rules">Which rules for hidden members the generator knew: 1 hides the accessors of a hidden property.</param>
		protected GeneratedUserDataDescriptor(Type type, int rules)
			: base(type)
		{
		}
	}
}
