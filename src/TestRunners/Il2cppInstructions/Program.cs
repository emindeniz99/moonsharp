// Looks in compiled assemblies for the IL instructions that the il2cpp of Unity 2021.3 cannot convert. One of them
// stops the build of a whole game. Each was tried on il2cpp itself, as were 35 others that convert and run.
// Also strings in the code with half a surrogate pair: every il2cpp keeps strings as UTF-8, so the player reads
// U+FFFD there, and nothing says so (utf8.charpattern, 2026-12-24).
// And collections of the framework over structs in the interpreter: il2cpp makes 17 to 29 KB of code for each
// (tools/size/il2cpp-generics.py, docs/research/2026-12-25-il2cpp-generics.md).
// And exception filters (catch ... when) in the interpreter: with il2cpp before Unity 6 an exception that passes one
// loses its stack trace (docs/unity-setup.md).
// And calls in the interpreter that bring much of .NET into a player for little (s_Dear).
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

	// Filters that take no trace from an exception of the host's code, once for each.
	static readonly string[] s_AcceptedFilters =
	{
		// Around code that a loop of the VM runs: it has captured the trace (Processor.Processing_LoopValue), which outlasts filters.
		"Processor.Call", "Processor.CallFromHost", "Processor.Coroutine_ResumeValue", "Processor.Coroutine_ResumeValue",
		"CoroutineModule.resume", "CoroutineModule.ResumeAgain.GetResult", "CoroutineModule.<>c__DisplayClass1_0.<wrap>b__0",
		"DebugModule.debug", "DebugModule.debug",
		// They say no to an InterpreterException only, or to one of files and devices.
		"ScriptAwaitable.Result", "Processor.TakeAwaited", "IoModule.OpenOrRaise", "IoModule.tmpfile", "LoadModule.SearchLoader",
		"LoadModule.SearchLoader", "LoadModule.loadfile_impl", "LoadModule.dofile", "OsSystemModule.tmpname",
		"Script.<>c__DisplayClass120_0.<LoadStream>b__0", "Processor.CanLoadDump", "FileUserDataBase.ReadFormats", "FileUserDataBase.WriteAll",
		"FileUserDataBase.close", "FileUserDataBase.FlushAll", "FileUserDataBase.seek", "FileUserDataBase.setvbuf",
		// No code of the host inside, or only with a delegate that il2cpp does not make.
		"ScriptToClrConversions.Widened", "PropertyMemberDescriptor.Write",
	};

	// What a player pays for a call from the interpreter, compressed (docs/research/2026-12-25-binding-size.md). A type, or a type
	// and a method.
	static readonly string[] s_Dear =
	{
		"System.Diagnostics.Process", // 42 KB, and il2cpp has none of it
		"System.Enum::Parse", "System.Enum::TryParse", "System.Convert::ChangeType", // 71 KB: all of IConvertible, the parser of dates too
		"System.Numerics.BigInteger", // 34 KB. BigNatural is enough for the digits of a double
		"System.Linq.Enumerable", // 53 KB for all of it. Array.FindAll, Array.Exists and a list do the same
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

		if (self != "Program.CallsParse: call of System.Enum::Parse, Program.TypedReferences: refanyval, Program.VariableArguments: arglist, Program.HalfAPair: ldstr with half a surrogate pair")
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

		self = string.Join(", ", Filters(typeof(Program).Assembly.Location, ""));

		if (self != "Program.Filter")
		{
			Console.WriteLine("The search for exception filters is broken. In its own assembly it found: " + self);
			return 2;
		}

		if (!Uses(typeof(Program).Assembly.Location, "HashSet`1") || Uses(typeof(Program).Assembly.Location, "HashSet"))
		{
			Console.WriteLine("The search for types is broken");
			return 2;
		}

		if (args.Length == 0)
			args = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "unity"), "*.dll");

		int found = 0;

		foreach (string file in args)
		{
			List<string> places = Find(file);
			found += places.Count;
			Console.WriteLine("{0}: {1} instructions that il2cpp cannot convert, or that cost a player too much", Path.GetFileName(file), places.Count);
			places.ForEach(place => Console.WriteLine("  " + place));

			bool isJavaScript = Path.GetFileName(file) == "JsEngine.dll"; // src/DevTools/Research/JsEngine/Unity/check.sh

			if (isJavaScript || Path.GetFileName(file) == "MoonSharp.Interpreter.dll")
			{
				string[] collections = Collections(file).Except(s_Accepted).ToArray();
				found += collections.Length;
				Console.WriteLine("{0}: {1} collections that il2cpp makes code of their own for", Path.GetFileName(file), collections.Length);

				foreach (string collection in collections)
					Console.WriteLine("  {0}: use GrowingArray (Rows in the JavaScript engine), a class or int in place of the struct, or add it to s_Accepted with a reason", collection);

				if (!isJavaScript && Uses(file, "HashSet`1"))
				{
					found++;
					Console.WriteLine("  HashSet: use KeySet, whose code a player has anyway. This one is 18 KB, compressed");
				}
			}
		}

		foreach (string file in args.Where(file => Path.GetFileName(file) == "UnityTestSources.dll"))
		{
			// Compiled with ENABLE_IL2CPP and without UNITY_6000_0_OR_NEWER.
			List<string> filters = Filters(file, "MoonSharp.Interpreter");
			List<string> gone = s_AcceptedFilters.ToList(), added = new List<string>();
			filters.ForEach(filter => { if (!gone.Remove(filter)) added.Add(filter); });
			found += added.Count + gone.Count;
			Console.WriteLine("{0}: {1} exception filters in the interpreter, {2} of them new", Path.GetFileName(file), filters.Count, added.Count);
			added.ForEach(filter => Console.WriteLine("  {0}: a C# exception that passes it has no stack trace before Unity 6. Use a catch block under "
				+ "ENABLE_IL2CPP && !UNITY_6000_0_OR_NEWER as in CallbackFunction.Invoke, or add it to s_AcceptedFilters", filter));
			gone.ForEach(filter => Console.WriteLine("  {0}: is gone, take it out of s_AcceptedFilters", filter));
		}

		return found == 0 && args.Length > 0 ? 0 : 1;
	}

	static List<string> Find(string file)
	{
		var places = new List<string>();

		using (var pe = new PEReader(File.OpenRead(file)))
		{
			MetadataReader metadata = pe.GetMetadataReader();
			bool player = Path.GetFileName(file) == "UnityTestSources.dll"; // compiled as one

			foreach (MethodDefinitionHandle handle in metadata.MethodDefinitions)
			{
				MethodDefinition method = metadata.GetMethodDefinition(handle);

				if (method.RelativeVirtualAddress == 0)
					continue;

				bool counts = metadata.GetString(method.Name) == nameof(CallsParse) // of this program
					|| (player && Space(metadata, method.GetDeclaringType()).StartsWith("MoonSharp.Interpreter")
						&& !Space(metadata, method.GetDeclaringType()).StartsWith("MoonSharp.Interpreter.Tests"));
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
						case OperandType.InlineMethod:
							string called = Called(metadata, MetadataTokens.EntityHandle(il.ReadInt32()));
							refused = refused || (counts && s_Dear.Any(dear => called.StartsWith(dear + "::") || called == dear)
								&& metadata.GetString(metadata.GetTypeDefinition(method.GetDeclaringType()).Name) != "LinqHelpers"); // public, and left out when a game does not call it
							name += refused ? " of " + called : "";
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

	static bool Uses(string file, string type)
	{
		using (var pe = new PEReader(File.OpenRead(file)))
		{
			MetadataReader metadata = pe.GetMetadataReader();
			return metadata.TypeReferences.Any(handle => metadata.GetString(metadata.GetTypeReference(handle).Name) == type);
		}
	}

	static string Space(MetadataReader metadata, TypeDefinitionHandle handle)
	{
		TypeDefinition type = metadata.GetTypeDefinition(handle);
		return type.IsNested ? Space(metadata, type.GetDeclaringType()) : metadata.GetString(type.Namespace);
	}

	// Type::Method for a method of another assembly in a class that is not generic, or nothing.
	static string Called(MetadataReader metadata, EntityHandle handle)
	{
		if (handle.Kind == HandleKind.MethodSpecification)
			handle = metadata.GetMethodSpecification((MethodSpecificationHandle)handle).Method;

		if (handle.Kind != HandleKind.MemberReference)
			return "";

		MemberReference member = metadata.GetMemberReference((MemberReferenceHandle)handle);

		if (member.Parent.Kind != HandleKind.TypeReference)
			return "";

		TypeReference type = metadata.GetTypeReference((TypeReferenceHandle)member.Parent);
		return metadata.GetString(type.Namespace) + "." + metadata.GetString(type.Name) + "::" + metadata.GetString(member.Name);
	}

	// The methods with an exception filter in the types of a namespace and those below it, without the tests; one with two
	// filters is there twice.
	static List<string> Filters(string file, string space)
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

				TypeDefinition type = metadata.GetTypeDefinition(method.GetDeclaringType());
				string name = metadata.GetString(type.Name) + "." + metadata.GetString(method.Name);

				while (type.IsNested)
				{
					type = metadata.GetTypeDefinition(type.GetDeclaringType());
					name = metadata.GetString(type.Name) + "." + name;
				}

				string typeSpace = metadata.GetString(type.Namespace);

				if (!typeSpace.StartsWith(space) || typeSpace.StartsWith("MoonSharp.Interpreter.Tests"))
					continue;

				foreach (ExceptionRegion region in pe.GetMethodBody(method.RelativeVirtualAddress).ExceptionRegions)
					if (region.Kind == ExceptionRegionKind.Filter)
						places.Add(name);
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

	static int Filter(string text)
	{
		try
		{
			return int.Parse(text);
		}
		catch (Exception ex) when (ex is FormatException)
		{
			return 0;
		}
	}

	static object CallsParse(string text)
	{
		return Enum.Parse(typeof(OperandType), text);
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
