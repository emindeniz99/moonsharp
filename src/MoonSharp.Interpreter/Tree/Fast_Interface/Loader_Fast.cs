using MoonSharp.Interpreter.DataStructs;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Execution.VM;
using MoonSharp.Interpreter.Tree.Expressions;

namespace MoonSharp.Interpreter.Tree.Fast_Interface
{
	internal static class Loader_Fast
	{
		internal static Expression LoadDynamicExpr(Script script, SourceCode source)
		{
			long held = script.LoadBytes;
			ScriptLoadingContext lcontext = CreateLoadingContext(script, source);

			try
			{
				lcontext.IsDynamicExpression = true;

				Expression exp;
				using (script.PerformanceStats.StartStopwatch(Diagnostics.PerformanceCounter.AstCreation))
					exp = Expression.Expr(lcontext);

				// "x = 5" is not the expression "x".
				if (lcontext.Lexer.Current.Type != TokenType.Eof)
					throw new SyntaxErrorException(lcontext.Lexer.Current, "<eof> expected near '{0}'", lcontext.Lexer.Current.Text);

				return exp;
			}
			catch (SyntaxErrorException ex)
			{
				ex.DecorateMessage(script);
				lcontext.CountFailure();
				ex.Rethrow();
				throw;
			}
			finally
			{
				script.LoadBytes = held;
			}
		}

		private static ScriptLoadingContext CreateLoadingContext(Script script, SourceCode source)
		{
			script.MainProcessor.BeginLoad();

			return new ScriptLoadingContext(script)
			{
				Scope = new BuildTimeScope(),
				Lexer = new Lexer(source.SourceID, source.Code, source.TextOrNull.Bytes(), true, script.CompiledNames, script.MainProcessor, script.Options.LuauFeatures) { Lua55 = script.Lua55, File = source.IsFile }
			};
		}

		// Fills bytecode with the code of the function and of those in it, and returns the address where it starts.
		private static int Emit(Script script, ByteCode bytecode, ScriptLoadingContext lcontext, FunctionDefinitionExpression function)
		{
			lcontext.Lexer.CountTokens();

			if (lcontext.BreakOutsideLoop != null)
				throw new SyntaxErrorException(script, lcontext.BreakOutsideLoop, "<break> at line {0} not inside a loop", lcontext.BreakOutsideLoop.FromLine);

			using (script.PerformanceStats.StartStopwatch(Diagnostics.PerformanceCounter.Compilation))
			{
				int address = Compiler.CompileAll(bytecode, function);
				bytecode.Seal();
				return address;
			}
		}

		internal static int LoadChunk(Script script, SourceCode source, ByteCode bytecode)
		{
			long held = script.LoadBytes;
			ScriptLoadingContext lcontext = CreateLoadingContext(script, source);
			Execution.Reload.HotSource hot = lcontext.Hot = bytecode.Hot;

			if (hot != null)
				lcontext.Lexer.Log(hot.Tokens = new GrowingArray<Token>());

			try
			{
				FunctionDefinitionExpression chunk;

				using (script.PerformanceStats.StartStopwatch(Diagnostics.PerformanceCounter.AstCreation))
					chunk = FunctionDefinitionExpression.Chunk(lcontext);

				if (hot != null && hot.Refused != null)
				{
					// This text cannot be exchanged: it is loaded as any other.
					bytecode.Hot = null;
					return LoadChunk(script, source, bytecode);
				}

				int start = Emit(script, bytecode, lcontext, chunk);

				if (hot != null)
					hot.Compiled(bytecode, start);

				return start;
			}
			catch (SyntaxErrorException ex)
			{
				ex.DecorateMessage(script);
				lcontext.CountFailure();
				ex.Rethrow();
				throw;
			}
			finally
			{
				script.LoadBytes = held;
			}
		}

		internal static int LoadFunction(Script script, SourceCode source, ByteCode bytecode, bool usesGlobalEnv)
		{
			long held = script.LoadBytes;
			ScriptLoadingContext lcontext = CreateLoadingContext(script, source);

			try
			{
				FunctionDefinitionExpression fnx;

				using (script.PerformanceStats.StartStopwatch(Diagnostics.PerformanceCounter.AstCreation))
					fnx = new FunctionDefinitionExpression(lcontext, usesGlobalEnv: usesGlobalEnv) { Name = source.Name };

				return Emit(script, bytecode, lcontext, fnx);
			}
			catch (SyntaxErrorException ex)
			{
				ex.DecorateMessage(script);
				lcontext.CountFailure();
				ex.Rethrow();
				throw;
			}
			finally
			{
				script.LoadBytes = held;
			}
		}
	}
}
