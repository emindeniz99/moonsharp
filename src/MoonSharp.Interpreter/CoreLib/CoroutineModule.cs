// Disable warnings about XML documentation
#pragma warning disable 1591

using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.CoreLib
{
	/// <summary>
	/// Class implementing coroutine Lua functions 
	/// </summary>
	[MoonSharpModule(Namespace = "coroutine")]
	public class CoroutineModule
	{
		[MoonSharpModuleMethod]
		public static DynValue create(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			if (args[0].Type != DataType.Function && args[0].Type != DataType.ClrFunction)
				args.AsType(0, "create", DataType.Function); // this throws

			return executionContext.GetScript().CreateCoroutine(args[0]);
		}

		[MoonSharpModuleMethod]
		public static DynValue wrap(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			if (args[0].Type != DataType.Function && args[0].Type != DataType.ClrFunction)
				args.AsType(0, "wrap", DataType.Function); // this throws

			DynValue v = create(executionContext, args);
			// The coroutine lives in the delegate, not in AdditionalData: pcall(f) runs f with pcall's own
			// context, whose AdditionalData is pcall's.
			// The resumed value goes to the caller through the context, without a DynValue.
			DynValue c = CallbackFunction.NewInternal((ctx, a) =>
			{
				InterpreterException error;

				try
				{
					return ctx.Return(v.Coroutine.ResumeFromScript(ctx.GetScript(), a.GetArray()));
				}
				catch (InterpreterException ex) when (ex is ScriptRuntimeException || ex is SyntaxErrorException)
				{
					error = ex;
				}

				// Lua 5.2 puts the position of the call in front of the message, which has the position in
				// the coroutine already. Any other error value is propagated as it is.
				DynValue value = error.ErrorValue;

				if (value.Type == DataType.String || value.Type == DataType.Number)
					error.SetErrorValue(DynValue.NewString(ctx.CallerPosition() + value.CastToStringPlain()));

				// after the catch block, as in Processor.Processing_Loop
				(error.DispatchInfo ?? ExceptionDispatchInfo.Capture(error)).Throw();
				return null;
			});
			// it copies its arguments at once
			c.Callback.ReadsArgumentsInPlace = true;
			// only for MemoryMeter, which cannot look into the delegate
			c.Callback.AdditionalData = v;
			return c;
		}

		public static DynValue __wrap_wrapper(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			DynValue handle = (DynValue)executionContext.AdditionalData;
			return handle.Coroutine.Resume(args.GetArray());
		}

		[MoonSharpModuleMethod]
		public static DynValue resume(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			Coroutine coroutine = args.GetLuaValue(0).Object as Coroutine ?? args.AsType(0, "resume", DataType.Thread).Coroutine;

			try
			{
				LuaValue result = args.Count == 2
					? coroutine.ResumeFromScript(executionContext.GetScript(), null, args.GetLuaValue(1))
					: coroutine.ResumeFromScript(executionContext.GetScript(), args.GetArray(1));

				if (result.Type == DataType.Void)
					return executionContext.Result(true);

				if (result.IsSingle)
					return executionContext.Results(LuaValue.True, result);

				DynValue ret = result.ToDynValue();

				List<DynValue> retval = new List<DynValue>();
				retval.Add(DynValue.True);

				if (ret.Type == DataType.Tuple)
				{
					for (int i = 0; i < ret.Tuple.Length; i++)
					{
						var v = ret.Tuple[i];

						if ((i == ret.Tuple.Length - 1) && (v.Type == DataType.Tuple))
						{
							retval.AddRange(v.Tuple);
						}
						else
						{
							retval.Add(v);
						}
					}
				}
				else if (ret.Type != DataType.Void)
				{
					retval.Add(ret);
				}

				return DynValue.NewTuple(retval.ToArray());
			}
			catch (InterpreterException ex) when (ex is ScriptRuntimeException || ex is SyntaxErrorException)
			{
				// A compile error raised while running (require of a broken module) is an error like any other.
				return DynValue.NewTuple(DynValue.False, ex.ErrorValue);
			}
		}

		[MoonSharpModuleMethod]
		public static DynValue yield(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return executionContext.YieldRequestFor(args);
		}



		[MoonSharpModuleMethod]
		public static DynValue running(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			Coroutine C = executionContext.GetCallingCoroutine();
			return DynValue.NewTuple(DynValue.NewCoroutine(C), DynValue.NewBoolean(C.State == CoroutineState.Main));
		}

		[MoonSharpModuleMethod]
		public static DynValue status(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			Coroutine coroutine = args.GetLuaValue(0).Object as Coroutine ?? args.AsType(0, "status", DataType.Thread).Coroutine;
			Coroutine running = executionContext.GetCallingCoroutine();
			CoroutineState cs = coroutine.State;

			switch (cs)
			{
				case CoroutineState.Main:
				case CoroutineState.Running:
					return (coroutine == running) ?
						executionContext.Result("running") :
						executionContext.Result("normal");
				case CoroutineState.NotStarted:
				case CoroutineState.Suspended:
				case CoroutineState.ForceSuspended:
					return executionContext.Result("suspended");
				case CoroutineState.Dead:
					return executionContext.Result("dead");
				default:
					throw new InternalErrorException("Unexpected coroutine state {0}", cs);
			}
	
		}


	}
}
