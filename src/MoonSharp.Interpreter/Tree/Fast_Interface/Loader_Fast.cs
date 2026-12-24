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
			ScriptLoadingContext lcontext = CreateLoadingContext(script, source);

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
				script.CompiledNames.RemoveFrom(lcontext.FirstName); // the expression has the ones it uses
			}
		}

		private static ScriptLoadingContext CreateLoadingContext(Script script, SourceCode source)
		{
			script.MainProcessor.BeginLoad();
			NameTable names = script.CompiledNames ?? (script.CompiledNames = new NameTable());

			return new ScriptLoadingContext(script)
			{
				FirstName = names.Count,
				Scope = new BuildTimeScope(),
				Source = source,
				Lexer = new Lexer(source.SourceID, source.Code, true, names, script.MainProcessor, script.Options.LuauFeatures) { Lua55 = script.Lua55 }
			};
		}

		// Adds the instructions that compile gives, or none when it fails, and returns their address.
		private static int Emit(Script script, ByteCode bytecode, ScriptLoadingContext lcontext, Func<int> compile)
		{
			lcontext.Lexer.CountTokens();
			int first = bytecode.BeginLoad();
			bool succeeded = false;

			try
			{
				using (script.PerformanceStats.StartStopwatch(Diagnostics.PerformanceCounter.Compilation))
				using (bytecode.EnterSource(null))
				{
					// Scripts have 0.9 to 1.2 instructions per token.
					bytecode.Reserve(lcontext.Lexer.AllTokens + lcontext.Lexer.AllTokens / 8);
					int beginIp = compile();
					bytecode.Seal(beginIp);
					RegisterCompiler.CompileAll(bytecode);
					script.CountNames(lcontext.Source, lcontext.FirstName);
					succeeded = true;
					return beginIp;
				}
			}
			finally
			{
				bytecode.EndLoad(first, succeeded);
			}
		}

		internal static int LoadChunk(Script script, SourceCode source, ByteCode bytecode)
		{
			long held = script.LoadBytes;
			int address = -1;
			ScriptLoadingContext lcontext = CreateLoadingContext(script, source);
			try
			{
				Statement stat;

				using (script.PerformanceStats.StartStopwatch(Diagnostics.PerformanceCounter.AstCreation))
					stat = new ChunkStatement(lcontext);

				address = Emit(script, bytecode, lcontext, () =>
				{
					bytecode.Emit_Nop(string.Format("Begin chunk {0}", source.Name));
					int beginIp = bytecode.GetJumpPointForLastInstruction();
					stat.Compile(bytecode);
					bytecode.Emit_Nop(string.Format("End chunk {0}", source.Name));
					return beginIp;
				});

				return address;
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

				if (address < 0)
				{
					source.DropRefs();
					script.CompiledNames.RemoveFrom(lcontext.FirstName);
				}
			}
		}

		internal static int LoadFunction(Script script, SourceCode source, ByteCode bytecode, bool usesGlobalEnv)
		{
			long held = script.LoadBytes;
			int address = -1;
			ScriptLoadingContext lcontext = CreateLoadingContext(script, source);

			try
			{
				FunctionDefinitionExpression fnx;

				using (script.PerformanceStats.StartStopwatch(Diagnostics.PerformanceCounter.AstCreation))
					fnx = new FunctionDefinitionExpression(lcontext, usesGlobalEnv);

				address = Emit(script, bytecode, lcontext, () =>
				{
					bytecode.Emit_Nop(string.Format("Begin function {0}", source.Name));
					int beginIp = fnx.CompileBody(bytecode, source.Name);
					bytecode.Emit_Nop(string.Format("End function {0}", source.Name));
					return beginIp;
				});

				return address;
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

				if (address < 0)
				{
					source.DropRefs();
					script.CompiledNames.RemoveFrom(lcontext.FirstName);
				}
			}

		}

	}
}
