using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;

namespace MoonSharp.ApiCheck
{
	/// <summary>
	/// One line for each public or protected type and member of an assembly, sorted, as "Namespace.Type.Member: declaration".
	/// Reads metadata only: the assembly may be of any framework.
	/// </summary>
	static class Surface
	{
		public static List<string> Read(string dll)
		{
			string framework = Path.GetDirectoryName(typeof(object).Assembly.Location);
			var files = Directory.GetFiles(framework, "*.dll").Concat(Directory.GetFiles(AppContext.BaseDirectory, "MoonSharp.Interpreter.dll"))
				.Concat(Directory.GetFiles(Path.GetDirectoryName(Path.GetFullPath(dll)), "*.dll"))
				.GroupBy(Path.GetFileName).Select(g => g.Last());
			using var context = new MetadataLoadContext(new PathAssemblyResolver(files.Append(Path.GetFullPath(dll))));
			var lines = new List<string>();
			foreach (Type t in context.LoadFromAssemblyPath(Path.GetFullPath(dll)).GetTypes().Where(Visible))
				Add(t, lines);
			lines.Sort(StringComparer.Ordinal);
			return lines;
		}

		static bool Visible(Type t)
		{
			return t.IsNested ? (t.IsNestedPublic || t.IsNestedFamily || t.IsNestedFamORAssem) && Visible(t.DeclaringType) : t.IsPublic;
		}

		// A protected member of a sealed type is seen by nobody.
		static string Access(MethodBase m)
		{
			return m == null ? null : m.IsPublic ? "public " : (m.IsFamily || m.IsFamilyOrAssembly) && !m.DeclaringType.IsSealed ? "protected " : null;
		}

		static void Add(Type t, List<string> lines)
		{
			string name = (string.IsNullOrEmpty(t.Namespace) ? "" : t.Namespace + ".") + Name(t);
			if (t.BaseType != null && t.BaseType.FullName == "System.MulticastDelegate")
			{
				MethodInfo m = t.GetMethod("Invoke");
				lines.Add(name + ": " + Old(t) + "delegate " + Name(m.ReturnType) + " (" + Parameters(m) + ")");
				return;
			}

			var bases = new List<string>();
			if (t.IsEnum) bases.Add(Name(Enum.GetUnderlyingType(t)));
			else
			{
				if (t.IsClass && t.BaseType != null && t.BaseType.FullName != "System.Object") bases.Add(Name(t.BaseType));
				bases.AddRange(t.GetInterfaces().Where(i => i.IsPublic || i.IsNestedPublic).Select(Name).OrderBy(n => n, StringComparer.Ordinal));
			}
			lines.Add(name + ": " + Old(t) + (t.IsEnum ? "enum" : t.IsInterface ? "interface" : t.IsValueType ? "struct" : t.IsAbstract && t.IsSealed ? "static class"
				: t.IsAbstract ? "abstract class" : t.IsSealed ? "sealed class" : "class") + (bases.Count > 0 ? " : " + string.Join(", ", bases) : "") + Where(t.GetGenericArguments()));

			const BindingFlags own = BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
			foreach (FieldInfo f in t.GetFields(own))
			{
				if (!f.IsPublic && (!(f.IsFamily || f.IsFamilyOrAssembly) || t.IsSealed) || f.IsSpecialName) continue;
				string value = f.IsLiteral ? " = " + Value(f.GetRawConstantValue()) : "";
				lines.Add(name + "." + f.Name + ": " + Old(f) + (t.IsEnum ? "" : (f.IsPublic ? "public " : "protected ") + (f.IsLiteral ? "const " : f.IsStatic ? "static " : "")
					+ (f.IsInitOnly ? "readonly " : "") + "field " + Name(f.FieldType)) + value);
			}
			foreach (ConstructorInfo c in t.GetConstructors(own))
				if (!c.IsStatic && Access(c) != null) lines.Add(name + "..ctor(" + Parameters(c) + "): " + Old(c) + Access(c) + "constructor");
			foreach (PropertyInfo p in t.GetProperties(own))
			{
				string get = Access(p.GetMethod), set = Access(p.SetMethod);
				if (get == null && set == null) continue;
				string index = p.GetIndexParameters().Length > 0 ? "[" + string.Join(", ", p.GetIndexParameters().Select(Parameter)) + "]" : "";
				string all = get == "public " || set == "public " ? "public " : "protected ";
				lines.Add(name + "." + p.Name + index + ": " + Old(p) + all + Kind(p.GetMethod ?? p.SetMethod) + Name(p.PropertyType) + " { "
					+ (get == null ? "" : (get == all ? "" : get) + "get; ") + (set == null ? "" : (set == all ? "" : set) + "set; ") + "}");
			}
			foreach (EventInfo e in t.GetEvents(own))
				if (Access(e.AddMethod) != null) lines.Add(name + "." + e.Name + ": " + Old(e) + Access(e.AddMethod) + Kind(e.AddMethod) + "event " + Name(e.EventHandlerType));
			foreach (MethodInfo m in t.GetMethods(own))
			{
				if (Access(m) == null || m.IsSpecialName && !m.Name.StartsWith("op_", StringComparison.Ordinal)) continue;
				string generic = m.IsGenericMethodDefinition ? "<" + string.Join(", ", m.GetGenericArguments().Select(a => a.Name)) + ">" : "";
				lines.Add(name + "." + m.Name + generic + "(" + Parameters(m) + "): " + Old(m) + Access(m) + Kind(m) + Name(m.ReturnType)
					+ (m.IsGenericMethodDefinition ? Where(m.GetGenericArguments()) : ""));
			}
		}

		static string Kind(MethodInfo m)
		{
			if (m.IsStatic) return "static ";
			if (m.DeclaringType.IsInterface || !m.IsVirtual) return "";
			bool added = (m.Attributes & MethodAttributes.NewSlot) != 0;
			if (m.IsFinal) return added ? "" : "sealed override ";
			return m.IsAbstract ? "abstract " : added ? "virtual " : "override ";
		}

		static string Old(MemberInfo m)
		{
			return m.GetCustomAttributesData().Any(a => a.AttributeType.FullName == "System.ObsoleteAttribute") ? "[Obsolete] " : "";
		}

		static string Parameters(MethodBase m)
		{
			bool extension = m.GetCustomAttributesData().Any(a => a.AttributeType.FullName == "System.Runtime.CompilerServices.ExtensionAttribute");
			return (extension ? "this " : "") + string.Join(", ", m.GetParameters().Select(Parameter));
		}

		static string Parameter(ParameterInfo p)
		{
			Type t = p.ParameterType;
			string how = p.IsOut && t.IsByRef ? "out " : p.IsIn && t.IsByRef ? "in " : t.IsByRef ? "ref "
				: p.GetCustomAttributesData().Any(a => a.AttributeType.FullName == "System.ParamArrayAttribute") ? "params " : "";
			return how + Name(t.IsByRef ? t.GetElementType() : t) + " " + p.Name + (p.HasDefaultValue ? " = " + Value(p.RawDefaultValue) : "");
		}

		static string Where(Type[] arguments)
		{
			string text = "";
			foreach (Type a in arguments.Where(a => a.IsGenericParameter))
			{
				var rules = new List<string>();
				GenericParameterAttributes g = a.GenericParameterAttributes;
				bool value = (g & GenericParameterAttributes.NotNullableValueTypeConstraint) != 0;
				if (value) rules.Add("struct");
				if ((g & GenericParameterAttributes.ReferenceTypeConstraint) != 0) rules.Add("class");
				rules.AddRange(a.GetGenericParameterConstraints().Where(c => c.FullName != "System.ValueType").Select(Name));
				if (!value && (g & GenericParameterAttributes.DefaultConstructorConstraint) != 0) rules.Add("new()");
				if (rules.Count > 0) text += " where " + a.Name + " : " + string.Join(", ", rules);
			}
			return text;
		}

		static string Value(object v)
		{
			return v == null ? "null" : v is string s ? "\"" + s.Replace("\r", "\\r").Replace("\n", "\\n") + "\"" : v is bool b ? (b ? "true" : "false") : Convert.ToString(v, CultureInfo.InvariantCulture);
		}

		static readonly Dictionary<string, string> s_Short = new Dictionary<string, string>
		{
			["System.Void"] = "void", ["System.Object"] = "object", ["System.String"] = "string", ["System.Boolean"] = "bool", ["System.Char"] = "char",
			["System.Byte"] = "byte", ["System.SByte"] = "sbyte", ["System.Int16"] = "short", ["System.UInt16"] = "ushort", ["System.Int32"] = "int",
			["System.UInt32"] = "uint", ["System.Int64"] = "long", ["System.UInt64"] = "ulong", ["System.Single"] = "float", ["System.Double"] = "double",
			["System.Decimal"] = "decimal",
		};

		// Without the namespace, which the line of the type itself has.
		static string Name(Type t)
		{
			if (t.IsGenericParameter) return t.Name;
			if (t.IsArray) return Name(t.GetElementType()) + "[" + new string(',', t.GetArrayRank() - 1) + "]";
			if (t.IsByRef) return "ref " + Name(t.GetElementType());
			if (t.IsPointer) return Name(t.GetElementType()) + "*";
			if (s_Short.TryGetValue(t.FullName ?? "", out string known)) return known;
			Type[] arguments = t.GetGenericArguments();
			if (arguments.Length == 1 && t.Namespace == "System" && t.Name == "Nullable`1") return Name(arguments[0]) + "?";
			int own = arguments.Length - (t.DeclaringType != null ? t.DeclaringType.GetGenericArguments().Length : 0);
			string name = t.Name.Split('`')[0] + (own > 0 ? "<" + string.Join(", ", arguments.Skip(arguments.Length - own).Select(Name)) + ">" : "");
			return (t.DeclaringType != null ? Name(t.DeclaringType) + "." : "") + name;
		}
	}
}
