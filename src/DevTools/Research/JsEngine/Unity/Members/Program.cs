// Members LIST DLL... : every type, method and field of .NET that the DLLs use has to be in LIST, or the exit code is 1.
// Members --update LIST FOLDER,FOLDER... DLL... : looks for them in the class libraries of Unity (MonoBleedingEdge/lib/mono/unityaot-linux of an editor) and writes LIST
// when each folder has them all. A name counts with its whole signature, also the modifiers that no C# shows: the indexer of ReadOnlySpan has one, and a runtime whose class
// library has it without that one says MissingMethodException when the method that uses it is called.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

static class Program
{
	static int Main(string[] args)
	{
		// Members --has FOLDER TYPE MEMBER... : whether a type of the DLLs in FOLDER has these members, also internal ones.
		if (args.Length > 3 && args[0] == "--has")
		{
			var of = new Library(args[1], "UnityEngine.CoreModule");
			string[] not = args.Skip(3).Where(member => !of.Has(new Use { Type = args[2], Member = member })).ToArray();
			Console.WriteLine(args[1] + ": " + args[2] + (not.Length == 0 ? " has all " + (args.Length - 3) : " has not " + string.Join(", ", not)));
			return not.Length == 0 ? 0 : 1;
		}

		bool update = args.Length > 0 && args[0] == "--update";

		if (update)
			args = args.Skip(1).ToArray();

		if (args.Length < (update ? 3 : 2))
		{
			Console.WriteLine("Members LIST DLL...   or   Members --update LIST FOLDER,FOLDER... DLL...");
			return 2;
		}

		string[] dlls = args.Skip(update ? 2 : 1).ToArray();
		var own = new HashSet<string>(dlls.Select(d => Path.GetFileNameWithoutExtension(d)));
		var used = new SortedDictionary<string, Use>(StringComparer.Ordinal);

		foreach (string dll in dlls)
			Collect(dll, own, used);

		int bad = 0;

		if (!update)
		{
			var known = new HashSet<string>(File.ReadAllLines(args[0]).Where(l => l.Length > 0 && l[0] != '#'));

			foreach (string name in used.Keys.Where(name => !known.Contains(name)))
			{
				bad++;
				Console.WriteLine("not known to be in Unity's class libraries: " + name + " (used by " + used[name].By + ")");
			}

			Console.WriteLine("{0} types and members of .NET, {1} that nobody looked for in Unity's class libraries{2}", used.Count, bad, bad > 0 ? ": run Unity/check.sh with UNITY_LIBRARIES (Unity/Members/README.md)" : "");
			return bad == 0 && used.Count > 0 ? 0 : 1;
		}

		foreach (string folder in args[1].Split(','))
		{
			var library = new Library(folder);
			int missing = 0;

			// The indexer of ReadOnlySpan as Mono 6.8 has it, without what Unity's has: if that is there, the search finds everything everywhere.
			if (!library.Has(new Use { Type = "System.ReadOnlySpan`1" }) || library.Has(new Use { Type = "System.ReadOnlySpan`1", Member = "!0& get_Item(Int32)" }))
			{
				Console.WriteLine("{0}: the search is broken, or this is not a class library of Unity", folder);
				return 2;
			}

			foreach (KeyValuePair<string, Use> one in used.Where(one => !library.Has(one.Value)))
			{
				missing++;
				Console.WriteLine("  is not there: " + one.Key + " (used by " + one.Value.By + ")");
			}

			Console.WriteLine("{0}: {1} types and members of .NET, {2} missing", folder, used.Count, missing);
			bad += missing;
		}

		if (bad > 0)
			return 1;

		File.WriteAllLines(args[0], new[] { "# What JsEngine*.dll use of .NET, each looked for in the class libraries of Unity. Unity/check.sh writes this file." }.Concat(used.Keys));
		return 0;
	}

	sealed class Use { public string Type, Member, By; }

	static void Collect(string dll, HashSet<string> own, SortedDictionary<string, Use> used)
	{
		using (var pe = new PEReader(File.OpenRead(dll)))
		{
			MetadataReader m = pe.GetMetadataReader();
			var names = new Names();
			string by = Path.GetFileName(dll);

			foreach (TypeReferenceHandle handle in m.TypeReferences)
				if (IsLibrary(m, handle, own))
				{
					string type = names.GetTypeFromReference(m, handle, 0);
					used[type] = new Use { Type = type, By = by };
				}

			foreach (MemberReferenceHandle handle in m.MemberReferences)
			{
				MemberReference member = m.GetMemberReference(handle);
				EntityHandle parent = member.Parent;

				if (parent.Kind == HandleKind.TypeSpecification)
				{
					// List<T>.Add: what counts is List. A method of an array has a parent that is no type of the library.
					BlobReader blob = m.GetBlobReader(m.GetTypeSpecification((TypeSpecificationHandle)parent).Signature);

					if (blob.ReadSignatureTypeCode() != SignatureTypeCode.GenericTypeInstance)
						continue;

					blob.ReadCompressedInteger(); // class or value type
					parent = blob.ReadTypeHandle();
				}

				if (parent.Kind != HandleKind.TypeReference || !IsLibrary(m, (TypeReferenceHandle)parent, own))
					continue;

				string type = names.GetTypeFromReference(m, (TypeReferenceHandle)parent, 0), name = m.GetString(member.Name);
				name = member.GetKind() == MemberReferenceKind.Method ? Names.Method(name, member.DecodeMethodSignature(names, null)) : Names.Field(name, member.DecodeFieldSignature(names, null));
				used[type + "::" + name] = new Use { Type = type, Member = name, By = by };
			}
		}
	}

	static bool IsLibrary(MetadataReader m, TypeReferenceHandle handle, HashSet<string> own)
	{
		EntityHandle scope = m.GetTypeReference(handle).ResolutionScope;

		while (scope.Kind == HandleKind.TypeReference)
			scope = m.GetTypeReference((TypeReferenceHandle)scope).ResolutionScope;

		if (scope.Kind != HandleKind.AssemblyReference)
			return false;

		string name = m.GetString(m.GetAssemblyReference((AssemblyReferenceHandle)scope).Name);
		return !own.Contains(name) && !name.StartsWith("Unity");
	}

	// A folder with the class library: a type is where netstandard.dll says that it is.
	sealed class Library
	{
		sealed class Found { public MetadataReader In; public TypeDefinitionHandle Type; }

		readonly string m_Folder, m_First;
		readonly Dictionary<string, MetadataReader> m_Files = new Dictionary<string, MetadataReader>();
		readonly Dictionary<string, Dictionary<string, Found>> m_Types = new Dictionary<string, Dictionary<string, Found>>();
		readonly Dictionary<string, HashSet<string>> m_Members = new Dictionary<string, HashSet<string>>();
		readonly Names m_Names = new Names();

		public Library(string folder, string first = "netstandard")
		{
			m_Folder = folder;
			m_First = first;

			if (Open(first) == null || first == "netstandard" && Open("mscorlib") == null)
				throw new FileNotFoundException("no " + first + ".dll, or no mscorlib.dll, in " + folder);
		}

		public bool Has(Use use)
		{
			HashSet<string> members = Members(m_First, use.Type);
			return members != null && (use.Member == null || members.Contains(use.Member));
		}

		MetadataReader Open(string name)
		{
			MetadataReader reader;

			if (m_Files.TryGetValue(name, out reader))
				return reader;

			foreach (string path in new[] { Path.Combine(m_Folder, name + ".dll"), Path.Combine(m_Folder, "Facades", name + ".dll") })
				if (reader == null && File.Exists(path))
					reader = new PEReader(new MemoryStream(File.ReadAllBytes(path))).GetMetadataReader();

			return m_Files[name] = reader;
		}

		Found Find(string file, string type, int depth = 0)
		{
			MetadataReader m = Open(file);

			if (m == null || depth > 8)
				return null;

			Dictionary<string, Found> types;

			if (!m_Types.TryGetValue(file, out types))
			{
				m_Types[file] = types = new Dictionary<string, Found>();

				foreach (TypeDefinitionHandle handle in m.TypeDefinitions)
					types[m_Names.GetTypeFromDefinition(m, handle, 0)] = new Found { In = m, Type = handle };
			}

			Found found;

			if (types.TryGetValue(type, out found))
				return found;

			string outer = type.Split('+')[0];

			foreach (ExportedTypeHandle handle in m.ExportedTypes)
			{
				ExportedType one = m.GetExportedType(handle);

				if (one.Implementation.Kind == HandleKind.AssemblyReference && Names.Join(m.GetString(one.Namespace), m.GetString(one.Name)) == outer)
					return Find(m.GetString(m.GetAssemblyReference((AssemblyReferenceHandle)one.Implementation).Name), type, depth + 1);
			}

			return null;
		}

		// Those that other code can use, with those of the classes above, or null if there is no such type.
		HashSet<string> Members(string file, string type)
		{
			HashSet<string> members;

			if (m_Members.TryGetValue(type, out members))
				return members;

			Found found = Find(file, type);

			if (found == null)
				return m_Members[type] = null;

			members = new HashSet<string>();
			MetadataReader m = found.In;
			TypeDefinition definition = m.GetTypeDefinition(found.Type);

			foreach (MethodDefinitionHandle handle in definition.GetMethods())
			{
				MethodDefinition method = m.GetMethodDefinition(handle);
				var access = method.Attributes & System.Reflection.MethodAttributes.MemberAccessMask;

				if (m_First != "netstandard" || access >= System.Reflection.MethodAttributes.Family && access != System.Reflection.MethodAttributes.Assembly)
					members.Add(Names.Method(m.GetString(method.Name), method.DecodeSignature(m_Names, null)));
			}

			foreach (FieldDefinitionHandle handle in definition.GetFields())
			{
				FieldDefinition field = m.GetFieldDefinition(handle);
				var access = field.Attributes & System.Reflection.FieldAttributes.FieldAccessMask;

				if (access >= System.Reflection.FieldAttributes.Family)
					members.Add(Names.Field(m.GetString(field.Name), field.DecodeSignature(m_Names, null)));
			}

			string above = null, place = m.IsAssembly ? m.GetString(m.GetAssemblyDefinition().Name) : file;

			if (definition.BaseType.Kind == HandleKind.TypeReference)
			{
				var reference = (TypeReferenceHandle)definition.BaseType;
				above = m_Names.GetTypeFromReference(m, reference, 0);
				EntityHandle scope = m.GetTypeReference(reference).ResolutionScope;
				place = scope.Kind == HandleKind.AssemblyReference ? m.GetString(m.GetAssemblyReference((AssemblyReferenceHandle)scope).Name) : place;
			}
			else if (definition.BaseType.Kind == HandleKind.TypeDefinition && !definition.BaseType.IsNil)
				above = m_Names.GetTypeFromDefinition(m, (TypeDefinitionHandle)definition.BaseType, 0);

			if (above != null)
				members.UnionWith(Members(place, above) ?? new HashSet<string>());

			return m_Members[type] = members;
		}
	}

	// Types as text, the same wherever they are.
	sealed class Names : ISignatureTypeProvider<string, object>
	{
		public static string Join(string space, string name) { return space.Length > 0 ? space + "." + name : name; }

		public static string Method(string name, MethodSignature<string> s)
		{
			string kind = (s.Header.IsInstance ? "" : "static ") + (s.Header.CallingConvention == SignatureCallingConvention.VarArgs ? "varargs " : "");
			return kind + s.ReturnType + " " + name + (s.GenericParameterCount > 0 ? "`" + s.GenericParameterCount : "") + "(" + string.Join(", ", s.ParameterTypes) + ")";
		}

		public static string Field(string name, string type) { return "field " + type + " " + name; }

		public string GetTypeFromReference(MetadataReader m, TypeReferenceHandle handle, byte kind)
		{
			TypeReference type = m.GetTypeReference(handle);
			string name = Join(m.GetString(type.Namespace), m.GetString(type.Name));
			return type.ResolutionScope.Kind == HandleKind.TypeReference ? GetTypeFromReference(m, (TypeReferenceHandle)type.ResolutionScope, 0) + "+" + name : name;
		}

		public string GetTypeFromDefinition(MetadataReader m, TypeDefinitionHandle handle, byte kind)
		{
			TypeDefinition type = m.GetTypeDefinition(handle);
			string name = Join(m.GetString(type.Namespace), m.GetString(type.Name));
			return type.IsNested ? GetTypeFromDefinition(m, type.GetDeclaringType(), 0) + "+" + name : name;
		}

		public string GetPrimitiveType(PrimitiveTypeCode code) { return code.ToString(); }
		public string GetGenericInstantiation(string type, ImmutableArray<string> arguments) { return type + "<" + string.Join(", ", arguments) + ">"; }
		public string GetTypeFromSpecification(MetadataReader m, object context, TypeSpecificationHandle handle, byte kind) { return m.GetTypeSpecification(handle).DecodeSignature(this, context); }
		public string GetModifiedType(string modifier, string type, bool isRequired) { return type + (isRequired ? " modreq(" : " modopt(") + modifier + ")"; }
		public string GetArrayType(string type, ArrayShape shape) { return type + "[" + new string(',', shape.Rank - 1) + "]"; }
		public string GetSZArrayType(string type) { return type + "[]"; }
		public string GetByReferenceType(string type) { return type + "&"; }
		public string GetPointerType(string type) { return type + "*"; }
		public string GetPinnedType(string type) { return type; }
		public string GetGenericMethodParameter(object context, int index) { return "!!" + index; }
		public string GetGenericTypeParameter(object context, int index) { return "!" + index; }
		public string GetFunctionPointerType(MethodSignature<string> s) { return Method("*", s); }
	}
}
