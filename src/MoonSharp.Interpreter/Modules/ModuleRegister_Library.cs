using System;
using System.Collections;
using System.Collections.Generic;
using MoonSharp.Interpreter.CoreLib;
using MoonSharp.Interpreter.DataStructs;

namespace MoonSharp.Interpreter
{
	public static partial class ModuleRegister
	{
		/// <summary>
		/// What reflection would find on a module of the standard library, by name: reading the attributes of 170
		/// functions took two thirds of the first new Script of a process. Null for every other type. The members are in
		/// the order of the source, as reflection gives them. ModuleRegisterTests compares the two: add a new function here too.
		/// </summary>
		private static ModuleRegistration LibraryRegistration(Type module)
		{
			if (module == typeof(TableIteratorsModule))
				return new Library(module, null)
				{
					{ "ipairs", TableIteratorsModule.ipairs }, { "pairs", TableIteratorsModule.pairs },
					{ "next", TableIteratorsModule.next }
				}.Registration();

			if (module == typeof(BasicModule))
				return new Library(module, null)
				{
					{ "type", BasicModule.type }, { "assert", BasicModule.assert }, { "collectgarbage", BasicModule.collectgarbage },
					{ "error", BasicModule.error }, { "tostring", BasicModule.tostring }, { "select", BasicModule.select },
					{ "tonumber", BasicModule.tonumber }, { "print", BasicModule.print }
				}.Registration();

			if (module == typeof(MetaTableModule))
				return new Library(module, null)
				{
					{ "setmetatable", MetaTableModule.setmetatable }, { "getmetatable", MetaTableModule.getmetatable },
					{ "rawget", MetaTableModule.rawget }, { "rawset", MetaTableModule.rawset },
					{ "rawequal", MetaTableModule.rawequal }, { "rawlen", MetaTableModule.rawlen }
				}.Registration();

			if (module == typeof(StringModule))
				return new Library(module, "string")
				{
					StringModule.MoonSharpInit, { "dump", StringModule.dump }, { "char", StringModule.@char },
					{ "byte", StringModule.@byte }, { "unicode", StringModule.unicode }, { "len", StringModule.len },
					{ "match", StringModule.match }, { "gmatch", StringModule.gmatch }, { "gsub", StringModule.gsub },
					{ "find", StringModule.find }, { "lower", StringModule.lower }, { "upper", StringModule.upper },
					{ "rep", StringModule.rep }, { "format", StringModule.format }, { "reverse", StringModule.reverse },
					{ "sub", StringModule.sub }, { "startsWith", StringModule.startsWith }, { "endsWith", StringModule.endsWith },
					{ "contains", StringModule.contains }
				}.Registration();

			if (module == typeof(LoadModule))
				return new Library(module, null)
				{
					LoadModule.MoonSharpInit, { "load", LoadModule.load }, { "loadsafe", LoadModule.loadsafe },
					{ "loadstring", LoadModule.loadstring }, { "loadfile", LoadModule.loadfile },
					{ "loadfilesafe", LoadModule.loadfilesafe }, { "dofile", LoadModule.dofile },
					{ "__require_clr_impl", LoadModule.__require_clr_impl }, { "require", LoadModule.require }
				}.Registration();

			if (module == typeof(TableModule))
				return new Library(module, "table")
				{
					{ "unpack", TableModule.unpack }, { "pack", TableModule.pack }, { "sort", TableModule.sort },
					{ "insert", TableModule.insert }, { "remove", TableModule.remove }, { "concat", TableModule.concat },
					{ "maxn", TableModule.maxn }
				}.Registration();

			if (module == typeof(TableModule_Globals))
				return new Library(module, null)
				{
					{ "unpack", TableModule_Globals.unpack }, { "pack", TableModule_Globals.pack }
				}.Registration();

			if (module == typeof(ErrorHandlingModule))
				return new Library(module, null)
				{
					{ "pcall", ErrorHandlingModule.pcall }, { "xpcall", ErrorHandlingModule.xpcall }
				}.Registration();

			if (module == typeof(MathModule))
				return new Library(module, "math")
				{
					MathModule.MoonSharpInit, { "abs", MathModule.abs }, { "acos", MathModule.acos }, { "asin", MathModule.asin },
					{ "atan", MathModule.atan }, { "atan2", MathModule.atan2 }, { "ceil", MathModule.ceil },
					{ "cos", MathModule.cos }, { "cosh", MathModule.cosh }, { "deg", MathModule.deg }, { "exp", MathModule.exp },
					{ "floor", MathModule.floor }, { "fmod", MathModule.fmod }, { "frexp", MathModule.frexp },
					{ "ldexp", MathModule.ldexp }, { "log", MathModule.log }, { "log10", MathModule.log10 },
					{ "max", MathModule.max }, { "min", MathModule.min }, { "modf", MathModule.modf }, { "pow", MathModule.pow },
					{ "rad", MathModule.rad }, { "random", MathModule.random }, { "randomseed", MathModule.randomseed },
					{ "sin", MathModule.sin }, { "sinh", MathModule.sinh }, { "sqrt", MathModule.sqrt }, { "tan", MathModule.tan },
					{ "tanh", MathModule.tanh }, { "pi", MathModule.pi }, { "huge", MathModule.huge }
				}.Registration();

			if (module == typeof(CoroutineModule))
				return new Library(module, "coroutine")
				{
					{ "create", CoroutineModule.create }, { "wrap", CoroutineModule.wrap }, { "resume", CoroutineModule.resume },
					{ "yield", CoroutineModule.yield }, { "running", CoroutineModule.running }, { "status", CoroutineModule.status }
				}.Registration();

			if (module == typeof(Bit32Module))
				return new Library(module, "bit32")
				{
					{ "extract", Bit32Module.extract }, { "replace", Bit32Module.replace }, { "arshift", Bit32Module.arshift },
					{ "rshift", Bit32Module.rshift }, { "lshift", Bit32Module.lshift }, { "band", Bit32Module.band },
					{ "btest", Bit32Module.btest }, { "bor", Bit32Module.bor }, { "bnot", Bit32Module.bnot },
					{ "bxor", Bit32Module.bxor }, { "lrotate", Bit32Module.lrotate }, { "rrotate", Bit32Module.rrotate }
				}.Registration();

			if (module == typeof(DynamicModule))
				return new Library(module, "dynamic")
				{
					DynamicModule.MoonSharpInit, { "eval", DynamicModule.eval }, { "prepare", DynamicModule.prepare }
				}.Registration();

			if (module == typeof(OsSystemModule))
				return new Library(module, "os")
				{
					{ "execute", OsSystemModule.execute }, { "exit", OsSystemModule.exit }, { "getenv", OsSystemModule.getenv },
					{ "remove", OsSystemModule.remove }, { "rename", OsSystemModule.rename },
					{ "setlocale", OsSystemModule.setlocale }, { "tmpname", OsSystemModule.tmpname }
				}.Registration();

			if (module == typeof(OsTimeModule))
				return new Library(module, "os")
				{
					{ "clock", OsTimeModule.clock }, { "difftime", OsTimeModule.difftime }, { "time", OsTimeModule.time },
					{ "date", OsTimeModule.date }
				}.Registration();

			if (module == typeof(IoModule))
				return new Library(module, "io")
				{
					IoModule.MoonSharpInit, { "close", IoModule.close }, { "flush", IoModule.flush }, { "input", IoModule.input },
					{ "output", IoModule.output }, { "lines", IoModule.lines }, { "open", IoModule.open }, { "type", IoModule.type },
					{ "read", IoModule.read }, { "write", IoModule.write }, { "tmpfile", IoModule.tmpfile }
				}.Registration();

			if (module == typeof(DebugModule))
				return new Library(module, "debug")
				{
					{ "debug", DebugModule.debug }, { "getuservalue", DebugModule.getuservalue },
					{ "setuservalue", DebugModule.setuservalue }, { "getregistry", DebugModule.getregistry },
					{ "getmetatable", DebugModule.getmetatable }, { "setmetatable", DebugModule.setmetatable },
					{ "getupvalue", DebugModule.getupvalue }, { "upvalueid", DebugModule.upvalueid },
					{ "setupvalue", DebugModule.setupvalue }, { "upvaluejoin", DebugModule.upvaluejoin },
					{ "traceback", DebugModule.traceback }, { "getinfo", DebugModule.getinfo },
					{ "getlocal", DebugModule.getlocal }, { "setlocal", DebugModule.setlocal }
				}.Registration();

			if (module == typeof(JsonModule))
				return new Library(module, "json")
				{
					{ "parse", JsonModule.parse }, { "serialize", JsonModule.serialize }, { "isnull", JsonModule.isnull },
					{ "isemptyarray", JsonModule.isemptyarray }, { "null", JsonModule.@null },
					{ "emptyarray", JsonModule.emptyarray }
				}.Registration();

			if (module == typeof(Int64Module))
				return new Library(module, "int64")
				{
					Int64Module.MoonSharpInit, { "is", Int64Module.@is }, { "tostring", Int64Module.tostring },
					{ "tonumber", Int64Module.tonumber }, { "eq", Int64Module.eq }, { "band", Int64Module.band },
					{ "bor", Int64Module.bor }, { "bxor", Int64Module.bxor }, { "bnot", Int64Module.bnot },
					{ "shl", Int64Module.shl }, { "shr", Int64Module.shr }, { "sar", Int64Module.sar }
				}.Registration();

			if (module == typeof(UInt64Module))
				return new Library(module, "uint64")
				{
					UInt64Module.MoonSharpInit, { "is", UInt64Module.@is }, { "tostring", UInt64Module.tostring },
					{ "tonumber", UInt64Module.tonumber }, { "eq", UInt64Module.eq }, { "band", UInt64Module.band },
					{ "bor", UInt64Module.bor }, { "bxor", UInt64Module.bxor }, { "bnot", UInt64Module.bnot },
					{ "shl", UInt64Module.shl }, { "shr", UInt64Module.shr }
				}.Registration();

			return null;
		}

		private sealed class Library : IEnumerable
		{
			readonly Type m_Module;
			readonly string m_Namespace;
			readonly GrowingArray<ModuleMember> m_Members = new GrowingArray<ModuleMember>();

			public Library(Type module, string ns)
			{
				m_Module = module;
				m_Namespace = ns;
			}

			public void Add(string name, Func<ScriptExecutionContext, CallbackArguments, DynValue> function)
			{
				m_Members.Add(LibraryFunction(m_Module, name, function));
			}

			public void Add(Action<Table, Table> init)
			{
				m_Members.Add(new ModuleMember { Kind = ModuleMemberKind.Init, Name = "MoonSharpInit", Init = init });
			}

			public void Add(string name, string code)
			{
				m_Members.Add(new ModuleMember { Kind = ModuleMemberKind.LuaFunction, Name = name, Code = code });
			}

			public void Add(string name, double constant)
			{
				m_Members.Add(new ModuleMember { Kind = ModuleMemberKind.Constant, Name = name, Number = constant });
			}

			public ModuleRegistration Registration()
			{
				return new ModuleRegistration { Namespace = m_Namespace, Members = m_Members.ToArray() };
			}

			IEnumerator IEnumerable.GetEnumerator()
			{
				return m_Members.ToArray().GetEnumerator();
			}
		}
	}
}
