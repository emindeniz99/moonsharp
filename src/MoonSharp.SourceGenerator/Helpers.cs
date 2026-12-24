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
		readonly Dictionary<string, string> m_EnumNames = new Dictionary<string, string>();

		public Helpers(KnownSymbols known)
		{
			m_Known = known;
		}

		public IEnumerable<string> Code { get { return m_Used.Values; } }

		/// <summary>
		/// Script -> CLR: an expression converting the DynValue expression <paramref name="v"/> (evaluated once)
		/// to <paramref name="t"/>, as ScriptToClrConversions.DynValueToObjectOfType(v, t, null, false) does.
		/// </summary>
		public string ToClr(ITypeSymbol t, string v, string prefix)
		{
			string name = Names.Of(t);

			switch (t.SpecialType)
			{
				case SpecialType.System_Double: return Use(prefix, "ToDouble", v, NumberHelper("double", "ToDouble", null, null, "d"));
				case SpecialType.System_Single: return Use(prefix, "ToSingle", v, NumberHelper("float", "ToSingle", null, null, "(float)d"));
				case SpecialType.System_Int32: return Use(prefix, "ToInt32", v, NumberHelper("int", "ToInt32", "-2147483648.0", "2147483647.0", "global::System.Convert.ToInt32(d)"));
				case SpecialType.System_UInt32: return Use(prefix, "ToUInt32", v, NumberHelper("uint", "ToUInt32", "0.0", "4294967295.0", "global::System.Convert.ToUInt32(d)"));
				case SpecialType.System_Int16: return Use(prefix, "ToInt16", v, NumberHelper("short", "ToInt16", "-32768.0", "32767.0", "global::System.Convert.ToInt16(d)"));
				case SpecialType.System_UInt16: return Use(prefix, "ToUInt16", v, NumberHelper("ushort", "ToUInt16", "0.0", "65535.0", "global::System.Convert.ToUInt16(d)"));
				case SpecialType.System_SByte: return Use(prefix, "ToSByte", v, NumberHelper("sbyte", "ToSByte", "-128.0", "127.0", "global::System.Convert.ToSByte(d)"));
				case SpecialType.System_Byte: return Use(prefix, "ToByte", v, NumberHelper("byte", "ToByte", "0.0", "255.0", "global::System.Convert.ToByte(d)"));
				// 2^63 and 2^64 are exact doubles; below them Convert does not overflow.
				case SpecialType.System_Int64: return Use(prefix, "ToInt64", v, NumberHelper("long", "ToInt64", "-9223372036854775808.0", null, WholeToInt64, "d < 9223372036854775808.0"));
				case SpecialType.System_UInt64: return Use(prefix, "ToUInt64", v, NumberHelper("ulong", "ToUInt64", "0.0", null, WholeToUInt64, "d < 18446744073709551616.0"));
				case SpecialType.System_Boolean: return Use(prefix, "ToBoolean", v, Simple("bool", "ToBoolean", "Boolean", "v.Boolean"));
				case SpecialType.System_String: return Use(prefix, "ToStringValue", v, Simple("string", "ToStringValue", "String", "v.String"));
				case SpecialType.System_Object: return "(" + v + ").ToObject(typeof(object))";
			}

			if (KnownSymbols.Is(t, m_Known.DynValue))
				return Use(prefix, "ToDynValue", v, DynValueHelper());
			if (KnownSymbols.Is(t, m_Known.Table))
				return Use(prefix, "ToTable", v, Simple("global::MoonSharp.Interpreter.Table", "ToTable", "Table", "v.Table"));
			if (KnownSymbols.Is(t, m_Known.Closure))
				return Use(prefix, "ToClosure", v, Simple("global::MoonSharp.Interpreter.Closure", "ToClosure", "Function", "v.Function"));

			if (t.TypeKind == TypeKind.Enum && !KnownSymbols.IsObsoleteError(t))
				return Use(prefix, EnumHelperName(t), v, EnumHelper((INamedTypeSymbol)t));

			bool nullable = t.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;

			// Classes and interfaces (delegates and arrays are other type kinds).
			if (t.TypeKind == TypeKind.Class || t.TypeKind == TypeKind.Interface)
				return Use(prefix, "ToUserData<" + name + ">", v, UserDataHelper(false));

			if (t.TypeKind == TypeKind.Struct && !nullable && t.SpecialType == SpecialType.None)
				return Use(prefix, "ToUserDataValue<" + name + ">", v, UserDataHelper(true));

			// Nullable, decimal, char, arrays, delegates and anything else: the general conversion.
			return "((" + name + ")(" + v + ").ToObject(typeof(" + name + ")))";
		}

		/// <summary>
		/// Script -> CLR for argument <paramref name="i"/> of <c>args</c>: what <see cref="ToClr"/> gives for
		/// <c>args.RawGet(i, false) ?? DynValue.Void</c>, read without creating a DynValue when the argument has
		/// the type the fast path takes (CallbackArguments.TypeAt, NumberAt, ...).
		/// </summary>
		public string ToClrArgument(ITypeSymbol t, string i, string prefix)
		{
			string name = Names.Of(t);
			string v = "args.RawGet(" + i + ", false) ?? global::MoonSharp.Interpreter.DynValue.Void";
			string a = "args, " + i;

			switch (t.SpecialType)
			{
				case SpecialType.System_Double: return UseArgument(prefix, "ToDouble", a, NumberArgumentHelper("double", "ToDouble", null, null, "d"));
				case SpecialType.System_Single: return UseArgument(prefix, "ToSingle", a, NumberArgumentHelper("float", "ToSingle", null, null, "(float)d"));
				case SpecialType.System_Int32: return UseArgument(prefix, "ToInt32", a, NumberArgumentHelper("int", "ToInt32", "-2147483648.0", "2147483647.0", "global::System.Convert.ToInt32(d)"));
				case SpecialType.System_UInt32: return UseArgument(prefix, "ToUInt32", a, NumberArgumentHelper("uint", "ToUInt32", "0.0", "4294967295.0", "global::System.Convert.ToUInt32(d)"));
				case SpecialType.System_Int16: return UseArgument(prefix, "ToInt16", a, NumberArgumentHelper("short", "ToInt16", "-32768.0", "32767.0", "global::System.Convert.ToInt16(d)"));
				case SpecialType.System_UInt16: return UseArgument(prefix, "ToUInt16", a, NumberArgumentHelper("ushort", "ToUInt16", "0.0", "65535.0", "global::System.Convert.ToUInt16(d)"));
				case SpecialType.System_SByte: return UseArgument(prefix, "ToSByte", a, NumberArgumentHelper("sbyte", "ToSByte", "-128.0", "127.0", "global::System.Convert.ToSByte(d)"));
				case SpecialType.System_Byte: return UseArgument(prefix, "ToByte", a, NumberArgumentHelper("byte", "ToByte", "0.0", "255.0", "global::System.Convert.ToByte(d)"));
				case SpecialType.System_Int64: return UseArgument(prefix, "ToInt64", a, NumberArgumentHelper("long", "ToInt64", "-9223372036854775808.0", null, WholeToInt64, "d < 9223372036854775808.0"));
				case SpecialType.System_UInt64: return UseArgument(prefix, "ToUInt64", a, NumberArgumentHelper("ulong", "ToUInt64", "0.0", null, WholeToUInt64, "d < 18446744073709551616.0"));
				case SpecialType.System_Boolean: return UseArgument(prefix, "ToBoolean", a, SimpleArgument("bool", "ToBoolean", "Boolean", "args.BooleanAt(i)"));
				case SpecialType.System_String: return UseArgument(prefix, "ToStringValue", a, SimpleArgument("string", "ToStringValue", "String", "args.StringAt(i)"));
				case SpecialType.System_Object: return UseArgument(prefix, "ToObjectValue", a, ObjectArgumentHelper());
			}

			if (t.TypeKind == TypeKind.Enum && !KnownSymbols.IsObsoleteError(t))
			{
				UseArgument(prefix, "ToUserDataValue", a, UserDataArgumentHelper(true)); // the enum's helper calls it
				return UseArgument(prefix, EnumHelperName(t), a, EnumHelper((INamedTypeSymbol)t, true));
			}

			if (KnownSymbols.Is(t, m_Known.Table))
				return UseArgument(prefix, "ToTable", a, SimpleArgument("global::MoonSharp.Interpreter.Table", "ToTable", "Table", "args.TableAt(i)"));
			if (KnownSymbols.Is(t, m_Known.Closure))
				return UseArgument(prefix, "ToClosure", a, SimpleArgument("global::MoonSharp.Interpreter.Closure", "ToClosure", "Function", "args.FunctionAt(i)"));

			bool nullable = t.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;

			if (t.TypeKind == TypeKind.Class || t.TypeKind == TypeKind.Interface)
				return UseArgument(prefix, "ToUserData<" + name + ">", a, UserDataArgumentHelper(false));

			if (t.TypeKind == TypeKind.Struct && !nullable && t.SpecialType == SpecialType.None)
				return UseArgument(prefix, "ToUserDataValue<" + name + ">", a, UserDataArgumentHelper(true));

			// DynValue, dynamic, nullable, decimal, char, arrays, delegates: through the DynValue.
			return ToClr(t, "(" + v + ")", prefix);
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
					"(script != null && script.Options.ExactInt64Interop) ? global::MoonSharp.Interpreter.LuaUInt64.NewDynValue(x) : global::MoonSharp.Interpreter.DynValue.NewNumber(x)"));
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
				case SpecialType.System_Int32: return Use(prefix, "ReturnInt32", ctx, ReturnHelper("int", "ReturnInt32", "x"));
				case SpecialType.System_UInt32: return Use(prefix, "ReturnUInt32", ctx, ReturnHelper("uint", "ReturnUInt32", "x"));
				case SpecialType.System_Int16: return Use(prefix, "ReturnInt16", ctx, ReturnHelper("short", "ReturnInt16", "x"));
				case SpecialType.System_UInt16: return Use(prefix, "ReturnUInt16", ctx, ReturnHelper("ushort", "ReturnUInt16", "x"));
				case SpecialType.System_SByte: return Use(prefix, "ReturnSByte", ctx, ReturnHelper("sbyte", "ReturnSByte", "x"));
				case SpecialType.System_Byte: return Use(prefix, "ReturnByte", ctx, ReturnHelper("byte", "ReturnByte", "x"));
				case SpecialType.System_Decimal: return Use(prefix, "ReturnDecimal", ctx, ReturnHelper("decimal", "ReturnDecimal", "(double)x"));
				case SpecialType.System_Int64: return Use(prefix, "ReturnInt64", ctx, ReturnHelper("long", "ReturnInt64", "(double)x", exact: "LuaInt64"));
				case SpecialType.System_UInt64: return Use(prefix, "ReturnUInt64", ctx, ReturnHelper("ulong", "ReturnUInt64", "(double)x", exact: "LuaUInt64"));
				case SpecialType.System_Char: return Use(prefix, "ReturnChar", ctx, ReturnHelper("char", "ReturnChar", "x.ToString()", make: "NewString"));
				case SpecialType.System_Boolean: return FromClr(t, x, prefix);
			}

			if (KnownSymbols.Is(t, m_Known.DynValue))
				return FromClr(t, x, prefix);

			// Of its own per enum: C# has no conversion from a generic enum to long.
			if (t.TypeKind == TypeKind.Enum && !KnownSymbols.IsObsoleteError(t))
			{
				string name = EnumHelperName(t).Replace("ToEnum", "ReturnEnum");
				return Use(prefix, name, ctx, ReturnEnumHelper(Names.Of(t), name));
			}

			return Use(prefix, "ReturnObject", ctx, ReturnObjectHelper());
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

		string NumberHelper(string type, string name, string min, string max, string convert, string extraTest = null)
		{
			NoConv();
			var tests = new List<string>();
			if (min != null) tests.Add("d >= " + min);
			if (max != null) tests.Add("d <= " + max);
			if (extraTest != null) tests.Add(extraTest);
			string body = tests.Count == 0
				? "				return " + convert + ";\n"
				: "				if (" + string.Join(" && ", tests) + ")\n					return " + convert + ";\n";

			// NaN fails every range test and goes to the general conversion, which reports it.
			return
"		internal static " + type + " " + name + "(global::MoonSharp.Interpreter.DynValue v)\n" +
"		{\n" +
"			if (v.Type == global::MoonSharp.Interpreter.DataType.Number && NoConv(global::MoonSharp.Interpreter.DataType.Number, TypeOf<" + type + ">.Value))\n" +
"			{\n" +
"				double d = v.Number;\n" +
body +
"			}\n" +
"			return (" + type + ")v.ToObject(typeof(" + type + "));\n" +
"		}\n";
		}

		string NumberArgumentHelper(string type, string name, string min, string max, string convert, string extraTest = null)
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
"		internal static " + type + " " + name + "(global::MoonSharp.Interpreter.CallbackArguments args, int i)\n" +
"		{\n" +
"			if (args.TypeAt(i) == global::MoonSharp.Interpreter.DataType.Number && NoConv(global::MoonSharp.Interpreter.DataType.Number, TypeOf<" + type + ">.Value))\n" +
"			{\n" +
"				double d = args.NumberAt(i);\n" +
body +
"			}\n" +
"			return (" + type + ")(args.RawGet(i, false) ?? global::MoonSharp.Interpreter.DynValue.Void).ToObject(typeof(" + type + "));\n" +
"		}\n";
		}

		string SimpleArgument(string type, string name, string dataType, string read)
		{
			NoConv();
			return
"		internal static " + type + " " + name + "(global::MoonSharp.Interpreter.CallbackArguments args, int i)\n" +
"		{\n" +
"			if (args.TypeAt(i) == global::MoonSharp.Interpreter.DataType." + dataType + " && NoConv(global::MoonSharp.Interpreter.DataType." + dataType + ", TypeOf<" + type + ">.Value))\n" +
"				return " + read + ";\n" +
"			return (" + type + ")(args.RawGet(i, false) ?? global::MoonSharp.Interpreter.DynValue.Void).ToObject(typeof(" + type + "));\n" +
"		}\n";
		}

		string ObjectArgumentHelper()
		{
			NoConv();
			return
"		internal static object ToObjectValue(global::MoonSharp.Interpreter.CallbackArguments args, int i)\n" +
"		{\n" +
"			global::MoonSharp.Interpreter.DataType type = args.TypeAt(i);\n" +
"			if (NoConv(type, TypeOf<object>.Value))\n" +
"			{\n" +
"				if (type == global::MoonSharp.Interpreter.DataType.Number) return args.NumberAt(i);\n" +
"				if (type == global::MoonSharp.Interpreter.DataType.String) return args.StringAt(i);\n" +
"				if (type == global::MoonSharp.Interpreter.DataType.UserData && args.UserDataAt(i).Object != null) return args.UserDataAt(i).Object;\n" +
"			}\n" +
"			return (args.RawGet(i, false) ?? global::MoonSharp.Interpreter.DynValue.Void).ToObject(typeof(object));\n" +
"		}\n";
		}

		string UserDataArgumentHelper(bool valueType)
		{
			NoConv();
			string name = valueType ? "ToUserDataValue" : "ToUserData";
			string constraint = valueType ? "struct" : "class";
			return
"		internal static T " + name + "<T>(global::MoonSharp.Interpreter.CallbackArguments args, int i) where T : " + constraint + "\n" +
"		{\n" +
"			if (args.TypeAt(i) == global::MoonSharp.Interpreter.DataType.UserData && NoConv(global::MoonSharp.Interpreter.DataType.UserData, TypeOf<T>.Value))\n" +
"			{\n" +
"				global::MoonSharp.Interpreter.UserData ud = args.UserDataAt(i);\n" +
"				object o = ud.Object;\n" +
"				if (o is T && ud.Descriptor.IsTypeCompatible(TypeOf<T>.Value, o))\n" +
"					return (T)o;\n" +
"			}\n" +
"			return (T)(args.RawGet(i, false) ?? global::MoonSharp.Interpreter.DynValue.Void).ToObject(typeof(T));\n" +
"		}\n";
		}

		static string ReturnHelper(string type, string name, string value, string make = "NewNumber", string exact = null)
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
"			return context != null ? context.Return(" + value + ") : global::MoonSharp.Interpreter.DynValue." + make + "(" + value + ");\n" +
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

		static string ReturnObjectHelper()
		{
			return
"		internal static global::MoonSharp.Interpreter.DynValue ReturnObject(global::MoonSharp.Interpreter.ScriptExecutionContext context, global::MoonSharp.Interpreter.Script script, object x)\n" +
"		{\n" +
"			return context != null ? context.Return(x) : global::MoonSharp.Interpreter.DynValue.FromObject(script, x);\n" +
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

		string Simple(string type, string name, string dataType, string read)
		{
			NoConv();
			return
"		internal static " + type + " " + name + "(global::MoonSharp.Interpreter.DynValue v)\n" +
"		{\n" +
"			if (v.Type == global::MoonSharp.Interpreter.DataType." + dataType + " && NoConv(global::MoonSharp.Interpreter.DataType." + dataType + ", TypeOf<" + type + ">.Value))\n" +
"				return " + read + ";\n" +
"			return (" + type + ")v.ToObject(typeof(" + type + "));\n" +
"		}\n";
		}

		string DynValueHelper()
		{
			NoConv();
			return
"		internal static global::MoonSharp.Interpreter.DynValue ToDynValue(global::MoonSharp.Interpreter.DynValue v)\n" +
"		{\n" +
"			if (NoConv(v.Type, TypeOf<global::MoonSharp.Interpreter.DynValue>.Value))\n" +
"				return v;\n" +
"			return (global::MoonSharp.Interpreter.DynValue)v.ToObject(typeof(global::MoonSharp.Interpreter.DynValue));\n" +
"		}\n";
		}

		string UserDataHelper(bool valueType)
		{
			NoConv();
			string name = valueType ? "ToUserDataValue" : "ToUserData";
			string constraint = valueType ? "struct" : "class";
			// IsTypeCompatible is what the reflection path asks too; the default is IsInstanceOfType.
			return
"		internal static T " + name + "<T>(global::MoonSharp.Interpreter.DynValue v) where T : " + constraint + "\n" +
"		{\n" +
"			if (v.Type == global::MoonSharp.Interpreter.DataType.UserData && NoConv(global::MoonSharp.Interpreter.DataType.UserData, TypeOf<T>.Value))\n" +
"			{\n" +
"				object o = v.UserData.Object;\n" +
"				if (o is T && v.UserData.Descriptor.IsTypeCompatible(TypeOf<T>.Value, o))\n" +
"					return (T)o;\n" +
"			}\n" +
"			return (T)v.ToObject(typeof(T));\n" +
"		}\n";
		}

		string EnumHelperName(ITypeSymbol t)
		{
			string fq = Names.Of(t);
			string name;
			if (!m_EnumNames.TryGetValue(fq, out name))
			{
				name = "ToEnum" + m_EnumNames.Count + "_" + Names.Sanitize(t.Name);
				m_EnumNames[fq] = name;
			}
			return name;
		}

		string EnumHelper(INamedTypeSymbol t, bool argument = false)
		{
			NoConv();
			string type = Names.Of(t);
			string under = Names.Of(t.EnumUnderlyingType);
			string min, max, convert, extra = null;

			switch (t.EnumUnderlyingType.SpecialType)
			{
				case SpecialType.System_Int32: min = "-2147483648.0"; max = "2147483647.0"; convert = "global::System.Convert.ToInt32(d)"; break;
				case SpecialType.System_UInt32: min = "0.0"; max = "4294967295.0"; convert = "global::System.Convert.ToUInt32(d)"; break;
				case SpecialType.System_Int16: min = "-32768.0"; max = "32767.0"; convert = "global::System.Convert.ToInt16(d)"; break;
				case SpecialType.System_UInt16: min = "0.0"; max = "65535.0"; convert = "global::System.Convert.ToUInt16(d)"; break;
				case SpecialType.System_SByte: min = "-128.0"; max = "127.0"; convert = "global::System.Convert.ToSByte(d)"; break;
				case SpecialType.System_Byte: min = "0.0"; max = "255.0"; convert = "global::System.Convert.ToByte(d)"; break;
				case SpecialType.System_Int64: min = "-9223372036854775808.0"; max = null; extra = "d < 9223372036854775808.0"; convert = WholeToInt64; break;
				default: min = "0.0"; max = null; extra = "d < 18446744073709551616.0"; convert = WholeToUInt64; break;
			}

			string tests = "d >= " + min + (max != null ? " && d <= " + max : "") + (extra != null ? " && " + extra : "");
			string name = EnumHelperName(t);

			string parameters = argument ? "global::MoonSharp.Interpreter.CallbackArguments args, int i" : "global::MoonSharp.Interpreter.DynValue v";
			string isNumber = argument ? "args.TypeAt(i)" : "v.Type";
			string number = argument ? "args.NumberAt(i)" : "v.Number";
			string value = argument ? "(args.RawGet(i, false) ?? global::MoonSharp.Interpreter.DynValue.Void)" : "v";

			return
"		internal static " + type + " " + name + "(" + parameters + ")\n" +
"		{\n" +
"			if (" + isNumber + " == global::MoonSharp.Interpreter.DataType.Number && NoConv(global::MoonSharp.Interpreter.DataType.Number, TypeOf<" + type + ">.Value))\n" +
"			{\n" +
"				double d = " + number + ";\n" +
"				if (" + tests + ")\n" +
"					return (" + type + ")" + convert + ";\n" +
"			}\n" +
(argument ? "			if (args.TypeAt(i) == global::MoonSharp.Interpreter.DataType.UserData)\n				return ToUserDataValue<" + type + ">(args, i);\n" : "") +
"			return (" + type + ")" + value + ".ToObject(typeof(" + type + "));\n" +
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
