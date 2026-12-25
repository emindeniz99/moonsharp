// Disable warnings about XML documentation
#pragma warning disable 1591

using System.Collections.Generic;
using MoonSharp.Interpreter.Execution.VM;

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


		// The function that calling <paramref name="v"/> runs: its __call, or the __call of that when it is a table
		// again, as a call in a script of Lua 5.5 follows it (Lua 5.2 looks once). Each value on the way goes before
		// the arguments. Null when the chain ends in no function: the error of Lua 5.5 is about the last value of
		// the chain, that of Lua 5.2 about the value that the script gave.
		private static DynValue[] FollowCall(ScriptExecutionContext executionContext, CallbackArguments args, ref DynValue v)
		{
			var a = new List<DynValue>(args.Count + 1);

			for (int i = 1; i < args.Count; i++)
				a.Add(args[i]);

			DynValue f = v;

			for (int i = 0; i < (executionContext.Lua55 ? Processor.MaxIndexLoop : 1); i++)
			{
				DynValue metamethod = executionContext.GetMetamethod(f, "__call");

				if (metamethod == null)
					break;

				a.Insert(0, f);
				f = metamethod;

				if (f.Type == DataType.Function || f.Type == DataType.ClrFunction)
				{
					v = f;
					return a.ToArray();
				}
			}

			if (executionContext.Lua55)
				v = f;

			return null;
		}

		private static DynValue SetErrorHandlerStrategy(string funcName, 
			ScriptExecutionContext executionContext, 
			CallbackArguments args,
			DynValue handlerBeforeUnwind)
		{
			if (args.Count == 0)
				throw ScriptRuntimeException.BadArgument(0, funcName, "value expected");

			DynValue v = args[0];
			DynValue[] a = null;

			if (v.Type != DataType.Function && v.Type != DataType.ClrFunction)
				a = FollowCall(executionContext, args, ref v);

			if (a == null)
			{
				a = new DynValue[args.Count - 1];

				for (int i = 1; i < args.Count; i++)
					a[i - 1] = args[i];
			}

			if (v.Type == DataType.ClrFunction)
			{
				try
				{
					// As the VM counts a call of a C# function: its first argument and a single string result.
					if (a.Length > 0 && a[0].Type == DataType.String)
						executionContext.StringWork(a[0].String.Length);

					Processor.EnterNative();
					DynValue ret;

					try
					{
						ret = v.Callback.Invoke(executionContext.For(v.Callback), a);
					}
					finally
					{
						Processor.LeaveNative();
					}

					if (ret.Type == DataType.String)
						executionContext.StringWork(ret.String.Length);

					return ret.Type == DataType.TailCallRequest || ret.Type == DataType.YieldRequest
						? ProtectRequest(executionContext.GetScript(), ret, funcName, handlerBeforeUnwind) : DynValue.NewTupleNested(DynValue.True, ret);
				}
				catch (ScriptRuntimeException ex)
				{
					NameTheLibrary(executionContext.GetScript(), v.Callback, ex);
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
				return ErrorResult(executionContext, handlerBeforeUnwind, ScriptRuntimeException.AttemptToCallNonFunc(v.Type));
			}
			else if (v.Function.OwnerScript != executionContext.GetScript())
			{
				// The call would refuse it before the frame that carries these handlers exists.
				return ErrorResult(executionContext, handlerBeforeUnwind, Processor.FunctionOfAnotherScript());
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

		/// <summary>
		/// The request of a C# function that pcall or xpcall called, with their handlers.
		/// </summary>
		internal static DynValue ProtectRequest(Script script, DynValue request, string funcName, DynValue handlerBeforeUnwind)
		{
			TailCallData call = request.Type == DataType.TailCallRequest ? request.TailCallData : null;

			// Only a function of this script: the call refuses any other value before the frame that carries pcall's
			// handlers exists.
			bool isPlainTailCall = call != null && call.Continuation == null && call.ErrorHandler == null
				&& (call.Function.Type == DataType.ClrFunction
					|| (call.Function.Type == DataType.Function && call.Function.Function.OwnerScript == script));

			// A function that goes on with handlers of its own (tostring's check of __tostring), asks for a call of
			// a value that is no function, or yields (pcall(coroutine.yield)): hand its request to the VM from a
			// function that carries pcall's handlers. The VM keeps that frame until the request completes.
			return DynValue.NewTailCallReq(new TailCallData()
			{
				Args = isPlainTailCall ? call.Args : new DynValue[0],
				Function = isPlainTailCall ? call.Function : CallbackFunction.NewInternal((c, x) => request, funcName),
				Continuation = new CallbackFunction(pcall_continuation, funcName),
				ErrorHandler = new CallbackFunction(pcall_onerror, funcName),
				ErrorHandlerBeforeUnwind = handlerBeforeUnwind
			});
		}

		/// <summary>
		/// A library function that pcall itself called has no name at the call, so Lua looks for it in the libraries
		/// and writes "bad argument #1 to 'string.rep'" where a call from a script says 'rep' (luaL_argerror).
		/// </summary>
		internal static void NameTheLibrary(Script script, CallbackFunction callee, ScriptRuntimeException ex)
		{
			ex.NameTheFunction(callee.Name);
			string message = ex.Message;
			int at = ex.DecoratedMessage == message && callee.Name != null && message.StartsWith("bad argument #", System.StringComparison.Ordinal)
				? message.IndexOf(" to '" + callee.Name + "' ", System.StringComparison.Ordinal) : -1;

			if (at < 0)
				return;

			foreach (TablePair library in script.Globals.Pairs)
			{
				if (library.Value.Type != DataType.Table || library.Key.Type != DataType.String || library.Value.Table == script.Globals)
					continue;

				DynValue function = library.Value.Table.RawGet(callee.Name);

				if (function != null && function.Type == DataType.ClrFunction && function.Callback == callee)
				{
					ex.DecoratedMessage = message.Insert(at + 5, library.Key.String + ".");
					return;
				}
			}
		}

		private static DynValue ErrorResult(ScriptExecutionContext executionContext, DynValue messageHandler, ScriptRuntimeException ex)
		{
			executionContext.PerformMessageDecorationBeforeUnwind(messageHandler, ex);
			executionContext.LibraryWork(1000); // as FillDebugData counts an error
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
			if (args.Count < 2)
				throw ScriptRuntimeException.BadArgument(1, "xpcall", "value expected");

			List<DynValue> a = new List<DynValue>();

			for (int i = 0; i < args.Count; i++)
			{
				if (i != 1)
					a.Add(args[i]);
			}

			DynValue handler = args[1];

			// Lua 5.2 takes any value as the handler; an error then has no function to call (a __call metamethod
			// does not count), which is its "error in error handling".
			if (handler.Type != DataType.Function && handler.Type != DataType.ClrFunction)
				handler = DynValue.NewCallback(xpcall_nohandler, "xpcall");

			return SetErrorHandlerStrategy("xpcall", executionContext, new CallbackArguments(a, false), handler);
		}

		private static DynValue xpcall_nohandler(ScriptExecutionContext executionContext, CallbackArguments args)
		{
			return DynValue.NewString("error in error handling");
		}

	}
}
