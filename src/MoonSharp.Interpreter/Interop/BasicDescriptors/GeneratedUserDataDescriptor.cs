using System;
using System.ComponentModel;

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
		protected GeneratedUserDataDescriptor(Type type)
			: base(type)
		{
		}
	}
}
