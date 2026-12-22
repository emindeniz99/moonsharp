// Disable warnings about XML documentation
#pragma warning disable 1591

using System.Collections.Generic;

namespace MoonSharp.Interpreter.CoreLib
{
	/// <summary>
	/// Class implementing error handling Lua functions (pcall and xpcall)
	/// </summary>
	[MoonSharpModule]
	public class ErrorHandlingModule
	{
		[MoonSharpModuleMethod]
		public static DynValue pcall(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return SetErrorHandlerStrategy("pcall", executionContext, args, null);
		}


		private static DynValue SetErrorHandlerStrategy(string funcName, 
			ScriptExecutionContext executionContext, 
			CallbackArguments args,
			DynValue handlerBeforeUnwind)
		{
			if (args.Count == 0)
				throw ScriptRuntimeException.BadArgument(0, funcName, "value expected");

			DynValue v = args[0];
			int firstArg = 1;

			if (v.Type != DataType.Function && v.Type != DataType.ClrFunction)
			{
				DynValue metamethod = executionContext.GetMetamethod(v, "__call");
				if (metamethod != null && (metamethod.Type == DataType.Function || metamethod.Type == DataType.ClrFunction))
				{
					v = metamethod;
					// __call receives the original value before the supplied arguments.
					firstArg = 0;
				}
			}

			DynValue[] a = new DynValue[args.Count - firstArg];

			for (int i = firstArg; i < args.Count; i++)
				a[i - firstArg] = args[i];

			if (v.Type == DataType.ClrFunction)
			{
				try
				{
					DynValue ret = v.Callback.Invoke(executionContext.For(v.Callback), a);
					if (ret.Type == DataType.TailCallRequest && ret.TailCallData.Continuation == null && ret.TailCallData.ErrorHandler == null)
					{
						return DynValue.NewTailCallReq(new TailCallData()
						{
							Args = ret.TailCallData.Args,
							Function = ret.TailCallData.Function,
							Continuation = new CallbackFunction(pcall_continuation, funcName),
							ErrorHandler = new CallbackFunction(pcall_onerror, funcName),
							ErrorHandlerBeforeUnwind = handlerBeforeUnwind
						});
					}
					else if (ret.Type == DataType.TailCallRequest || ret.Type == DataType.YieldRequest)
					{
						// The function goes on with handlers of its own (tostring's check of __tostring) or
						// yields (pcall(coroutine.yield)). Hand its request to the VM from a function that
						// carries pcall's handlers: the VM keeps that frame until the request completes.
						return DynValue.NewTailCallReq(new TailCallData()
						{
							Args = new DynValue[0],
							Function = CallbackFunction.NewInternal((c, x) => ret, funcName),
							Continuation = new CallbackFunction(pcall_continuation, funcName),
							ErrorHandler = new CallbackFunction(pcall_onerror, funcName),
							ErrorHandlerBeforeUnwind = handlerBeforeUnwind
						});
					}
					else
					{
						return DynValue.NewTupleNested(DynValue.True, ret);
					}
				}
				catch (ScriptRuntimeException ex)
				{
					return ErrorResult(executionContext, handlerBeforeUnwind, ex);
				}
				catch (SyntaxErrorException ex)
				{
					// A compile error raised while running (require of a broken module) is an error like any other.
					return ErrorResult(executionContext, handlerBeforeUnwind, new ScriptRuntimeException(ex.DecoratedMessage ?? ex.Message));
				}
			}
			else if (v.Type != DataType.Function)
			{
				return DynValue.NewTupleNested(DynValue.False, DynValue.NewString(ScriptRuntimeException.AttemptToCallNonFunc(v.Type).Message));
			}
			else
			{
				return DynValue.NewTailCallReq(new TailCallData()
				{
					Args = a,
					Function = v,
					Continuation = new CallbackFunction(pcall_continuation, funcName),
					ErrorHandler = new CallbackFunction(pcall_onerror, funcName),
					ErrorHandlerBeforeUnwind = handlerBeforeUnwind
				});
			}
		}

		private static DynValue ErrorResult(ScriptExecutionContext executionContext, DynValue messageHandler, ScriptRuntimeException ex)
		{
			executionContext.PerformMessageDecorationBeforeUnwind(messageHandler, ex);
			return DynValue.NewTupleNested(DynValue.False, ex.ErrorValue);
		}

		private static DynValue MakeReturnTuple(bool retstatus, CallbackArguments args)
		{
			DynValue[] rets = new DynValue[args.Count + 1];

			for (int i = 0; i < args.Count; i++)
				rets[i + 1] = args[i];

			rets[0] = DynValue.NewBoolean(retstatus);

			return DynValue.NewTuple(rets);
		}


		public static DynValue pcall_continuation(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return MakeReturnTuple(true, args);			
		}

		public static DynValue pcall_onerror(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return MakeReturnTuple(false, args);
		}


		[MoonSharpModuleMethod]
		public static DynValue xpcall(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			List<DynValue> a = new List<DynValue>();

			for (int i = 0; i < args.Count; i++)
			{
				if (i != 1)
					a.Add(args[i]);
			}

			DynValue handler = null;
			if (args[1].Type == DataType.Function || args[1].Type == DataType.ClrFunction)
			{
				handler = args[1];
			}
			else if (args[1].Type == DataType.Nil)
			{
				// Lua 5.2 takes nil as the handler; an error then has no handler to call, which is its "error in
				// error handling".
				handler = DynValue.NewCallback(xpcall_nilhandler, "xpcall");
			}
			else
			{
				args.AsType(1, "xpcall", DataType.Function, false);
			}

			return SetErrorHandlerStrategy("xpcall", executionContext, new CallbackArguments(a, false), handler);
		}

		private static DynValue xpcall_nilhandler(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return DynValue.NewString("error in error handling");
		}

	}
}
