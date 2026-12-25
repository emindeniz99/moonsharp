using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace MoonSharp.SourceGenerator
{
	/// <summary>
	/// The conversion helpers generated code calls, written once per assembly into GeneratedUserData and
	/// only when used. Each one has a typed fast path for the common case and otherwise defers to
	/// DynValue.ToObject(Type) / DynValue.FromObject, the conversions the reflection descriptors use, so
	/// results and error texts match them (custom converters included).
	/// </summary>
	sealed class Helpers
	{
		// NumericConversions.Round: from 2^52 on every double is whole, and IL2CPP's Math.Round, which
		// Convert.ToInt64 uses, makes an odd one even there.
		const string Rounded = "(global::System.Math.Abs(d) < 4503599627370496.0 ? global::System.Math.Round(d) : d)";
		const string WholeToInt64 = "(long)" + Rounded;
		const string WholeToUInt64 = "(ulong)" + Rounded;

		readonly KnownSymbols m_Known;
		readonly SortedDictionary<string, string> m_Used = new SortedDictionary<string, string>(System.StringComparer.Ordinal);
		readonly Dictionary<string, int> m_Numbers = new Dictionary<string, int>();

		public Helpers(KnownSymbols known)
		{
			m_Known = known;
		}

		public IEnumerable<string> Code { get { return m_Used.Values; } }

		/// <summary>
		/// Script -> CLR for argument <paramref name="i"/> of <c>args</c>: what the reflection
		/// descriptors give, read without creating a DynValue when the argument has the type the fast path takes
		/// (CallbackArguments.TypeAt, NumberAt, ...). <paramref name="parameter"/> is its name in an error, or null when
		/// <c>name</c> gives it.
		/// </summary>
		public string ToClrArgument(ITypeSymbol t, string i, string prefix, string parameter)
		{
			string name = Names.Of(t);
			string a = "args, " + i;
			string argument = parameter == null ? "name" : "\"" + parameter + "\"";
			string n = a + ", " + argument;

			switch (t.SpecialType)
			{
				case SpecialType.System_Double: return UseArgument(prefix, "ToDouble", n, NumberArgumentHelper("double", "ToDouble", null, null, "d"));
				case SpecialType.System_Single: return UseArgument(prefix, "ToSingle", n, NumberArgumentHelper("float", "ToSingle", null, null, "(float)d"));
				case SpecialType.System_Int32: return UseArgument(prefix, "ToInt32", n, NumberArgumentHelper("int", "ToInt32", "-2147483648.0", "2147483647.0", "global::System.Convert.ToInt32(d)", integral: "int.MinValue, int.MaxValue"));
				case SpecialType.System_UInt32: return UseArgument(prefix, "ToUInt32", n, NumberArgumentHelper("uint", "ToUInt32", "0.0", "4294967295.0", "global::System.Convert.ToUInt32(d)", integral: "0, uint.MaxValue"));
				case SpecialType.System_Int16: return UseArgument(prefix, "ToInt16", n, NumberArgumentHelper("short", "ToInt16", "-32768.0", "32767.0", "global::System.Convert.ToInt16(d)", integral: "short.MinValue, short.MaxValue"));
				case SpecialType.System_UInt16: return UseArgument(prefix, "ToUInt16", n, NumberArgumentHelper("ushort", "ToUInt16", "0.0", "65535.0", "global::System.Convert.ToUInt16(d)", integral: "0, ushort.MaxValue"));
				case SpecialType.System_SByte: return UseArgument(prefix, "ToSByte", n, NumberArgumentHelper("sbyte", "ToSByte", "-128.0", "127.0", "global::System.Convert.ToSByte(d)", integral: "sbyte.MinValue, sbyte.MaxValue"));
				case SpecialType.System_Byte: return UseArgument(prefix, "ToByte", n, NumberArgumentHelper("byte", "ToByte", "0.0", "255.0", "global::System.Convert.ToByte(d)", integral: "0, byte.MaxValue"));
				case SpecialType.System_Int64: return UseArgument(prefix, "ToInt64", n, NumberArgumentHelper("long", "ToInt64", "-9223372036854775808.0", null, WholeToInt64, "d < 9223372036854775808.0", integral: "long.MinValue, long.MaxValue"));
				case SpecialType.System_UInt64: return UseArgument(prefix, "ToUInt64", n, NumberArgumentHelper("ulong", "ToUInt64", "0.0", null, WholeToUInt64, "d < 18446744073709551616.0", integral: "0, long.MaxValue"));
				case SpecialType.System_Boolean: return UseArgument(prefix, "ToBoolean", n, SimpleArgument("bool", "ToBoolean", "Boolean", "args.BooleanAt(i)"));
				case SpecialType.System_String: return UseArgument(prefix, "ToStringValue", n, SimpleArgument("string", "ToStringValue", "String", "args.StringAt(i)"));
				case SpecialType.System_Object: return UseArgument(prefix, "ToObjectValue", n, ObjectArgumentHelper());
			}

			if (t.TypeKind == TypeKind.Enum && !KnownSymbols.IsObsoleteError(t))
			{
				UseArgument(prefix, "ToUserDataValue", n, UserDataArgumentHelper(true)); // the enum's helper calls it
				return UseArgument(prefix, EnumHelperName(t), n, EnumHelper((INamedTypeSymbol)t));
			}

			if (KnownSymbols.Is(t, m_Known.Table))
				return UseArgument(prefix, "ToTable", n, SimpleArgument("global::MoonSharp.Interpreter.Table", "ToTable", "Table", "args.TableAt(i)"));
			if (KnownSymbols.Is(t, m_Known.Closure))
				return UseArgument(prefix, "ToClosure", n, SimpleArgument("global::MoonSharp.Interpreter.Closure", "ToClosure", "Function", "args.FunctionAt(i)"));

			bool nullable = t.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;

			if (KnownSymbols.Is(t, m_Known.DynValue))
				return UseArgument(prefix, "ToDynValue", n, DynValueArgumentHelper());

			if (t.TypeKind == TypeKind.Class || t.TypeKind == TypeKind.Interface)
				return UseArgument(prefix, "ToUserData<" + name + ">", n, UserDataArgumentHelper(false));

			if (t.TypeKind == TypeKind.Struct && !nullable && t.SpecialType == SpecialType.None)
				return UseArgument(prefix, "ToUserDataValue<" + name + ">", n, UserDataArgumentHelper(true));

			// Dynamic, nullable, decimal, char, arrays, delegates: the general conversion. "dynamic" is no type to C#'s typeof.
			NoConv(); // TypeOf is written with the first helper
			return "((" + name + ")args.ToObject(" + i + ", " + prefix + "TypeOf<" + (t.TypeKind == TypeKind.Dynamic ? "object" : name) + ">.Value, " + argument + "))";
		}

		/// <summary>CLR -> script: an expression converting <paramref name="x"/> as ClrToScriptConversions.ObjectToDynValue does.</summary>
		public string FromClr(ITypeSymbol t, string x, string prefix)
		{
			// Without the cast C# would bind the conversion at run time.
			if (t.TypeKind == TypeKind.Dynamic)
				x = "(object)" + x;

			switch (t.SpecialType)
			{
				case SpecialType.System_Boolean: return Use(prefix, "FromBoolean", "script, " + x, FromHelper("bool", "FromBoolean", "(x ? global::MoonSharp.Interpreter.DynValue.True : global::MoonSharp.Interpreter.DynValue.False)"));
				case SpecialType.System_String: return Use(prefix, "FromString", "script, " + x, FromStringHelper());
				case SpecialType.System_Char: return Use(prefix, "FromChar", "script, " + x, FromHelper("char", "FromChar", "global::MoonSharp.Interpreter.DynValue.NewString(x.ToString())"));
				case SpecialType.System_Double: return Use(prefix, "FromDouble", "script, " + x, FromHelper("double", "FromDouble", "global::MoonSharp.Interpreter.DynValue.NewNumber(x)"));
				case SpecialType.System_Single: return Use(prefix, "FromSingle", "script, " + x, FromHelper("float", "FromSingle", "global::MoonSharp.Interpreter.DynValue.NewNumber(x)"));
				case SpecialType.System_Decimal: return Use(prefix, "FromDecimal", "script, " + x, FromHelper("decimal", "FromDecimal", "global::MoonSharp.Interpreter.DynValue.NewNumber((double)x)"));
				case SpecialType.System_Int32: return Use(prefix, "FromInt32", "script, " + x, FromHelper("int", "FromInt32", "global::MoonSharp.Interpreter.DynValue.NewNumber(x)"));
				case SpecialType.System_UInt32: return Use(prefix, "FromUInt32", "script, " + x, FromHelper("uint", "FromUInt32", "global::MoonSharp.Interpreter.DynValue.NewNumber(x)"));
				case SpecialType.System_Int16: return Use(prefix, "FromInt16", "script, " + x, FromHelper("short", "FromInt16", "global::MoonSharp.Interpreter.DynValue.NewNumber(x)"));
				case SpecialType.System_UInt16: return Use(prefix, "FromUInt16", "script, " + x, FromHelper("ushort", "FromUInt16", "global::MoonSharp.Interpreter.DynValue.NewNumber(x)"));
				case SpecialType.System_SByte: return Use(prefix, "FromSByte", "script, " + x, FromHelper("sbyte", "FromSByte", "global::MoonSharp.Interpreter.DynValue.NewNumber(x)"));
				case SpecialType.System_Byte: return Use(prefix, "FromByte", "script, " + x, FromHelper("byte", "FromByte", "global::MoonSharp.Interpreter.DynValue.NewNumber(x)"));
				case SpecialType.System_Int64: return Use(prefix, "FromInt64", "script, " + x, FromHelper("long", "FromInt64",
					"(script != null && script.Options.ExactInt64Interop) ? global::MoonSharp.Interpreter.LuaInt64.NewDynValue(x) : global::MoonSharp.Interpreter.DynValue.NewNumber(x)"));
				case SpecialType.System_UInt64: return Use(prefix, "FromUInt64", "script, " + x, FromHelper("ulong", "FromUInt64",
					"(script != null && script.Options.ExactInt64Interop) ? global::MoonSharp.Interpreter.LuaUInt64.NewDynValue(x) : x <= long.MaxValue ? global::MoonSharp.Interpreter.DynValue.NewNumber((long)x) : global::MoonSharp.Interpreter.DynValue.NewNumber(x)"));
			}

			if (KnownSymbols.Is(t, m_Known.DynValue))
				return "(" + x + " ?? global::MoonSharp.Interpreter.DynValue.Nil)";

			return "global::MoonSharp.Interpreter.DynValue.FromObject(script, " + x + ")";
		}

		/// <summary>
		/// CLR -> script for the result of a method or the value of a member: <see cref="FromClr"/>, except that it
		/// goes back through ScriptExecutionContext.Return (the generated code's <c>context</c>), which hands it to
		/// the VM without a DynValue when the VM made the call.
		/// </summary>
		public string FromClrResult(ITypeSymbol t, string x, string prefix)
		{
			// Without the cast C# would bind the conversion at run time.
			if (t.TypeKind == TypeKind.Dynamic)
				x = "(object)" + x;

			string ctx = "context, script, " + x;

			switch (t.SpecialType)
			{
				case SpecialType.System_String: return Use(prefix, "ReturnString", ctx, ReturnStringHelper());
				case SpecialType.System_Double: return Use(prefix, "ReturnDouble", ctx, ReturnHelper("double", "ReturnDouble", "x"));
				case SpecialType.System_Single: return Use(prefix, "ReturnSingle", ctx, ReturnHelper("float", "ReturnSingle", "x"));
				case SpecialType.System_Int32: return Use(prefix, "ReturnInt32", ctx, ReturnHelper("int", "ReturnInt32", "x", make: "NewNumber("));
				case SpecialType.System_UInt32: return Use(prefix, "ReturnUInt32", ctx, ReturnHelper("uint", "ReturnUInt32", "x", make: "NewNumber("));
				case SpecialType.System_Int16: return Use(prefix, "ReturnInt16", ctx, ReturnHelper("short", "ReturnInt16", "x", make: "NewNumber("));
				case SpecialType.System_UInt16: return Use(prefix, "ReturnUInt16", ctx, ReturnHelper("ushort", "ReturnUInt16", "x", make: "NewNumber("));
				case SpecialType.System_SByte: return Use(prefix, "ReturnSByte", ctx, ReturnHelper("sbyte", "ReturnSByte", "x", make: "NewNumber("));
				case SpecialType.System_Byte: return Use(prefix, "ReturnByte", ctx, ReturnHelper("byte", "ReturnByte", "x", make: "NewNumber("));
				case SpecialType.System_Decimal: return Use(prefix, "ReturnDecimal", ctx, ReturnHelper("decimal", "ReturnDecimal", "(double)x"));
				case SpecialType.System_Int64: return Use(prefix, "ReturnInt64", ctx, ReturnHelper("long", "ReturnInt64", "x", make: "NewNumber(", exact: "LuaInt64"));
				case SpecialType.System_UInt64: return Use(prefix, "ReturnUInt64", ctx, ReturnHelper("ulong", "ReturnUInt64", "(double)x", exact: "LuaUInt64", first: "			if (x <= long.MaxValue) return context != null ? context.Return((long)x) : global::MoonSharp.Interpreter.DynValue.NewNumber((long)x);\n"));
				case SpecialType.System_Char: return Use(prefix, "ReturnChar", ctx, ReturnHelper("char", "ReturnChar", "x.ToString()", make: "NewString("));
				case SpecialType.System_Boolean: return FromClr(t, x, prefix);
			}

			if (KnownSymbols.Is(t, m_Known.DynValue))
				return FromClr(t, x, prefix);

			// Of its own per enum: C# has no conversion from a generic enum to long.
			if (t.TypeKind == TypeKind.Enum && !KnownSymbols.IsObsoleteError(t))
			{
				string name = NumberedName("ReturnEnum", t);
				return Use(prefix, name, ctx, ReturnEnumHelper(Names.Of(t), name));
			}

			// Of its own too: a box in place is about 90 bytes of code for each member.
			if (t.IsValueType)
			{
				string name = NumberedName("ReturnStruct", t);
				return Use(prefix, name, ctx, "		[global::System.Obsolete]\n" + ReturnObjectHelper(Names.Of(t), name)); // the struct can be obsolete
			}

			return Use(prefix, "ReturnObject", ctx, ReturnObjectHelper("object", "ReturnObject"));
		}

		/// <summary>
		/// Whether an optional parameter takes its default value from argument <paramref name="i"/> of
		/// <c>args</c>: DynValueToObjectOfNonByRefType returns the default for a missing argument, and for nil
		/// when the parameter is a non-nullable value type. Null when the default is never used that way
		/// (DynValue and object parameters).
		/// </summary>
		public string TakesDefaultArgument(ITypeSymbol t, string i, string prefix)
		{
			if (KnownSymbols.Is(t, m_Known.DynValue) || t.SpecialType == SpecialType.System_Object)
				return null;

			NoConv();
			string type = "args.TypeAt(" + i + ")";
			bool valueType = t.IsValueType && t.OriginalDefinition.SpecialType != SpecialType.System_Nullable_T;
			string test = valueType
				? "(" + type + " == global::MoonSharp.Interpreter.DataType.Void || " + type + " == global::MoonSharp.Interpreter.DataType.Nil)"
				: type + " == global::MoonSharp.Interpreter.DataType.Void";

			return "(" + test + " && " + prefix + "NoConv(" + type + ", " + prefix + "TypeOf<" + Names.Of(t) + ">.Value))";
		}

		// Argument helpers overload the DynValue ones by name, so they are kept under their own key.
		string UseArgument(string prefix, string name, string args, string code)
		{
			int generic = name.IndexOf('<');
			string key = (generic < 0 ? name : name.Substring(0, generic)) + "(args)";

			if (!m_Used.ContainsKey(key))
				m_Used[key] = code;

			return prefix + name + "(" + args + ")";
		}

		string Use(string prefix, string name, string args, string code)
		{
			int generic = name.IndexOf('<');
			string key = generic < 0 ? name : name.Substring(0, generic);

			if (!m_Used.ContainsKey(key))
				m_Used[key] = code;

			return prefix + name + "(" + args + ")";
		}

		void NoConv()
		{
			if (!m_Used.ContainsKey("NoConv"))
			{
				m_Used["NoConv"] =
@"		/// <summary>Whether no custom converter is registered for this script type and CLR type.</summary>
		internal static bool NoConv(global::MoonSharp.Interpreter.DataType from, global::System.Type to)
		{
			return global::MoonSharp.Interpreter.Script.GlobalOptions.CustomConverters.GetScriptToClrCustomConversion(from, to) == null;
		}
";
			}
		}

		// The number where it lies, which is nearly every argument: the rules for the rest come after it.
		// A method of its own, so that it is small enough to become part of the code that calls it.
		static string InPlaceFirst(string under, string type, string name)
		{
			string read = "TryGetInt32", local = "int", test = "", cast = under == type ? "" : "(" + type + ")";

			switch (under)
			{
				case "double": read = "TryGetDouble"; local = "double"; break;
				case "float": read = "TryGetDouble"; local = "double"; cast = "(float)"; break;
				case "int": break;
				case "long": read = "TryGetInt64"; local = "long"; break;
				case "ulong": read = "TryGetInt64"; local = "long"; test = " && at >= 0"; cast = "(" + type + ")"; break;
				case "uint": read = "TryGetInt64"; local = "long"; test = " && at >= 0 && at <= uint.MaxValue"; cast = "(" + type + ")"; break;
				default: test = " && at >= " + under + ".MinValue && at <= " + under + ".MaxValue"; cast = "(" + type + ")"; break;
			}

			return Header(type, name) +
"			" + local + " at;\n" +
"			return args." + read + "(i, out at)" + test + " ? " + cast + "at : " + name + "Else(args, i, name);\n" +
"		}\n" + Header(type, name + "Else");
		}

		static string Header(string type, string name)
		{
			return
"		internal static " + type + " " + name + "(global::MoonSharp.Interpreter.CallbackArguments args, int i, object name)\n" +
"		{\n";
		}

		string NumberArgumentHelper(string type, string name, string min, string max, string convert, string extraTest = null, string integral = null)
		{
			NoConv();
			var tests = new List<string>();
			if (min != null) tests.Add("d >= " + min);
			if (max != null) tests.Add("d <= " + max);
			if (extraTest != null) tests.Add(extraTest);
			string body = tests.Count == 0
				? "				return " + convert + ";\n"
				: "				if (" + string.Join(" && ", tests) + ")\n					return " + convert + ";\n";

			return
InPlaceFirst(type, type, name) +
"			if (args.TypeAt(i) == global::MoonSharp.Interpreter.DataType.Number && NoConv(global::MoonSharp.Interpreter.DataType.Number, TypeOf<" + type + ">.Value))\n" +
"			{\n" +
"				double d = args.NumberAt(i);\n" +
(integral != null ? "				long n;\n				if (args.MayHaveIntegers && args.TryGetIntegral(i, " + integral + ", name, out n)) return unchecked((" + type + ")n);\n" : "") +
body +
"			}\n" +
"			return (" + type + ")args.ToObject(i, TypeOf<" + type + ">.Value, name);\n" +
"		}\n";
		}

		string SimpleArgument(string type, string name, string dataType, string read)
		{
			NoConv();
			return
Header(type, name) + (dataType == "Boolean" ? "" :
"			return args.TryGetObject(i, global::MoonSharp.Interpreter.DataType." + dataType + ") as " + type + " ?? " + name + "Else(args, i, name);\n" +
"		}\n" + Header(type, name + "Else")) +
"			if (args.TypeAt(i) == global::MoonSharp.Interpreter.DataType." + dataType + " && NoConv(global::MoonSharp.Interpreter.DataType." + dataType + ", TypeOf<" + type + ">.Value))\n" +
"				return " + read + ";\n" +
"			return (" + type + ")args.ToObject(i, TypeOf<" + type + ">.Value, name);\n" +
"		}\n";
		}

		string ObjectArgumentHelper()
		{
			NoConv();
			return
"		internal static object ToObjectValue(global::MoonSharp.Interpreter.CallbackArguments args, int i, object name)\n" +
"		{\n" +
"			global::MoonSharp.Interpreter.DataType type = args.TypeAt(i);\n" +
"			if (NoConv(type, TypeOf<object>.Value))\n" +
"			{\n" +
"				long n;\n" +
"				if (type == global::MoonSharp.Interpreter.DataType.Number) return args.MayHaveIntegers && args.TryGetInteger(i, out n) ? n : (object)args.NumberAt(i);\n" +
"				if (type == global::MoonSharp.Interpreter.DataType.String) return args.StringAt(i);\n" +
"				if (type == global::MoonSharp.Interpreter.DataType.UserData && args.UserDataAt(i).Object != null) return args.UserDataAt(i).Object;\n" +
"			}\n" +
"			return args.ToObject(i, TypeOf<object>.Value, name);\n" +
"		}\n";
		}

		string UserDataArgumentHelper(bool valueType)
		{
			NoConv();
			string name = valueType ? "ToUserDataValue" : "ToUserData";
			string constraint = valueType ? "struct" : "class";
			return
"		internal static T " + name + "<T>(global::MoonSharp.Interpreter.CallbackArguments args, int i, object name) where T : " + constraint + "\n" +
"		{\n" +
"			global::MoonSharp.Interpreter.UserData ud = args.TryGetObject(i, global::MoonSharp.Interpreter.DataType.UserData) as global::MoonSharp.Interpreter.UserData;\n" +
"			if (ud == null && args.TypeAt(i) == global::MoonSharp.Interpreter.DataType.UserData && NoConv(global::MoonSharp.Interpreter.DataType.UserData, TypeOf<T>.Value))\n" +
"				ud = args.UserDataAt(i);\n" +
"			if (ud != null)\n" +
"			{\n" +
"				object o = ud.Object;\n" +
"				if (o is T && ud.Descriptor.IsTypeCompatible(TypeOf<T>.Value, o))\n" +
"					return (T)o;\n" +
"			}\n" +
"			return (T)args.ToObject(i, TypeOf<T>.Value, name);\n" +
"		}\n";
		}

		static string ReturnHelper(string type, string name, string value, string make = "NewNumber(", string exact = null, string first = "")
		{
			// As FromHelper: a custom converter for the CLR type wins.
			return
"		internal static global::MoonSharp.Interpreter.DynValue " + name + "(global::MoonSharp.Interpreter.ScriptExecutionContext context, global::MoonSharp.Interpreter.Script script, " + type + " x)\n" +
"		{\n" +
"			var conv = global::MoonSharp.Interpreter.Script.GlobalOptions.CustomConverters.GetClrToScriptCustomConversion(TypeOf<" + type + ">.Value);\n" +
"			if (conv != null)\n" +
"			{\n" +
"				var r = conv(script, x);\n" +
"				if (r != null) return r;\n" +
"			}\n" +
(exact != null ? "			if (script != null && script.Options.ExactInt64Interop) return global::MoonSharp.Interpreter." + exact + ".NewDynValue(x);\n" : "") +
first +
"			return context != null ? context.Return(" + value + ") : global::MoonSharp.Interpreter.DynValue." + make + value + ");\n" +
"		}\n";
		}

		/// <summary>
		/// The results of a method with ref and out parameters, each converted as <see cref="FromClr"/> does.
		/// </summary>
		public string ReturnSeveral(string[] values, string prefix)
		{
			string[] numbers = values.Select((v, i) => (i + 1).ToString()).ToArray();
			string name = "Return" + values.Length + "<" + string.Join(", ", numbers.Select(n => "T" + n)) + ">";
			string code =
"		internal static global::MoonSharp.Interpreter.DynValue " + name + "(global::MoonSharp.Interpreter.ScriptExecutionContext context, global::MoonSharp.Interpreter.Script script, "
	+ string.Join(", ", numbers.Select(n => "T" + n + " x" + n)) + ")\n" +
"		{\n" +
"			if (context != null) return context.Return(" + string.Join(", ", numbers.Select(n => "x" + n)) + ");\n" +
"			return global::MoonSharp.Interpreter.DynValue.NewTuple(" + string.Join(", ", numbers.Select(n => "global::MoonSharp.Interpreter.DynValue.FromObject(script, x" + n + ")")) + ");\n" +
"		}\n";
			string call = Use(prefix, name, "context, script, " + string.Join(", ", values), code);
			// C# finds the types.
			return call.Replace(name, "Return" + values.Length);
		}

		static string ReturnObjectHelper(string type, string name)
		{
			return
"		internal static global::MoonSharp.Interpreter.DynValue " + name + "(global::MoonSharp.Interpreter.ScriptExecutionContext context, global::MoonSharp.Interpreter.Script script, " + type + " x)\n" +
"		{\n" +
"			return context != null ? context.Return((object)x) : global::MoonSharp.Interpreter.DynValue.FromObject(script, x);\n" +
"		}\n";
		}

		static string ReturnEnumHelper(string type, string name)
		{
			return
"		internal static global::MoonSharp.Interpreter.DynValue " + name + "(global::MoonSharp.Interpreter.ScriptExecutionContext context, global::MoonSharp.Interpreter.Script script, " + type + " x)\n" +
"		{\n" +
"			return context != null ? context.ReturnEnum(TypeOf<" + type + ">.Value, unchecked((long)x)) : global::MoonSharp.Interpreter.DynValue.FromObject(script, x);\n" +
"		}\n";
		}

		static string ReturnStringHelper()
		{
			return
"		internal static global::MoonSharp.Interpreter.DynValue ReturnString(global::MoonSharp.Interpreter.ScriptExecutionContext context, global::MoonSharp.Interpreter.Script script, string x)\n" +
"		{\n" +
"			if (x == null) return global::MoonSharp.Interpreter.DynValue.Nil;\n" +
"			var conv = global::MoonSharp.Interpreter.Script.GlobalOptions.CustomConverters.GetClrToScriptCustomConversion(TypeOf<string>.Value);\n" +
"			if (conv != null)\n" +
"			{\n" +
"				var r = conv(script, x);\n" +
"				if (r != null) return r;\n" +
"			}\n" +
"			return context != null ? context.Return(x) : global::MoonSharp.Interpreter.DynValue.NewString(x);\n" +
"		}\n";
		}

		string DynValueArgumentHelper()
		{
			NoConv();
			return
"		internal static global::MoonSharp.Interpreter.DynValue ToDynValue(global::MoonSharp.Interpreter.CallbackArguments args, int i, object name)\n" +
"		{\n" +
"			global::MoonSharp.Interpreter.DynValue v = args.RawGet(i, false) ?? global::MoonSharp.Interpreter.DynValue.Void;\n" +
"			return NoConv(v.Type, TypeOf<global::MoonSharp.Interpreter.DynValue>.Value) ? v : (global::MoonSharp.Interpreter.DynValue)args.ToObject(i, TypeOf<global::MoonSharp.Interpreter.DynValue>.Value, name);\n" +
"		}\n";
		}

		string EnumHelperName(ITypeSymbol t)
		{
			return NumberedName("ToEnum", t);
		}

		string NumberedName(string start, ITypeSymbol t)
		{
			string fq = Names.Of(t);
			int number;

			if (!m_Numbers.TryGetValue(fq, out number))
				m_Numbers[fq] = number = m_Numbers.Count;

			return start + number + "_" + Names.Sanitize(t.Name);
		}

		string EnumHelper(INamedTypeSymbol t)
		{
			NoConv();
			string type = Names.Of(t);
			string under = Names.Of(t.EnumUnderlyingType);
			string min, max, convert, range, extra = null;

			switch (t.EnumUnderlyingType.SpecialType)
			{
				case SpecialType.System_Int32: range = "int.MinValue, int.MaxValue"; min = "-2147483648.0"; max = "2147483647.0"; convert = "global::System.Convert.ToInt32(d)"; break;
				case SpecialType.System_UInt32: range = "0, uint.MaxValue"; min = "0.0"; max = "4294967295.0"; convert = "global::System.Convert.ToUInt32(d)"; break;
				case SpecialType.System_Int16: range = "short.MinValue, short.MaxValue"; min = "-32768.0"; max = "32767.0"; convert = "global::System.Convert.ToInt16(d)"; break;
				case SpecialType.System_UInt16: range = "0, ushort.MaxValue"; min = "0.0"; max = "65535.0"; convert = "global::System.Convert.ToUInt16(d)"; break;
				case SpecialType.System_SByte: range = "sbyte.MinValue, sbyte.MaxValue"; min = "-128.0"; max = "127.0"; convert = "global::System.Convert.ToSByte(d)"; break;
				case SpecialType.System_Byte: range = "0, byte.MaxValue"; min = "0.0"; max = "255.0"; convert = "global::System.Convert.ToByte(d)"; break;
				case SpecialType.System_Int64: range = "long.MinValue, long.MaxValue"; min = "-9223372036854775808.0"; max = null; extra = "d < 9223372036854775808.0"; convert = WholeToInt64; break;
				default: range = "0, long.MaxValue"; min = "0.0"; max = null; extra = "d < 18446744073709551616.0"; convert = WholeToUInt64; break;
			}

			string tests = "d >= " + min + (max != null ? " && d <= " + max : "") + (extra != null ? " && " + extra : "");
			string name = EnumHelperName(t);

			return
InPlaceFirst(Names.Of(t.EnumUnderlyingType), type, name) +
"			if (args.TypeAt(i) == global::MoonSharp.Interpreter.DataType.UserData)\n" +
"				return ToUserDataValue<" + type + ">(args, i, name);\n" +
"			if (args.TypeAt(i) == global::MoonSharp.Interpreter.DataType.Number && NoConv(global::MoonSharp.Interpreter.DataType.Number, TypeOf<" + type + ">.Value))\n" +
"			{\n" +
"				double d = args.NumberAt(i);\n" +
"				long n;\n" +
"				if (args.MayHaveIntegers && args.TryGetIntegral(i, " + range + ", name, out n)) return unchecked((" + type + ")n);\n" +
"				if (" + tests + ")\n" +
"					return (" + type + ")" + convert + ";\n" +
"			}\n" +
"			return (" + type + ")args.ToObject(i, TypeOf<" + type + ">.Value, name);\n" +
"		}\n";
		}

		static string FromHelper(string type, string name, string make)
		{
			// TryObjectToSimpleDynValue: a custom converter for the CLR type wins.
			return
"		internal static global::MoonSharp.Interpreter.DynValue " + name + "(global::MoonSharp.Interpreter.Script script, " + type + " x)\n" +
"		{\n" +
"			var conv = global::MoonSharp.Interpreter.Script.GlobalOptions.CustomConverters.GetClrToScriptCustomConversion(TypeOf<" + type + ">.Value);\n" +
"			if (conv != null)\n" +
"			{\n" +
"				var r = conv(script, x);\n" +
"				if (r != null) return r;\n" +
"			}\n" +
"			return " + make + ";\n" +
"		}\n";
		}

		static string FromStringHelper()
		{
			return
"		internal static global::MoonSharp.Interpreter.DynValue FromString(global::MoonSharp.Interpreter.Script script, string x)\n" +
"		{\n" +
"			if (x == null) return global::MoonSharp.Interpreter.DynValue.Nil;\n" +
"			var conv = global::MoonSharp.Interpreter.Script.GlobalOptions.CustomConverters.GetClrToScriptCustomConversion(TypeOf<string>.Value);\n" +
"			if (conv != null)\n" +
"			{\n" +
"				var r = conv(script, x);\n" +
"				if (r != null) return r;\n" +
"			}\n" +
"			return global::MoonSharp.Interpreter.DynValue.NewString(x);\n" +
"		}\n";
		}
	}
}
