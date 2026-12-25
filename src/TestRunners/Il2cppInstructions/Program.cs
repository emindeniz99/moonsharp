// Looks in compiled assemblies for the IL instructions that the il2cpp of Unity 2021.3 cannot convert. One of them
// stops the build of a whole game. Each was tried on il2cpp itself, as were 35 others that convert and run.
// Also strings in the code with half a surrogate pair: every il2cpp keeps strings as UTF-8, so the player reads
// U+FFFD there, and nothing says so (utf8.charpattern, 2026-12-24).
// And collections of the framework over structs in the interpreter: il2cpp makes 17 to 29 KB of code for each
// (tools/size/il2cpp-generics.py, docs/research/2026-12-25-il2cpp-generics.md).
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

static class Program
{
	static readonly Dictionary<int, OpCode> s_OpCodes = new Dictionary<int, OpCode>();

	static readonly string[] s_Accepted =
	{
		"Dictionary<Int64, DynValue>", // the names of the values of an enum, whose numbers can need 64 bits
	};

	static int Main(string[] args)
	{
		foreach (FieldInfo field in typeof(OpCodes).GetFields())
		{
			var code = (OpCode)field.GetValue(null);
			s_OpCodes[(ushort)code.Value] = code;
		}

		// The three methods at the end, or this search finds nothing anywhere.
		string self = string.Join(", ", Find(typeof(Program).Assembly.Location));

		if (self != "Program.TypedReferences: refanyval, Program.VariableArguments: arglist, Program.HalfAPair: ldstr with half a surrogate pair")
		{
			Console.WriteLine("The search is broken. In its own assembly it found: " + self);
			return 2;
		}

		self = string.Join(", ", Collections(typeof(Program).Assembly.Location));

		if (self != "Dictionary<Int32, OpCode>, List<KeyValuePair<Int32, String>>")
		{
			Console.WriteLine("The search for collections is broken. In its own assembly it found: " + self);
			return 2;
		}

		if (args.Length == 0)
			args = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "unity"), "*.dll");

		int found = 0;

		foreach (string file in args)
		{
			List<string> places = Find(file);
			found += places.Count;
			Console.WriteLine("{0}: {1} instructions that il2cpp cannot convert", Path.GetFileName(file), places.Count);
			places.ForEach(place => Console.WriteLine("  " + place));

			if (Path.GetFileName(file) == "MoonSharp.Interpreter.dll")
			{
				string[] collections = Collections(file).Except(s_Accepted).ToArray();
				found += collections.Length;
				Console.WriteLine("{0}: {1} collections that il2cpp makes code of their own for", Path.GetFileName(file), collections.Length);

				foreach (string collection in collections)
					Console.WriteLine("  {0}: use GrowingArray, a class or int in place of the struct, or add it to s_Accepted with a reason", collection);
			}
		}

		return found == 0 && args.Length > 0 ? 0 : 1;
	}

	static List<string> Find(string file)
	{
		var places = new List<string>();

		using (var pe = new PEReader(File.OpenRead(file)))
		{
			MetadataReader metadata = pe.GetMetadataReader();

			foreach (MethodDefinitionHandle handle in metadata.MethodDefinitions)
			{
				MethodDefinition method = metadata.GetMethodDefinition(handle);

				if (method.RelativeVirtualAddress == 0)
					continue;

				BlobReader il = pe.GetMethodBody(method.RelativeVirtualAddress).GetILReader();

				while (il.RemainingBytes > 0)
				{
					int value = il.ReadByte();

					if (value == 0xFE)
						value = 0xFE00 | il.ReadByte();

					OpCode code = s_OpCodes[value];
					bool refused = code == OpCodes.Refanyval || code == OpCodes.Arglist || code == OpCodes.Jmp || code == OpCodes.Ckfinite;
					string name = code.Name;

					switch (code.OperandType)
					{
						case OperandType.InlineNone: break;
						case OperandType.ShortInlineBrTarget:
						case OperandType.ShortInlineI:
						case OperandType.ShortInlineVar: il.ReadByte(); break;
						case OperandType.InlineVar: il.ReadInt16(); break;
						case OperandType.InlineI8:
						case OperandType.InlineR: il.ReadInt64(); break;
						case OperandType.InlineSwitch: int cases = il.ReadInt32(); il.Offset += 4 * cases; break;
						case OperandType.InlineSig:
							// A function pointer to an instance method; C# makes only static ones.
							var signature = (StandaloneSignatureHandle)MetadataTokens.EntityHandle(il.ReadInt32());
							refused = metadata.GetBlobReader(metadata.GetStandaloneSignature(signature).Signature).ReadSignatureHeader().IsInstance;
							break;
						case OperandType.InlineString:
							refused = HasHalfAPair(metadata.GetUserString((UserStringHandle)MetadataTokens.Handle(il.ReadInt32())));
							name += " with half a surrogate pair";
							break;
						default: il.ReadInt32(); break;
					}

					if (refused)
						places.Add(metadata.GetString(metadata.GetTypeDefinition(method.GetDeclaringType()).Name) + "."
							+ metadata.GetString(method.Name) + ": " + name);
				}
			}
		}

		return places;
	}

	// The collection classes of the framework that the assembly uses with a value type other than int. The code for int
	// and for enums is in a player anyway, and all classes share one.
	static List<string> Collections(string file)
	{
		using (var pe = new PEReader(File.OpenRead(file)))
		{
			MetadataReader metadata = pe.GetMetadataReader();
			var names = new Names();

			for (int row = 1; row <= metadata.GetTableRowCount(TableIndex.TypeSpec); row++)
				metadata.GetTypeSpecification(MetadataTokens.TypeSpecificationHandle(row)).DecodeSignature(names, null);

			return names.Found.OrderBy(name => name, StringComparer.Ordinal).ToList();
		}
	}

	struct Name
	{
		public string Text;
		public bool Costs; // a value type other than int
		public bool Collection;
	}

	sealed class Names : ISignatureTypeProvider<Name, object>
	{
		public readonly HashSet<string> Found = new HashSet<string>();

		static Name Class(string text) { return new Name { Text = text }; }

		public Name GetGenericInstantiation(Name type, ImmutableArray<Name> arguments)
		{
			type.Text = type.Text.Split('`')[0] + "<" + string.Join(", ", arguments.Select(a => a.Text)) + ">";

			if (type.Collection && arguments.Any(a => a.Costs))
				Found.Add(type.Text);

			type.Collection = false;
			return type;
		}

		public Name GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
		{
			TypeReference type = reader.GetTypeReference(handle);
			string name = reader.GetString(type.Name);
			bool isStruct = reader.ResolveSignatureTypeKind(handle, rawTypeKind) == SignatureTypeKind.ValueType;
			bool collection = !isStruct && name.Contains('`') && !(name[0] == 'I' && char.IsUpper(name[1]))
				&& reader.GetString(type.Namespace).StartsWith("System.Collections.");
			return new Name { Text = name, Costs = isStruct, Collection = collection };
		}

		public Name GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
		{
			TypeDefinition type = reader.GetTypeDefinition(handle);
			bool isEnum = type.BaseType.Kind == HandleKind.TypeReference
				&& reader.GetString(reader.GetTypeReference((TypeReferenceHandle)type.BaseType).Name) == "Enum";
			return new Name { Text = reader.GetString(type.Name), Costs = !isEnum && reader.ResolveSignatureTypeKind(handle, rawTypeKind) == SignatureTypeKind.ValueType };
		}

		public Name GetPrimitiveType(PrimitiveTypeCode code)
		{
			return new Name { Text = code.ToString(), Costs = code != PrimitiveTypeCode.Int32 && code != PrimitiveTypeCode.String && code != PrimitiveTypeCode.Object };
		}

		public Name GetTypeFromSpecification(MetadataReader reader, object context, TypeSpecificationHandle handle, byte rawTypeKind)
		{
			return reader.GetTypeSpecification(handle).DecodeSignature(this, context);
		}

		public Name GetSZArrayType(Name element) { return Class(element.Text + "[]"); }
		public Name GetArrayType(Name element, ArrayShape shape) { return Class(element.Text + "[,]"); }
		public Name GetByReferenceType(Name element) { return element; }
		public Name GetPointerType(Name element) { return element; }
		public Name GetPinnedType(Name element) { return element; }
		public Name GetModifiedType(Name modifier, Name unmodified, bool isRequired) { return unmodified; }
		public Name GetFunctionPointerType(MethodSignature<Name> signature) { return Class("method"); }
		public Name GetGenericTypeParameter(object context, int index) { return Class("!" + index); }
		public Name GetGenericMethodParameter(object context, int index) { return Class("!!" + index); }
	}

	static bool HasHalfAPair(string text)
	{
		for (int i = 0; i < text.Length; i++)
		{
			if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
				i++;
			else if (char.IsSurrogate(text[i]))
				return true;
		}

		return false;
	}

	static int TypedReferences(int value)
	{
		return __refvalue(__makeref(value), int);
	}

	static int VariableArguments(__arglist)
	{
		return new ArgIterator(__arglist).GetRemainingCount();
	}

	static int ListOfStructs()
	{
		return new List<KeyValuePair<int, string>>().Count;
	}

	static string HalfAPair()
	{
		return "[\uDC00]";
	}
}
