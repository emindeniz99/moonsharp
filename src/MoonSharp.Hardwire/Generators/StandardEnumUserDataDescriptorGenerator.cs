using System.CodeDom;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

namespace MoonSharp.Hardwire.Generators
{
	/// <summary>
	/// Enums need no code of their own: the descriptor reads the names and values.
	/// </summary>
	public class StandardEnumUserDataDescriptorGenerator : IHardwireGenerator
	{
		public string ManagedType
		{
			get { return "MoonSharp.Interpreter.Interop.StandardEnumUserDataDescriptor"; }
		}

		public CodeExpression[] Generate(Table table, HardwireCodeGenerationContext generatorContext, CodeTypeMemberCollection members)
		{
			return new CodeExpression[] { new CodeObjectCreateExpression(typeof(StandardEnumUserDataDescriptor), new CodeTypeOfExpression((string)table["$key"])) };
		}
	}
}
