using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;

// PartSize DLL PARTS NAME...: empties every method of the DLL that a named part of the file PARTS lists, so that it does
// nothing but throw. What only such a method needs is then for the linker of Unity to drop.
static class Program
{
	static int Main(string[] args)
	{
		string[] patterns = File.ReadAllLines(args[1]).Where(l => l.Contains(": ") && args.Skip(2).Contains(l.Substring(0, l.IndexOf(':'))))
			.SelectMany(l => l.Substring(l.IndexOf(':') + 1).Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToArray();
		string[] files = patterns.Where(p => p.StartsWith("file:")).Select(p => "/" + p.Substring(5)).ToArray();
		var names = patterns.Where(p => p[0] != '@' && !p.StartsWith("file:")).Select(p => new Regex("^(" + p + ")$")).ToArray();
		string[] uses = patterns.Where(p => p[0] == '@').Select(p => p.Substring(1)).ToArray();

		var resolver = new DefaultAssemblyResolver();
		foreach (string folder in (Environment.GetEnvironmentVariable("REFERENCES") ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries))
			resolver.AddSearchDirectory(folder);

		int emptied = 0, calls = 0;
		using (var dll = AssemblyDefinition.ReadAssembly(args[0], new ReaderParameters { ReadSymbols = files.Length > 0, ReadWrite = true, InMemory = true, AssemblyResolver = resolver }))
		{
			foreach (TypeDefinition type in dll.MainModule.GetTypes().Where(t => !t.IsInterface))
				foreach (MethodDefinition method in type.Methods.Where(m => m.HasBody))
				{
					string name = type.FullName.Substring(type.FullName.LastIndexOf('.') + 1) + "::" + method.Name;

					// The fields of a class stay as they are: a static constructor that throws would change more than its part.
					if (method.Name == ".cctor")
						continue;

					if (names.Any(p => p.IsMatch(name)) || files.Any(f => method.DebugInformation.SequencePoints.Any(s => s.Document.Url.EndsWith(f))) || uses.Any(u => u != "System.Linq.Enumerable" && Uses(method, u)))
					{
						method.Body = new MethodBody(method);
						ILProcessor il = method.Body.GetILProcessor();

						// High stripping takes what comes after a call that always throws for dead code. So a setup of a part that is named by its file returns.
						if (files.Length > 0 && method.ReturnType.FullName == "System.Void")
							il.Emit(OpCodes.Ret);
						else
						{
							il.Emit(OpCodes.Ldnull);
							il.Emit(OpCodes.Throw);
						}

						emptied++;
					}
					else if (uses.Contains("System.Linq.Enumerable"))
						calls += WithoutLinq(method);
				}

			dll.Write(args[0]);
		}

		Console.WriteLine(string.Join(" ", args.Skip(2)) + ": " + emptied + " methods emptied, " + calls + " calls of LINQ replaced");
		return emptied + calls > 0 || args.Length == 2 ? 0 : 1;
	}

	static bool Uses(MethodDefinition m, string type)
	{
		return m.ReturnType.FullName.Contains(type) || m.Parameters.Any(p => p.ParameterType.FullName.Contains(type))
			|| m.Body.Variables.Any(v => v.VariableType.FullName.Contains(type))
			|| m.Body.Instructions.Any(i => i.Operand is MemberReference r && (r.DeclaringType?.FullName.Contains(type) == true || r.FullName.Contains(type)));
	}

	// A loop would take the place of such a call, which is not counted here: its arguments go, and the result is empty.
	static int WithoutLinq(MethodDefinition m)
	{
		Instruction[] calls = m.Body.Instructions.Where(i => i.Operand is MethodReference r && r.DeclaringType.FullName == "System.Linq.Enumerable" && i.OpCode == OpCodes.Call).ToArray();

		if (calls.Length == 0)
			return 0;

		m.Body.SimplifyMacros();
		ILProcessor il = m.Body.GetILProcessor();

		foreach (Instruction call in calls)
		{
			var target = (MethodReference)call.Operand;
			TypeReference result = Closed(target.ReturnType, target);
			var value = new VariableDefinition(result);
			m.Body.Variables.Add(value);
			Instruction last = call;

			for (int k = 1; k < target.Parameters.Count; k++)
			{
				Instruction pop = il.Create(OpCodes.Pop);
				il.InsertAfter(last, pop);
				last = pop;
			}

			foreach (Instruction i in new[] { il.Create(OpCodes.Ldloca, value), il.Create(OpCodes.Initobj, result), il.Create(OpCodes.Ldloc, value) })
			{
				il.InsertAfter(last, i);
				last = i;
			}

			call.OpCode = target.Parameters.Count > 0 ? OpCodes.Pop : OpCodes.Nop;
			call.Operand = null;
		}

		m.Body.InitLocals = true;
		m.Body.OptimizeMacros();
		return calls.Length;
	}

	static TypeReference Closed(TypeReference t, MethodReference method)
	{
		if (t is GenericParameter p)
			return ((GenericInstanceMethod)method).GenericArguments[p.Position];

		if (t is ArrayType a)
			return new ArrayType(Closed(a.ElementType, method), a.Rank);

		if (t is GenericInstanceType g)
		{
			var closed = new GenericInstanceType(g.ElementType);
			foreach (TypeReference argument in g.GenericArguments)
				closed.GenericArguments.Add(Closed(argument, method));
			return closed;
		}

		return t;
	}
}
