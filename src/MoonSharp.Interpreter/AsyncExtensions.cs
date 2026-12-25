using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.REPL;

namespace MoonSharp.Interpreter
{
	/// <summary>
	/// Calls of a script that return a task.
	///
	/// <c>CallAsync</c>, <c>DoStringAsync</c>, <c>DoStreamAsync</c>, <c>DoFileAsync</c> and <c>ResumeAsync</c> start
	/// the script on the calling thread, as their synchronous forms do. A script that calls a C# function which
	/// waits (a function that returns a task, or <see cref="ScriptExecutionContext.Await(ScriptAwaitable)"/>) is
	/// suspended there, the call returns its task, and the script goes on when the work is done: on the caller's
	/// <see cref="SynchronizationContext"/> when there is one (Unity's main thread), and otherwise on the thread
	/// that completed the work. The task is done when the script is. An error of the script is the task's
	/// exception. To run a whole script on the thread pool instead, write <c>Task.Run(() => script.DoString(code))</c>.
	///
	/// The loading methods (<c>LoadStringAsync</c> and the others, .NET only) run on the thread pool.
	/// </summary>
	public static class AsyncExtensions
	{
		private static Task<DynValue> Start(Script script, DynValue function, DynValue[] args, CancellationToken token)
		{
			try
			{
				return AsyncCall.Start(script.CreateCoroutine(function).Coroutine, args, false, token);
			}
			catch (Exception ex)
			{
				var failed = new TaskCompletionSource<DynValue>();
				failed.SetException(ex);
				return failed.Task;
			}
		}

		private static DynValue[] Convert(Script script, object[] args)
		{
			DynValue[] values = new DynValue[args.Length];

			for (int i = 0; i < values.Length; i++)
				values[i] = DynValue.FromObject(script, args[i]);

			return values;
		}

		private static Task<DynValue> Load(Func<DynValue> load, Script script, CancellationToken token)
		{
			DynValue function;

			try
			{
				function = load();
			}
			catch (Exception ex)
			{
				var failed = new TaskCompletionSource<DynValue>();
				failed.SetException(ex);
				return failed.Task;
			}

			return Start(script, function, DynValue.NoValues, token);
		}

		/// <summary>
		/// Calls this function; the script can wait for C# work on the way (see <see cref="AsyncExtensions"/>).
		/// </summary>
		public static Task<DynValue> CallAsync(this Closure function)
		{
			return Start(function.OwnerScript, DynValue.NewClosure(function), DynValue.NoValues, CancellationToken.None);
		}

		/// <summary>
		/// Calls this function with the specified args; the script can wait for C# work on the way
		/// (see <see cref="AsyncExtensions"/>).
		/// </summary>
		public static Task<DynValue> CallAsync(this Closure function, params object[] args)
		{
			return Start(function.OwnerScript, DynValue.NewClosure(function), Convert(function.OwnerScript, args), CancellationToken.None);
		}

		/// <summary>
		/// Calls this function with the specified args; the script can wait for C# work on the way
		/// (see <see cref="AsyncExtensions"/>).
		/// </summary>
		public static Task<DynValue> CallAsync(this Closure function, params DynValue[] args)
		{
			return Start(function.OwnerScript, DynValue.NewClosure(function), args, CancellationToken.None);
		}

		/// <summary>
		/// Calls this function with the specified args; the script can wait for C# work on the way
		/// (see <see cref="AsyncExtensions"/>).
		/// </summary>
		/// <param name="function">The function.</param>
		/// <param name="cancellationToken">Cancelling ends a script that waits at once: the task is cancelled and no
		/// code of the script runs any more, no error handler either. The work it waited for is not stopped: give it
		/// the same token. A script that runs is stopped before it goes on after its next wait.</param>
		/// <param name="args">The arguments to pass to the function.</param>
		public static Task<DynValue> CallAsync(this Closure function, CancellationToken cancellationToken, params DynValue[] args)
		{
			return Start(function.OwnerScript, DynValue.NewClosure(function), args, cancellationToken);
		}

		/// <summary>
		/// <see cref="CallAsync(Closure, CancellationToken, DynValue[])"/> without arguments. An overload of its own: the C# compilers of Unity 2021.3 to
		/// 6000.0 call a call with a token and nothing else ambiguous between the two that take params.
		/// </summary>
		public static Task<DynValue> CallAsync(this Closure function, CancellationToken cancellationToken)
		{
			return Start(function.OwnerScript, DynValue.NewClosure(function), DynValue.NoValues, cancellationToken);
		}

		/// <summary>
		/// <see cref="CallAsync(Closure, CancellationToken, DynValue[])"/> with arguments that are converted.
		/// </summary>
		public static Task<DynValue> CallAsync(this Closure function, CancellationToken cancellationToken, params object[] args)
		{
			return Start(function.OwnerScript, DynValue.NewClosure(function), Convert(function.OwnerScript, args), cancellationToken);
		}

		/// <summary>
		/// The signature of MoonSharp 2.0.0, for a DLL that was compiled against it; new code gets the method
		/// with one more optional parameter.
		/// </summary>
		[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
		public static Task<DynValue> DoStringAsync(this Script script, string code, Table globalContext, string codeFriendlyName)
		{
			return DoStringAsync(script, code, globalContext, codeFriendlyName, CancellationToken.None);
		}

		/// <summary>
		/// The signature of MoonSharp 2.0.0, for a DLL that was compiled against it; new code gets the method
		/// with one more optional parameter.
		/// </summary>
		[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
		public static Task<DynValue> DoStreamAsync(this Script script, Stream stream, Table globalContext, string codeFriendlyName)
		{
			return DoStreamAsync(script, stream, globalContext, codeFriendlyName, CancellationToken.None);
		}

		/// <summary>
		/// The signature of MoonSharp 2.0.0, for a DLL that was compiled against it; new code gets the method
		/// with one more optional parameter.
		/// </summary>
		[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
		public static Task<DynValue> DoFileAsync(this Script script, string filename, Table globalContext, string codeFriendlyName)
		{
			return DoFileAsync(script, filename, globalContext, codeFriendlyName, CancellationToken.None);
		}

		/// <summary>
		/// Loads and runs a string containing a Lua/MoonSharp script; the script can wait for C# work on the way
		/// (see <see cref="AsyncExtensions"/>).
		/// </summary>
		/// <param name="script">The script.</param>
		/// <param name="code">The code.</param>
		/// <param name="globalContext">The global context.</param>
		/// <param name="codeFriendlyName">Name of the code - used to report errors, etc. Also used by debuggers to locate the original source file.</param>
		/// <param name="cancellationToken">As for <see cref="CallAsync(Closure, CancellationToken, DynValue[])"/>.</param>
		public static Task<DynValue> DoStringAsync(this Script script, string code, Table globalContext = null, string codeFriendlyName = null, CancellationToken cancellationToken = default(CancellationToken))
		{
			return Load(() => script.LoadString(code, globalContext, codeFriendlyName), script, cancellationToken);
		}

		/// <summary>
		/// Loads and runs a stream containing a Lua/MoonSharp script; the script can wait for C# work on the way
		/// (see <see cref="AsyncExtensions"/>).
		/// </summary>
		public static Task<DynValue> DoStreamAsync(this Script script, Stream stream, Table globalContext = null, string codeFriendlyName = null, CancellationToken cancellationToken = default(CancellationToken))
		{
			return Load(() => script.LoadStream(stream, globalContext, codeFriendlyName), script, cancellationToken);
		}

		/// <summary>
		/// Loads and runs a file containing a Lua/MoonSharp script; the script can wait for C# work on the way
		/// (see <see cref="AsyncExtensions"/>).
		/// </summary>
		public static Task<DynValue> DoFileAsync(this Script script, string filename, Table globalContext = null, string codeFriendlyName = null, CancellationToken cancellationToken = default(CancellationToken))
		{
			return Load(() => script.LoadFile(filename, globalContext, codeFriendlyName), script, cancellationToken);
		}

		/// <summary>
		/// Calls the specified function; the script can wait for C# work on the way (see <see cref="AsyncExtensions"/>).
		/// </summary>
		public static Task<DynValue> CallAsync(this Script script, DynValue function)
		{
			return Start(script, function, DynValue.NoValues, CancellationToken.None);
		}

		/// <summary>
		/// Calls the specified function; the script can wait for C# work on the way (see <see cref="AsyncExtensions"/>).
		/// </summary>
		public static Task<DynValue> CallAsync(this Script script, DynValue function, params DynValue[] args)
		{
			return Start(script, function, args, CancellationToken.None);
		}

		/// <summary>
		/// Calls the specified function; the script can wait for C# work on the way (see <see cref="AsyncExtensions"/>).
		/// </summary>
		public static Task<DynValue> CallAsync(this Script script, DynValue function, params object[] args)
		{
			return Start(script, function, Convert(script, args), CancellationToken.None);
		}

		/// <summary>
		/// Calls the specified function; the script can wait for C# work on the way (see <see cref="AsyncExtensions"/>).
		/// </summary>
		/// <param name="script">The script.</param>
		/// <param name="function">The function, of Lua or C#.</param>
		/// <param name="cancellationToken">As for <see cref="CallAsync(Closure, CancellationToken, DynValue[])"/>.</param>
		/// <param name="args">The arguments to pass to the function.</param>
		public static Task<DynValue> CallAsync(this Script script, DynValue function, CancellationToken cancellationToken, params DynValue[] args)
		{
			return Start(script, function, args, cancellationToken);
		}

		/// <summary>
		/// <see cref="CallAsync(Script, DynValue, CancellationToken, DynValue[])"/> without arguments. An overload of its own: the C# compilers of Unity 2021.3 to
		/// 6000.0 call a call with a token and nothing else ambiguous between the two that take params.
		/// </summary>
		public static Task<DynValue> CallAsync(this Script script, DynValue function, CancellationToken cancellationToken)
		{
			return Start(script, function, DynValue.NoValues, cancellationToken);
		}

		/// <summary>
		/// <see cref="CallAsync(Script, DynValue, CancellationToken, DynValue[])"/> with arguments that are converted.
		/// </summary>
		public static Task<DynValue> CallAsync(this Script script, DynValue function, CancellationToken cancellationToken, params object[] args)
		{
			return Start(script, function, Convert(script, args), cancellationToken);
		}

		/// <summary>
		/// Calls the specified function; the script can wait for C# work on the way (see <see cref="AsyncExtensions"/>).
		/// </summary>
		public static Task<DynValue> CallAsync(this Script script, object function)
		{
			return Start(script, DynValue.FromObject(script, function), DynValue.NoValues, CancellationToken.None);
		}

		/// <summary>
		/// Calls the specified function; the script can wait for C# work on the way (see <see cref="AsyncExtensions"/>).
		/// </summary>
		public static Task<DynValue> CallAsync(this Script script, object function, params object[] args)
		{
			return Start(script, DynValue.FromObject(script, function), Convert(script, args), CancellationToken.None);
		}

		/// <summary>
		/// <see cref="CallAsync(Script, DynValue, CancellationToken, DynValue[])"/> for a function as an object, such as
		/// <c>script.Globals["main"]</c>, with arguments that are converted.
		/// </summary>
		public static Task<DynValue> CallAsync(this Script script, object function, CancellationToken cancellationToken, params object[] args)
		{
			return CallAsync(script, DynValue.FromObject(script, function), cancellationToken, args);
		}

		/// <summary>
		/// Resumes the coroutine. The task is done when the coroutine yields or ends; when it waits for C# work, it
		/// is resumed again by itself (see <see cref="AsyncExtensions"/>).
		/// </summary>
		public static Task<DynValue> ResumeAsync(this Coroutine cor, params DynValue[] args)
		{
			return AsyncCall.Start(cor, args, true, CancellationToken.None);
		}

		/// <summary>
		/// <see cref="ResumeAsync(Coroutine, DynValue[])"/> that a token can stop while the coroutine waits, as for
		/// <see cref="CallAsync(Closure, CancellationToken, DynValue[])"/>.
		/// </summary>
		public static Task<DynValue> ResumeAsync(this Coroutine cor, CancellationToken cancellationToken, params DynValue[] args)
		{
			return AsyncCall.Start(cor, args, true, cancellationToken);
		}

		/// <summary>
		/// <see cref="ResumeAsync(Coroutine, CancellationToken, DynValue[])"/> without arguments. An overload of its own: the C# compilers of Unity 2021.3 to
		/// 6000.0 call a call with a token and nothing else ambiguous between the two that take params.
		/// </summary>
		public static Task<DynValue> ResumeAsync(this Coroutine cor, CancellationToken cancellationToken)
		{
			return AsyncCall.Start(cor, DynValue.NoValues, true, cancellationToken);
		}

		/// <summary>
		/// <see cref="ResumeAsync(Coroutine, CancellationToken, DynValue[])"/> with arguments that are converted.
		/// </summary>
		public static Task<DynValue> ResumeAsync(this Coroutine cor, CancellationToken cancellationToken, params object[] args)
		{
			return AsyncCall.Start(cor, Convert(cor.OwnerScript, args), true, cancellationToken);
		}

		/// <summary>
		/// Resumes the coroutine, as <see cref="ResumeAsync(Coroutine, DynValue[])"/>.
		/// </summary>
		public static Task<DynValue> ResumeAsync(this Coroutine cor, ScriptExecutionContext context, params DynValue[] args)
		{
			return AsyncCall.Start(cor, args, true, CancellationToken.None);
		}

		/// <summary>
		/// Resumes the coroutine, as <see cref="ResumeAsync(Coroutine, DynValue[])"/>.
		/// </summary>
		public static Task<DynValue> ResumeAsync(this Coroutine cor)
		{
			return AsyncCall.Start(cor, DynValue.NoValues, true, CancellationToken.None);
		}

		/// <summary>
		/// Resumes the coroutine, as <see cref="ResumeAsync(Coroutine, DynValue[])"/>.
		/// </summary>
		public static Task<DynValue> ResumeAsync(this Coroutine cor, ScriptExecutionContext context)
		{
			return AsyncCall.Start(cor, DynValue.NoValues, true, CancellationToken.None);
		}

		/// <summary>
		/// Resumes the coroutine, as <see cref="ResumeAsync(Coroutine, DynValue[])"/>.
		/// </summary>
		public static Task<DynValue> ResumeAsync(this Coroutine cor, params object[] args)
		{
			return AsyncCall.Start(cor, Convert(cor.OwnerScript, args), true, CancellationToken.None);
		}

		/// <summary>
		/// Resumes the coroutine, as <see cref="ResumeAsync(Coroutine, DynValue[])"/>.
		/// </summary>
		public static Task<DynValue> ResumeAsync(this Coroutine cor, ScriptExecutionContext context, params object[] args)
		{
			return AsyncCall.Start(cor, Convert(cor.OwnerScript, args), true, CancellationToken.None);
		}

#if HASDYNAMIC
		private static Task<T> ExecAsync<T>(Func<T> func)
		{
			return Task.Factory.StartNew<T>(func);
		}

		private static Task ExecAsyncVoid(Action func)
		{
			return Task.Factory.StartNew(func);
		}

		/// <summary>
		/// Asynchronously loads a string containing a Lua/MoonSharp function.
		///
		/// This method is supported only on .NET 4.x.
		/// </summary>
		/// <param name="script">The script.</param>
		/// <param name="code">The code.</param>
		/// <param name="globalTable">The global table to bind to this chunk.</param>
		/// <param name="funcFriendlyName">Name of the function used to report errors, etc.</param>
		/// <returns>
		/// A DynValue containing a function which will execute the loaded code.
		/// </returns>
		public static Task<DynValue> LoadFunctionAsync(this Script script, string code, Table globalTable = null, string funcFriendlyName = null)
		{
			return ExecAsync(() => script.LoadFunction(code, globalTable, funcFriendlyName));
		}


		/// <summary>
		/// Asynchronously loads a string containing a Lua/MoonSharp script.
		///
		/// This method is supported only on .NET 4.x.
		/// </summary>
		/// <param name="script">The script.</param>
		/// <param name="code">The code.</param>
		/// <param name="globalTable">The global table to bind to this chunk.</param>
		/// <param name="codeFriendlyName">Name of the code - used to report errors, etc.</param>
		/// <returns>
		/// A DynValue containing a function which will execute the loaded code.
		/// </returns>
		public static Task<DynValue> LoadStringAsync(this Script script, string code, Table globalTable = null, string codeFriendlyName = null)
		{
			return ExecAsync(() => script.LoadString(code, globalTable, codeFriendlyName));
		}


		/// <summary>
		/// Asynchronously loads a Lua/MoonSharp script from a System.IO.Stream. NOTE: This will *NOT* close the stream!
		///
		/// This method is supported only on .NET 4.x.
		/// </summary>
		/// <param name="script">The script.</param>
		/// <param name="stream">The stream containing code.</param>
		/// <param name="globalTable">The global table to bind to this chunk.</param>
		/// <param name="codeFriendlyName">Name of the code - used to report errors, etc.</param>
		/// <returns>
		/// A DynValue containing a function which will execute the loaded code.
		/// </returns>
		public static Task<DynValue> LoadStreamAsync(this Script script, Stream stream, Table globalTable = null, string codeFriendlyName = null)
		{
			return ExecAsync(() => script.LoadStream(stream, globalTable, codeFriendlyName));
		}


		/// <summary>
		/// Asynchronously dumps a function on the specified stream.
		/// This method is supported only on .NET 4.x.
		/// </summary>
		/// <param name="script">The script.</param>
		/// <param name="function">The function.</param>
		/// <param name="stream">The stream.</param>
		/// <returns></returns>
		/// <exception cref="System.ArgumentException">function arg is not a function!
		/// or
		/// stream is readonly!
		/// or
		/// function arg has upvalues other than _ENV</exception>
		public static Task DumpAsync(this Script script, DynValue function, Stream stream)
		{
			return ExecAsyncVoid(() => script.Dump(function, stream));
		}


		/// <summary>
		/// Asynchronously loads a string containing a Lua/MoonSharp script.
		/// This method is supported only on .NET 4.x.
		/// </summary>
		/// <param name="script">The script.</param>
		/// <param name="filename">The code.</param>
		/// <param name="globalContext">The global table to bind to this chunk.</param>
		/// <param name="friendlyFilename">The filename to be used in error messages.</param>
		/// <returns>
		/// A DynValue containing a function which will execute the loaded code.
		/// </returns>
		public static Task<DynValue> LoadFileAsync(this Script script, string filename, Table globalContext = null, string friendlyFilename = null)
		{
			return ExecAsync(() => script.LoadFile(filename, globalContext, friendlyFilename));
		}


		/// <summary>
		/// Asynchronously creates a new dynamic expression.
		///
		/// This method is supported only on .NET 4.x.
		/// </summary>
		/// <param name="script">The script.</param>
		/// <param name="code">The code of the expression.</param>
		/// <returns></returns>
		public static Task<DynamicExpression> CreateDynamicExpressionAsync(this Script script, string code)
		{
			return ExecAsync(() => script.CreateDynamicExpression(code));
		}


		/// <summary>
		/// Asynchronously evaluates a REPL command.
		/// This method returns the result of the computation, or null if more input is needed for having valid code.
		/// In case of errors, exceptions are propagated to the caller.
		///
		/// This method is supported only on .NET 4.x.
		/// </summary>
		/// <param name="interpreter">The interpreter.</param>
		/// <param name="input">The input.</param>
		/// <returns>
		/// This method returns the result of the computation, or null if more input is needed for a computation.
		/// </returns>
		public static Task<DynValue> EvaluateAsync(this ReplInterpreter interpreter, string input)
		{
			return ExecAsync(() => interpreter.Evaluate(input));
		}
#endif
	}
}
