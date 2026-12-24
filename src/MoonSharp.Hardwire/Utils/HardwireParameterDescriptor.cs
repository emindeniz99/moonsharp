using System;
using System.CodeDom;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop.BasicDescriptors;
using MoonSharp.Interpreter.Interop.StandardDescriptors.HardwiredDescriptors;

namespace MoonSharp.Hardwire.Utils
{
	public class HardwireParameterDescriptor
	{
		public CodeExpression Expression { get; private set; }
		public string ParamType { get; private set; }
		public bool HasDefaultValue { get; private set; }
		/// <summary>Whether the dump has the default value (dumps written before it was added do not).</summary>
		public bool IsDefaultValueKnown { get; private set; }
		public bool IsOut { get; private set; }
		public bool IsRef { get; private set; }
		/// <summary>A ref parameter that C# declares as "in": the argument takes no modifier.</summary>
		public bool IsIn { get; private set; }
		public string TempVarName { get; private set; }

		public HardwireParameterDescriptor(Table tpar)
		{
			CodeExpression ename = new CodePrimitiveExpression(tpar.Get("name").String);
			CodeExpression etype = new CodeTypeOfExpression(tpar.Get("origtype").String);
			CodeExpression hasDefaultValue = new CodePrimitiveExpression(tpar.Get("default").Boolean);
			CodeExpression defaultValue = tpar.Get("default").Boolean ? GetDefaultValue(tpar) :
				(CodeExpression)(new CodePrimitiveExpression(null));
			CodeExpression isOut = new CodePrimitiveExpression(tpar.Get("out").Boolean);
			CodeExpression isRef = new CodePrimitiveExpression(tpar.Get("ref").Boolean);
			CodeExpression isVarArg = new CodePrimitiveExpression(tpar.Get("varargs").Boolean);
			CodeExpression restrictType = tpar.Get("restricted").Boolean ? (CodeExpression)(new CodeTypeOfExpression(tpar.Get("type").String)) :
				(CodeExpression)(new CodePrimitiveExpression(null));

			Expression = new CodeObjectCreateExpression(typeof(ParameterDescriptor), new CodeExpression[] {
					ename, etype, hasDefaultValue, defaultValue, isOut, isRef,
					isVarArg }
			);

			ParamType = tpar.Get("origtype").String;
			HasDefaultValue = tpar.Get("default").Boolean;
			IsDefaultValueKnown = tpar.Get("defaultcode").Type == DataType.String;
			IsOut = tpar.Get("out").Boolean;
			IsRef = tpar.Get("ref").Boolean;
			IsIn = tpar.Get("in").CastToBool();
		}

		/// <summary>
		/// The default value, or a marker when the dump does not have it: the generated code then leaves out the
		/// last arguments, which cannot skip one in the middle.
		/// </summary>
		private static CodeExpression GetDefaultValue(Table tpar)
		{
			DynValue code = tpar.Get("defaultcode");

			if (code.Type != DataType.String)
				return new CodeObjectCreateExpression(typeof(DefaultValue));

			TypeCode typeCode = (TypeCode)Enum.Parse(typeof(TypeCode), code.String);

			if (typeCode == TypeCode.Empty)
				return new CodeDefaultValueExpression(new CodeTypeReference(tpar.Get("origtype").String));

			object value = Convert.ChangeType(tpar.Get("defaultvalue").String, typeCode, CultureInfo.InvariantCulture);
			return new CodeCastExpression(tpar.Get("defaulttype").String, new CodePrimitiveExpression(value));
		}

		public static List<HardwireParameterDescriptor> LoadDescriptorsFromTable(Table t)
		{
			List<HardwireParameterDescriptor> list = new List<HardwireParameterDescriptor>();

			for (int i = 1; i <= t.Length; i++)
			{
				list.Add(new HardwireParameterDescriptor(t.Get(i).Table));
			}

			return list;
		}


		public void SetTempVar(string varName)
		{
			if (!IsOut && !IsRef)
				throw new InvalidOperationException("ReplaceExprWithVar on byval param");

			TempVarName = varName;
		}
	}
}
