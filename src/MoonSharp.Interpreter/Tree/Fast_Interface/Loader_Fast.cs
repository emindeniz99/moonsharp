using MoonSharp.Interpreter.DataStructs;
using MoonSharp.Interpreter.Debugging;
using System;
using System.Collections.Generic;
using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Execution.VM;
using MoonSharp.Interpreter.Tree.Expressions;
using MoonSharp.Interpreter.Tree.Statements;

namespace MoonSharp.Interpreter.Tree.Fast_Interface
{
	internal static class Loader_Fast
	{
		internal static DynamicExprExpression LoadDynamicExpr(Script script, SourceCode source)
		{
			long held = script.LoadBytes;
			ScriptLoadingContext lcontext = CreateLoadingContext(script, source, null);

			try
			{
				lcontext.IsDynamicExpression = true;
				lcontext.Anonymous = true;

				Expression exp;
				using (script.PerformanceStats.StartStopwatch(Diagnostics.PerformanceCounter.AstCreation))
					exp = Expression.Expr(lcontext);

				// "x = 5" is not the expression "x".
				if (lcontext.Lexer.Current.Type != TokenType.Eof)
					throw new SyntaxErrorException(lcontext.Lexer.Current, "<eof> expected near '{0}'", lcontext.Lexer.Current.Text);

				return new DynamicExprExpression(exp, lcontext);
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

		private static ScriptLoadingContext CreateLoadingContext(Script script, SourceCode source, LoadBuffers buffers)
		{
			script.MainProcessor.BeginLoad();

			return new ScriptLoadingContext(script)
			{
				Scope = new BuildTimeScope(),
				Refs = buffers != null ? buffers.Refs : new GrowingArray<SourceRef>(),
				Lexer = new Lexer(source.SourceID, source.Code, true, script.CompiledNames, script.MainProcessor, script.Options.LuauFeatures) { Lua55 = script.Lua55, File = source.IsFile }
			};
		}

		// Fills bytecode with the register code of the function, or with the instructions that compile gives, and returns the address where
		// it starts.
		private static int Emit(Script script, SourceCode source, ByteCode bytecode, ScriptLoadingContext lcontext, RegisterCandidate function)
		{
			lcontext.Lexer.CountTokens();
			source.Refs = lcontext.Refs.ToArray();

			if (lcontext.BreakOutsideLoop != null)
				throw new SyntaxErrorException(script, lcontext.BreakOutsideLoop, "<break> at line {0} not inside a loop", lcontext.BreakOutsideLoop.FromLine);

			using (script.PerformanceStats.StartStopwatch(Diagnostics.PerformanceCounter.Compilation))
			{
				int address = RegisterCompiler.CompileAll(bytecode, function);
				bytecode.Seal();
				return address;
			}
		}

		internal static int LoadChunk(Script script, SourceCode source, ByteCode bytecode)
		{
			long held = script.LoadBytes;
			ScriptLoadingContext lcontext = CreateLoadingContext(script, source, bytecode.Buffers);
			Execution.Reload.HotSource hot = lcontext.Hot = bytecode.Hot;

			if (hot != null)
				lcontext.Lexer.Log(hot.Tokens = new GrowingArray<Token>());

			try
			{
				ChunkStatement stat;

				using (script.PerformanceStats.StartStopwatch(Diagnostics.PerformanceCounter.AstCreation))
					stat = new ChunkStatement(lcontext);

				if (hot != null && hot.Refused != null)
				{
					// This text cannot be exchanged: it is loaded as any other.
					lcontext.Refs.Clear();
					bytecode.Hot = null;
					return LoadChunk(script, source, bytecode);
				}

				int start = Emit(script, source, bytecode, lcontext, stat.Candidate());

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
			ScriptLoadingContext lcontext = CreateLoadingContext(script, source, bytecode.Buffers);

			try
			{
				FunctionDefinitionExpression fnx;

				using (script.PerformanceStats.StartStopwatch(Diagnostics.PerformanceCounter.AstCreation))
					fnx = new FunctionDefinitionExpression(lcontext, usesGlobalEnv);

				return Emit(script, source, bytecode, lcontext, fnx.Candidate(source.Name));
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
