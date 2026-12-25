#if UNITY_5_3_OR_NEWER && !UNITY_EDITOR && !DEVELOPMENT_BUILD && !MOONSHARP_HOT_RELOAD
using System;
using MoonSharp.Interpreter.DataStructs;
using MoonSharp.Interpreter.Execution.VM;
using MoonSharp.Interpreter.Tree;
using MoonSharp.Interpreter.Tree.Expressions;
using MoonSharp.Interpreter.Tree.Statements;

// A player of Unity that is no development build does not have the code that exchanges a file (docs/script-reload.md): what the parser and
// the loop name of it is here, and no object of it is ever made.
namespace MoonSharp.Interpreter.Execution.Reload
{
	internal sealed class HotFile
	{
		public Closure Begin(Closure chunk, HotSource source, DynValue[] arguments) { return chunk; }
		public void Made(Closure closure) { }
	}

	internal sealed class HotSource
	{
		public HotFile File { get { return null; } }
		public GrowingArray<Token> Tokens { get; set; }
		public string Refused { get; set; }
		public void NumberVariables() { }
		public int At { get { return 0; } }
		public void Define(SymbolRef symbol) { }
		public void Assigned(Expression target) { }
		public void Function(FunctionDefinitionExpression definition, int from) { }
		public void Add(ScriptLoadingContext lcontext, Statement s, int from) { }
		public Statement[] End(ScriptLoadingContext lcontext) { return null; }
		public void Compiled(FunctionDefinitionExpression definition, int address) { }
		public void Compiled(ByteCode chunk, int address) { }
	}

	internal sealed class HotFiles
	{
		public void Add(Processor coroutine) { }
	}
}
#endif
