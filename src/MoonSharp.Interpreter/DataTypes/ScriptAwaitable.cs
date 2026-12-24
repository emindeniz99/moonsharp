using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using MoonSharp.Interpreter.Interop;
using MoonSharp.Interpreter.Interop.Converters;

namespace MoonSharp.Interpreter
{
	/// <summary>
	/// Work of C# code that a script waits for: a task, or any object with the awaiter pattern. A function that
	/// returns <see cref="ScriptExecutionContext.Await(ScriptAwaitable)"/> suspends the coroutine that called it;
	/// whoever drives that coroutine (<c>CallAsync</c>, or a loop of the host) resumes it when the work is done,
	/// and the result is the result of the call. An exception of the work is a script error of that call.
	/// </summary>
	public abstract class ScriptAwaitable
	{
		/// <summary>
		/// Whether the work is done. A coroutine that waits can be resumed from then on.
		/// </summary>
		public abstract bool IsCompleted { get; }

		/// <summary>
		/// Calls <paramref name="continuation"/> once when the work is done, on whichever thread completes it.
		/// </summary>
		public abstract void OnCompleted(Action continuation);

		/// <summary>
		/// The result of the work as the values of the call, or the exception that ended it.
		/// </summary>
		public abstract DynValue GetResult(Script script);

		/// <summary>
		/// The coroutine that waits was ended by the host. Returns the C# work, whose result nobody takes now.
		/// </summary>
		internal virtual ScriptAwaitable Abandon()
		{
			return this;
		}

		/// <summary>
		/// The coroutine whose work this is, for the memory limit: nothing else may refer to it.
		/// </summary>
		internal virtual Coroutine Coroutine { get { return null; } }

		/// <summary>
		/// A task without a result.
		/// </summary>
		public static ScriptAwaitable FromTask(Task task)
		{
			return new OfTask(task, null);
		}

		/// <summary>
		/// A task with a result, which is converted as the result of a method of that type is.
		/// </summary>
		public static ScriptAwaitable FromTask<T>(Task<T> task)
		{
			return new OfTask(task, s => ClrToScriptConversions.ObjectToDynValue(s, task.Result));
		}

		/// <summary>
		/// An awaiter of any type, by its three members: what the source generator writes for a method that returns
		/// <c>ValueTask</c>, Unity's <c>Awaitable</c> or another type with <c>GetAwaiter()</c>.
		/// </summary>
		/// <param name="isCompleted">The awaiter's <c>IsCompleted</c>.</param>
		/// <param name="onCompleted">The awaiter's <c>OnCompleted</c>.</param>
		/// <param name="getResult">The awaiter's <c>GetResult()</c>, converted.</param>
		public static ScriptAwaitable Create(Func<bool> isCompleted, Action<Action> onCompleted, Func<DynValue> getResult)
		{
			return new OfDelegates(isCompleted, onCompleted, getResult);
		}

		/// <summary>
		/// What a function returns to let the script wait for <paramref name="awaitable"/>: the result when the work
		/// is done already, a request that suspends the coroutine otherwise
		/// (<see cref="ScriptExecutionContext.Await(ScriptAwaitable)"/>, for generated code, which has no context). It never
		/// blocks.
		/// </summary>
		[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
		public static DynValue Return(Script script, ScriptAwaitable awaitable)
		{
			return awaitable.IsCompleted ? Result(script, awaitable) : DynValue.NewAwaitReq(awaitable);
		}

		/// <summary>
		/// <see cref="Return(Script, ScriptAwaitable)"/> for an object of a type with the awaiter pattern, found by
		/// reflection: a task, or a public <c>GetAwaiter()</c> whose result has <c>IsCompleted</c>, <c>GetResult()</c>
		/// and <see cref="INotifyCompletion"/> (<c>ValueTask</c>, Unity's <c>Awaitable</c>). An object of any other
		/// type is converted as it is.
		/// </summary>
		/// <param name="script">The script.</param>
		/// <param name="awaitable">The object.</param>
		/// <param name="declaredType">The type to read the pattern and the type of the result from: the return type
		/// of the method that gave the object. A task of an <c>async Task</c> method is an object of another type.</param>
		[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
		public static DynValue Return(Script script, object awaitable, Type declaredType)
		{
			AwaitPattern pattern = AwaitPattern.For(declaredType);
			return pattern == null ? DynValue.FromObject(script, awaitable) : pattern.Return(null, script, awaitable);
		}

		/// <summary>
		/// The result of work that is done. An exception that is not an error of a script already becomes one, so
		/// that pcall catches it.
		/// </summary>
		internal static DynValue Result(Script script, ScriptAwaitable awaitable)
		{
			Exception error;

			try
			{
				return awaitable.GetResult(script) ?? DynValue.Void;
			}
			catch (Exception ex) when (!(ex is InterpreterException))
			{
				error = ex;
			}

			// after the catch block: see AGENTS.md, "No throw inside a catch block"
			throw new ScriptRuntimeException(error);
		}

		private sealed class OfTask : ScriptAwaitable
		{
			readonly Task m_Task;
			readonly Func<Script, DynValue> m_Result;

			public OfTask(Task task, Func<Script, DynValue> result)
			{
				m_Task = task;
				m_Result = result;
			}

			public override bool IsCompleted { get { return m_Task.IsCompleted; } }

			// As C#'s await: on the SynchronizationContext of the thread that asks, in the completion itself when
			// the task completes on that thread. With ConfigureAwait(false) a task that completes on a thread
			// with a context goes to the thread pool first, which would cost Unity a frame.
			public override void OnCompleted(Action continuation)
			{
				m_Task.GetAwaiter().UnsafeOnCompleted(continuation);
			}

			public override DynValue GetResult(Script script)
			{
				m_Task.GetAwaiter().GetResult(); // throws the task's exception, not an AggregateException
				return m_Result == null ? DynValue.Void : m_Result(script);
			}
		}

		private sealed class OfDelegates : ScriptAwaitable
		{
			readonly Func<bool> m_IsCompleted;
			readonly Action<Action> m_OnCompleted;
			readonly Func<DynValue> m_GetResult;

			public OfDelegates(Func<bool> isCompleted, Action<Action> onCompleted, Func<DynValue> getResult)
			{
				m_IsCompleted = isCompleted;
				m_OnCompleted = onCompleted;
				m_GetResult = getResult;
			}

			public override bool IsCompleted { get { return m_IsCompleted(); } }
			public override void OnCompleted(Action continuation) { m_OnCompleted(continuation); }
			public override DynValue GetResult(Script script) { return m_GetResult(); }
		}
	}

	/// <summary>
	/// How to wait for an object of one type, read once from the type: when a method is registered, not when it is
	/// called.
	/// </summary>
	internal sealed class AwaitPattern
	{
		// Null for a task, which needs no reflection to be asked.
		readonly MethodInfo m_GetAwaiter, m_IsCompleted, m_GetResult;
		// The Result of a Task<T> of another T than the ones below.
		readonly PropertyInfo m_TaskResult;
		readonly bool m_HasResult;

		private AwaitPattern(MethodInfo getAwaiter, MethodInfo isCompleted, MethodInfo getResult, PropertyInfo taskResult, bool hasResult)
		{
			m_GetAwaiter = getAwaiter;
			m_IsCompleted = isCompleted;
			m_GetResult = getResult;
			m_TaskResult = taskResult;
			m_HasResult = hasResult;
		}

		/// <summary>
		/// The pattern of <paramref name="type"/>, or null when a script cannot wait for it.
		/// </summary>
		public static AwaitPattern For(Type type)
		{
			if (type == null || type.IsPrimitive || type.IsEnum || type.IsArray || type.IsByRef || type.IsPointer
				|| type == typeof(void) || type == typeof(string) || type == typeof(object)
				|| typeof(DynValue).IsAssignableFrom(type))
				return null;

			if (typeof(Task).IsAssignableFrom(type))
			{
				for (Type t = type; t != typeof(Task); t = t.BaseType)
				{
					if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(Task<>))
						return new AwaitPattern(null, null, null, t.GetProperty("Result"), true);
				}

				return new AwaitPattern(null, null, null, null, false);
			}

			MethodInfo getAwaiter = type.GetMethod("GetAwaiter", BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);

			if (getAwaiter == null || !typeof(INotifyCompletion).IsAssignableFrom(getAwaiter.ReturnType))
				return null;

			PropertyInfo isCompleted = getAwaiter.ReturnType.GetProperty("IsCompleted", BindingFlags.Public | BindingFlags.Instance);
			MethodInfo getResult = getAwaiter.ReturnType.GetMethod("GetResult", BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);

			if (isCompleted == null || isCompleted.PropertyType != typeof(bool) || isCompleted.GetGetMethod() == null || getResult == null)
				return null;

			return new AwaitPattern(getAwaiter, isCompleted.GetGetMethod(), getResult, null, getResult.ReturnType != typeof(void));
		}

		/// <summary>
		/// True for a type without the pattern whose name says that it had one: ValueTask, Awaitable, UniTask.
		/// Asked once, when a method is registered.
		/// </summary>
		public static bool LooksStripped(Type type)
		{
			return (type.IsClass || (type.IsValueType && !type.IsPrimitive && !type.IsEnum))
				&& (type.Name.Contains("Task") || type.Name.Contains("Awaitable")) && For(type) == null;
		}

		/// <summary>
		/// What a function returns for <paramref name="awaitable"/>: its result when the work is done, a request to
		/// wait otherwise.
		/// </summary>
		/// <param name="context">The context of the call, or null: a result that is there goes back through it,
		/// without a DynValue.</param>
		public DynValue Return(ScriptExecutionContext context, Script script, object awaitable)
		{
			if (awaitable == null)
				return DynValue.Nil;

			Task task = awaitable as Task;

			if (task != null && task.Status == TaskStatus.RanToCompletion)
				return TaskResult(context, script, task);

			return ScriptAwaitable.Return(script, Awaitable(awaitable));
		}

		public ScriptAwaitable Awaitable(object awaitable)
		{
			if (m_GetAwaiter == null)
				return new Reflected(this, awaitable);

			return new Reflected(this, m_GetAwaiter.InvokeUnwrapped(awaitable, null));
		}

		// The common results without a box. A Task<int> is no Task<object>, so each type is asked for.
		private DynValue TaskResult(ScriptExecutionContext context, Script script, Task task)
		{
			if (!m_HasResult)
				return DynValue.Void;

			Task<string> text = task as Task<string>;

			if (text != null)
				return context != null ? context.Return(text.Result) : text.Result == null ? DynValue.Nil : DynValue.NewString(text.Result);

			Task<DynValue> value = task as Task<DynValue>;

			if (value != null)
				return value.Result ?? DynValue.Nil;

			Task<double> number = task as Task<double>;

			if (number != null)
				return context != null ? context.Return(number.Result) : DynValue.NewNumber(number.Result);

			Task<int> integer = task as Task<int>;

			if (integer != null)
				return context != null ? context.Return(integer.Result) : DynValue.NewNumber(integer.Result);

			Task<bool> flag = task as Task<bool>;

			if (flag != null)
				return DynValue.FromBoolean(flag.Result);

			return CompiledAccess.Return(context, script, m_TaskResult.GetValue(task, null));
		}

		private sealed class Reflected : ScriptAwaitable
		{
			readonly AwaitPattern m_Pattern;
			// The task, or the awaiter in a box: its methods change the box, not a copy.
			readonly object m_Awaiter;

			public Reflected(AwaitPattern pattern, object awaiter)
			{
				m_Pattern = pattern;
				m_Awaiter = awaiter;
			}

			public override bool IsCompleted
			{
				get
				{
					return m_Pattern.m_GetAwaiter == null ? ((Task)m_Awaiter).IsCompleted
						: (bool)m_Pattern.m_IsCompleted.InvokeUnwrapped(m_Awaiter, null);
				}
			}

			public override void OnCompleted(Action continuation)
			{
				if (m_Pattern.m_GetAwaiter == null)
					((Task)m_Awaiter).GetAwaiter().UnsafeOnCompleted(continuation);
				else
					((INotifyCompletion)m_Awaiter).OnCompleted(continuation);
			}

			public override DynValue GetResult(Script script)
			{
				if (m_Pattern.m_GetAwaiter == null)
				{
					Task task = (Task)m_Awaiter;
					task.GetAwaiter().GetResult(); // throws the task's exception, not an AggregateException
					return m_Pattern.TaskResult(null, script, task);
				}

				object result = m_Pattern.m_GetResult.InvokeUnwrapped(m_Awaiter, null);
				return m_Pattern.m_HasResult ? ClrToScriptConversions.ObjectToDynValue(script, result) : DynValue.Void;
			}
		}
	}
}
