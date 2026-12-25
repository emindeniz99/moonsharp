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
		private static int Emit(Script script, SourceCode source, ByteCode bytecode, ScriptLoadingContext lcontext, RegisterCandidate function, Func<int> compile)
		{
			lcontext.Lexer.CountTokens();
			source.Refs = lcontext.Refs.ToArray();

			if (lcontext.BreakOutsideLoop != null)
				throw new SyntaxErrorException(script, lcontext.BreakOutsideLoop, "<break> at line {0} not inside a loop", lcontext.BreakOutsideLoop.FromLine);

			using (script.PerformanceStats.StartStopwatch(Diagnostics.PerformanceCounter.Compilation))
			{
				if (script.Options.RegisterVm)
				{
					int address = RegisterCompiler.CompileAll(bytecode, function);

					if (address >= 0)
					{
						bytecode.Seal();
						return address;
					}

					if (bytecode.Hot != null)
						return -1;
				}

				// Scripts have 0.9 to 1.2 instructions per token.
				bytecode.Reserve(lcontext.Lexer.AllTokens + lcontext.Lexer.AllTokens / 8);
				int beginIp;

				using (bytecode.EnterSource(null))
					beginIp = compile();

				bytecode.Seal(beginIp);
				return beginIp;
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
					return LoadChunkAsUsual(script, source, bytecode, lcontext);

				int start = Emit(script, source, bytecode, lcontext, stat.Candidate(), () =>
				{
					bytecode.Emit_Nop(string.Format("Begin chunk {0}", source.Name));
					int beginIp = bytecode.GetJumpPointForLastInstruction();
					stat.Compile(bytecode);
					bytecode.Emit_Nop(string.Format("End chunk {0}", source.Name));
					return beginIp;
				});

				if (start < 0)
				{
					hot.Refused = "a function with more variables than register code has";
					return LoadChunkAsUsual(script, source, bytecode, lcontext);
				}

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

		// A text that cannot be exchanged (HotSource.Refused).
		static int LoadChunkAsUsual(Script script, SourceCode source, ByteCode bytecode, ScriptLoadingContext lcontext)
		{
			lcontext.Refs.Clear();
			bytecode.Hot = null;
			return LoadChunk(script, source, bytecode);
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

				return Emit(script, source, bytecode, lcontext, fnx.Candidate(source.Name), () =>
				{
					bytecode.Emit_Nop(string.Format("Begin function {0}", source.Name));
					int beginIp = fnx.CompileBody(bytecode, source.Name);
					bytecode.Emit_Nop(string.Format("End function {0}", source.Name));
					return beginIp;
				});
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
