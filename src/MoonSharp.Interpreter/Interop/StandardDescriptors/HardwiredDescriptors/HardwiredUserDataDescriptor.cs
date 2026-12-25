using System;
using System.Diagnostics.CodeAnalysis;
using MoonSharp.Interpreter.Interop.BasicDescriptors;

namespace MoonSharp.Interpreter.Interop.StandardDescriptors.HardwiredDescriptors
{
	public abstract class HardwiredUserDataDescriptor : DispatchingUserDataDescriptor
	{
		protected HardwiredUserDataDescriptor([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] Type T) : // for OldBindings
			base(T, "::hardwired::" + T.Name)
		{
			IsOldBinding = true;
		}

		/// <param name="T">The type this descriptor refers to.</param>
		/// <param name="rules">Which rules for hidden members the generator knew: 1 hides the accessors of a hidden property.</param>
		protected HardwiredUserDataDescriptor(Type T, int rules) :
			base(T, "::hardwired::" + T.Name)
		{
		}
	}
}
