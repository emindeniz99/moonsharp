using System;
using System.Runtime.CompilerServices;
using MoonSharp.Interpreter.Debugging;
using MoonSharp.Interpreter.Execution.VM;
using MoonSharp.Interpreter.Interop.Converters;
using MoonSharp.Interpreter.Interop.LuaStateInterop;

namespace MoonSharp.Interpreter
{
	/// <summary>
	/// Class giving access to details of the environment where the script is executing
	/// </summary>
	public class ScriptExecutionContext : IScriptPrivateResource
	{
		Processor m_Processor;

		internal Processor Processor { get { return m_Processor; } }

		// Whether a function that this context calls can wait for C# work.
		internal bool CanWait { get { return m_Processor.CanWait; } }
		CallbackFunction m_Callback;
		int StackFrameIndex;

		internal ScriptExecutionContext(Processor p, CallbackFunction callBackFunction, SourceRef sourceRef, bool isDynamic = false, int stackFrameIndex = -1)
		{
			IsDynamicExecution = isDynamic;
			m_Processor = p;
			m_Callback = callBackFunction;
			CallingLocation = sourceRef;
			StackFrameIndex = stackFrameIndex;
		}

		/// <summary>
		/// Prepares a context the processor reuses for every C# function call at one call depth.
		/// </summary>
		internal void Reuse(CallbackFunction callBackFunction, SourceRef sourceRef)
		{
			if (WriteBarrier.IsFree || !ReferenceEquals(m_Callback, callBackFunction))
				m_Callback = callBackFunction;

			if (WriteBarrier.IsFree || !ReferenceEquals(CallingLocation, sourceRef))
				CallingLocation = sourceRef;
		}

		// The C# functions the processor calls with this context return a result given with Return through
		// the processor (Processor.CallResult), and give it ResultInContext instead of a new DynValue.
		internal bool LentByProcessor;

		// The same for a function that the processor runs for pcall or xpcall (ProtectedCallOfClrFunction). It is
		// apart, because the function that pcall calls was not called by Lua code: its messages have no position.
		internal bool LentForProtectedCall;

		bool IsLent
		{
			get { return LentByProcessor || LentForProtectedCall; }
		}

		/// <summary>
		/// Whether the processor called one of MoonSharp's own functions with this context. False for the
		/// context of a host callback, also when that callback passes it on to a library function.
		/// </summary>
		internal bool RunsLibraryFunction
		{
			get { return IsLent && m_Callback.ReusesContext; }
		}

		/// <summary>
		/// Lua's luaL_where(L, 1): "position: " of the call in the Lua code that called the running function,
		/// "" when C# called it (pcall, table.sort, the host).
		/// </summary>
		internal string CallerPosition()
		{
			return LentByProcessor && CallingLocation != null && !CallingLocation.IsClrLocation
				? CallingLocation.FormatLocation(GetScript()) + ": " : "";
		}

		/// <summary>
		/// What <see cref="Return(double)"/> and <see cref="Return(string)"/> give the processor: the result is
		/// in <see cref="Processor.CallResult"/>.
		/// </summary>
		internal static readonly DynValue ResultInContext = DynValue.NewNil();

		/// <summary>
		/// The result of the running callback, as <c>return context.Return(number);</c>: when the VM called the
		/// callback, the number goes onto the value stack without a new <see cref="DynValue"/>; otherwise (a call
		/// from C#) it is <see cref="DynValue.NewNumber"/>. Use it only as the callback's return value, and
		/// only from the callback this context was passed to: what it returns is a placeholder that is
		/// valid until the next call of Return in the same coroutine.
		/// </summary>
		public DynValue Return(double number)
		{
			if (!IsLent)
				return DynValue.NewNumber(number);

			m_Processor.CallResult.Set(LuaValue.FromNumber(number));
			return ResultInContext;
		}

		/// <summary>
		/// As <see cref="Return(double)"/>, for an integer: a Lua 5.5 script gets an integer, a Lua 5.2 script a number
		/// (<see cref="DynValue.NewNumber(long)"/>).
		/// </summary>
		public DynValue Return(long number)
		{
			if (!IsLent)
				return DynValue.NewNumber(number);

			if (m_Processor.Lua55)
				m_Processor.CallResult.SetInteger(number);
			else
				m_Processor.CallResult.SetNumber(number);

			return ResultInContext;
		}

		/// <summary>
		/// As <see cref="Return(double)"/>, for a string; null is nil.
		/// </summary>
		public DynValue Return(string str)
		{
			if (str == null)
				return DynValue.Nil;

			if (!IsLent)
				return DynValue.NewString(str);

			m_Processor.CallResult.Set(LuaValue.FromString(str));
			return ResultInContext;
		}

		/// <summary>
		/// As <see cref="Return(double)"/>, for any C# object, converted as <see cref="DynValue.FromObject"/> does.
		/// </summary>
		public DynValue Return(object value)
		{
			if (!LentByProcessor || value is DynValue)
				return Interop.Converters.ClrToScriptConversions.ObjectToDynValue(GetScript(), value);

			m_Processor.CallResult.Set(Interop.Converters.ClrToScriptConversions.ObjectToLuaValue(GetScript(), value));
			return ResultInContext;
		}

		/// <summary>
		/// As <see cref="Return(object)"/>, for a value of an enum, without a box when the value has a name. Called by
		/// the code that the source generator writes.
		/// </summary>
		[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
		public DynValue ReturnEnum(System.Type enumType, long value)
		{
			var descriptor = Script.GlobalOptions.CustomConverters.GetClrToScriptCustomConversion(enumType) == null
				? UserData.GetDescriptorForType(enumType, true) as Interop.StandardEnumUserDataDescriptor
				: null;

			return (descriptor != null ? descriptor.FindNamedValue(value) : null) ?? Return(System.Enum.ToObject(enumType, value));
		}

		/// <summary>
		/// Several results of the running callback, as <c>return context.Return(x, y, z);</c>: a script reads them with
		/// <c>local x, y, z = f()</c>. As <see cref="Return(double)"/>, they need no garbage when the VM called the
		/// callback; otherwise they are a tuple. Each is converted as <see cref="DynValue.FromObject"/> does.
		/// </summary>
		public DynValue Return<T1, T2>(T1 result1, T2 result2)
		{
			Script script = GetScript();
			return ReturnSeveral(2, ClrToScript<T1>.ConvertResult(script, result1), ClrToScript<T2>.ConvertResult(script, result2), LuaValue.Nil, LuaValue.Nil, LuaValue.Nil);
		}

		/// <inheritdoc cref="Return{T1, T2}(T1, T2)"/>
		public DynValue Return<T1, T2, T3>(T1 result1, T2 result2, T3 result3)
		{
			Script script = GetScript();
			return ReturnSeveral(3, ClrToScript<T1>.ConvertResult(script, result1), ClrToScript<T2>.ConvertResult(script, result2), ClrToScript<T3>.ConvertResult(script, result3), LuaValue.Nil, LuaValue.Nil);
		}

		/// <inheritdoc cref="Return{T1, T2}(T1, T2)"/>
		public DynValue Return<T1, T2, T3, T4>(T1 result1, T2 result2, T3 result3, T4 result4)
		{
			Script script = GetScript();
			return ReturnSeveral(4, ClrToScript<T1>.ConvertResult(script, result1), ClrToScript<T2>.ConvertResult(script, result2), ClrToScript<T3>.ConvertResult(script, result3), ClrToScript<T4>.ConvertResult(script, result4), LuaValue.Nil);
		}

		/// <inheritdoc cref="Return{T1, T2}(T1, T2)"/>
		public DynValue Return<T1, T2, T3, T4, T5>(T1 result1, T2 result2, T3 result3, T4 result4, T5 result5)
		{
			Script script = GetScript();
			return ReturnSeveral(5, ClrToScript<T1>.ConvertResult(script, result1), ClrToScript<T2>.ConvertResult(script, result2), ClrToScript<T3>.ConvertResult(script, result3), ClrToScript<T4>.ConvertResult(script, result4), ClrToScript<T5>.ConvertResult(script, result5));
		}

		private DynValue ReturnSeveral(int count, LuaValue a, LuaValue b, LuaValue c, LuaValue d, LuaValue e)
		{
			// The context of a member that the VM reads without a call has no callback, and no place for several results.
			// A DynValue can be a tuple itself.
			if (!LentByProcessor || m_Callback == null || !a.IsSingle || !b.IsSingle || !c.IsSingle || !d.IsSingle || !e.IsSingle)
			{
				var tuple = new DynValue[count];
				tuple[0] = CompiledAccess.NewDynValue(a);
				tuple[1] = CompiledAccess.NewDynValue(b);
				if (count > 2) tuple[2] = CompiledAccess.NewDynValue(c);
				if (count > 3) tuple[3] = CompiledAccess.NewDynValue(d);
				if (count > 4) tuple[4] = CompiledAccess.NewDynValue(e);
				return DynValue.NewTuple(tuple);
			}

			ChargeResult(ref a);
			ChargeResult(ref b);
			ChargeResult(ref c);
			ChargeResult(ref d);
			ChargeResult(ref e);

			int first;
			LuaValue[] results = ReserveResults(count, out first);
			results[first].Set(a);
			results[first + 1].Set(b);
			if (count > 2) results[first + 2].Set(c);
			if (count > 3) results[first + 3].Set(d);
			if (count > 4) results[first + 4].Set(e);
			return ResultInContext;
		}

		/// <summary>
		/// <see cref="Return(double)"/> for any VM value.
		/// </summary>
		internal DynValue Return(LuaValue value)
		{
			if (!IsLent)
				return value.ToDynValue();

			m_Processor.CallResult.Set(value);
			return ResultInContext;
		}

		/// <summary>
		/// Counts a string or an object that a function made as one of several results (<see cref="Script.MemoryLimit"/>),
		/// before the function reserves their slots: a measurement would count it on the value stack again.
		/// </summary>
		internal void ChargeResult(ref LuaValue value)
		{
			Script script = m_Processor.GetScript();

			if (script.MemoryLimit == 0 || m_Callback.MovesValues)
				return;

			if (value.Type == DataType.String)
				script.ChargeString((string)value.Object);
			else if (value.Type == DataType.ClrFunction || value.Type == DataType.UserData)
				script.Charge(MemoryMeter.ObjectBytes(value.Type, value.Object));
		}

		/// <summary>
		/// Room for several results of the running library function (<see cref="Processor.ReserveResults"/>), when
		/// <see cref="RunsLibraryFunction"/>.
		/// </summary>
		internal LuaValue[] ReserveResults(int count, out int first)
		{
			return m_Processor.ReserveResults(count, out first);
		}

		/// <summary>
		/// What <see cref="Raise"/> gives the processor.
		/// </summary>
		internal static readonly DynValue ErrorInContext = DynValue.NewNil();

		/// <summary>
		/// Raises an error of the running library function, as <c>return context.Raise(error);</c>: the processor
		/// that called the function goes to the pcall that catches it without a C# exception. Throws the error
		/// when something else called the function.
		/// </summary>
		internal DynValue Raise(ScriptRuntimeException error)
		{
			if (!RunsLibraryFunction)
				throw error;

			m_Processor.Raise(error);
			return ErrorInContext;
		}

		/// <summary>
		/// A context for <paramref name="callback"/>, called from the function this context belongs to (pcall,
		/// <see cref="Call"/>): the same processor and calling location, with the callee's own
		/// <see cref="AdditionalData"/>.
		/// </summary>
		internal ScriptExecutionContext For(CallbackFunction callback)
		{
			return new ScriptExecutionContext(m_Processor, callback, CallingLocation, IsDynamicExecution, StackFrameIndex);
		}

		/// <summary>
		/// This context, or a copy for code that may keep it after the call (a userdata method with a
		/// ScriptExecutionContext parameter): the processor lends a context it reuses for later calls. The
		/// copy is not lent, so Return in that code gives an ordinary DynValue.
		/// </summary>
		internal ScriptExecutionContext ToKeep()
		{
			if (!IsLent)
				return this;

			CallbackFunction callback = m_Callback != null && m_Callback.ServesEveryObject ? new CallbackFunction(m_Callback.ClrCallback, m_Callback.Name) : m_Callback;
			return new ScriptExecutionContext(m_Processor, callback, CallingLocation, IsDynamicExecution, StackFrameIndex);
		}

		/// <summary>
		/// The result a callback left with Return, as a VM value; the processor lets go of it.
		/// </summary>
		internal LuaValue TakeResult()
		{
			LuaValue v = m_Processor.CallResult;
			m_Processor.CallResult.SetNil();
			return v;
		}

		/// <summary>
		/// <paramref name="ret"/>, or the DynValue of the result a callback left with Return. Throws the error it
		/// left with Raise.
		/// </summary>
		internal DynValue Resolve(DynValue ret)
		{
			if (ReferenceEquals(ret, ErrorInContext))
				throw m_Processor.TakeRaisedError();

			return ReferenceEquals(ret, ResultInContext) ? m_Processor.TakeResultOffStack().ToDynValue() : ret;
		}

		/// <summary>
		/// Gets a value indicating whether this instance is running a dynamic execution.
		/// Under a dynamic execution, most methods of ScriptExecutionContext are not reliable as the
		/// processing engine of the script is not "really" running or is not available.
		/// </summary>
		public bool IsDynamicExecution
		{
			get;
			private set;
		}

		/// <summary>
		/// Gets the location of the code calling back
		/// </summary>
		public SourceRef CallingLocation
		{
			get;
			private set;
		}

		/// <summary>
		/// Gets or sets the additional data associated to this CLR function call.
		/// </summary>
		public object AdditionalData
		{
			get { return (m_Callback != null) ? m_Callback.AdditionalData : null; }
			set
			{
				if (m_Callback == null) throw new InvalidOperationException("Cannot set additional data on a context which has no callback");
				m_Callback.AdditionalData = value;
			}
		}


		/// <summary>
		/// Gets the metatable associated with the given value.
		/// </summary>
		/// <param name="value">The value.</param>
		/// <returns></returns>
		public Table GetMetatable(DynValue value)
		{
			return m_Processor.GetMetatable(value);
		}


		/// <summary>
		/// Gets the specified metamethod associated with the given value.
		/// </summary>
		/// <param name="value">The value.</param>
		/// <param name="metamethod">The metamethod name.</param>
		/// <returns></returns>
		public DynValue GetMetamethod(DynValue value, string metamethod)
		{
			return m_Processor.GetMetamethod(value, metamethod);
		}

		/// <summary>
		/// prepares a tail call request for the specified metamethod, or null if no metamethod is found.
		/// </summary>
		public DynValue GetMetamethodTailCall(DynValue value, string metamethod, params DynValue[] args)
		{
			DynValue meta = this.GetMetamethod(value, metamethod);
			if (meta == null) return null;
			return DynValue.NewTailCallReq(meta, args);
		}

		/// <summary>
		/// Gets the metamethod to be used for a binary operation using op1 and op2.
		/// </summary>
		public DynValue GetBinaryMetamethod(DynValue op1, DynValue op2, string eventName)
		{
			return m_Processor.GetBinaryMetamethod(op1, op2, eventName);
		}

		/// <summary>
		/// The __lt metamethod for two values, or nil.
		/// </summary>
		internal LuaValue GetLessThanMetamethod(LuaValue op1, LuaValue op2)
		{
			LuaValue meta;
			return m_Processor.GetBinaryMetamethod(op1, op2, "__lt", Processor.MetaLt, out meta) ? meta : LuaValue.Nil;
		}

		/// <summary>
		/// <see cref="Script.Call(DynValue, DynValue[])"/> of a Lua function with up to four arguments, without
		/// a DynValue for them or for the result.
		/// </summary>
		internal LuaValue CallFunction(Closure function, int argCount, LuaValue a1, LuaValue a2 = default(LuaValue),
			LuaValue a3 = default(LuaValue), LuaValue a4 = default(LuaValue))
		{
			return GetScript().MainProcessor.CallFromHost(function, argCount, ref a1, ref a2, ref a3, ref a4);
		}

		/// <summary>
		/// Gets the script object associated with this request
		/// </summary>
		/// <returns></returns>
		public Script GetScript()
		{
			return m_Processor.GetScript();
		}

		/// <summary>Whether the script runs Lua 5.5.</summary>
		internal bool Lua55
		{
			get { return m_Processor.Lua55; }
		}

		/// <summary>
		/// What a callback returns to let the script wait for <paramref name="awaitable"/>: the result when the work
		/// is done already, and otherwise a request that suspends the coroutine until it is. The result of the work is
		/// then the result of the call, and its exception a script error of the call. Where the script cannot be
		/// suspended (C# code is on the stack below, or the host did not call it with <c>CallAsync</c> or in a
		/// coroutine), the script gets an error; nothing ever waits by blocking.
		/// </summary>
		public DynValue Await(ScriptAwaitable awaitable)
		{
			return ScriptAwaitable.Return(GetScript(), awaitable);
		}

		/// <summary>
		/// <see cref="Await(ScriptAwaitable)"/> for a task without a result.
		/// </summary>
		public DynValue Await(System.Threading.Tasks.Task task)
		{
			// done, as most are in some games: no object for the wait
			return task.Status == System.Threading.Tasks.TaskStatus.RanToCompletion ? DynValue.Void : Await(ScriptAwaitable.FromTask(task));
		}

		/// <summary>
		/// <see cref="Await(ScriptAwaitable)"/> for a task with a result.
		/// </summary>
		public DynValue Await<T>(System.Threading.Tasks.Task<T> task)
		{
			return task.Status == System.Threading.Tasks.TaskStatus.RanToCompletion ? Return((object)task.Result) : Await(ScriptAwaitable.FromTask(task));
		}

		/// <summary>
		/// A request to yield the values of <paramref name="args"/> from the running coroutine (reused for every
		/// yield, and the values copied into a buffer the coroutine keeps).
		/// </summary>
		internal DynValue YieldRequestFor(CallbackArguments args)
		{
			return m_Processor.YieldRequestFor(args);
		}

		// Processor.LocationOfLevel, for a call from the coroutine that runs.
		internal SourceRef LocationOfLevel(int level)
		{
			return m_Processor.LocationOfLevel(level, CallingLocation);
		}

		/// <summary>
		/// Reports <paramref name="units"/> steps of work done by a long library loop (pattern matching,
		/// sorting, concatenation), so that <see cref="ScriptOptions.InterruptHandler"/> can stop it.
		/// </summary>
		internal void LibraryWork(int units)
		{
			if (m_Processor != null)
				m_Processor.LibraryWork(units);
		}

		/// <summary>
		/// <see cref="Table.Next"/> from the place that the processor remembers.
		/// </summary>
		internal bool Next(Table table, LuaValue key, ref LuaValue nextKey, ref LuaValue value, out int steps)
		{
			int position = 0;
			return table.Next(key, ref nextKey, ref value, out steps, ref (m_Processor != null ? ref m_Processor.NextPosition : ref position));
		}

		/// <summary>
		/// <see cref="LibraryWork"/> without a call of the handler, which the next one can make.
		/// </summary>
		internal void AddLibraryWork(int units)
		{
			if (m_Processor != null)
				m_Processor.AddLibraryWork(units);
		}

		/// <summary>
		/// Raises "not enough memory" when the text a library function builds is too long for the memory limit
		/// (<see cref="Script.MemoryLimit"/>). A short one is counted when the function returns it.
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		internal void CheckBuffer(int length)
		{
			if (length > 4096 && m_Processor != null)
				m_Processor.GetScript().CheckBuffer(length);
		}

		/// <summary>
		/// <see cref="CheckBuffer"/> for an array of <paramref name="count"/> new values, before the VM counts them as results.
		/// </summary>
		internal void CheckResults(int count)
		{
			CheckBuffer(24 * count); // in characters: a reference and a DynValue
		}

		/// <summary>
		/// <see cref="LibraryWork"/> for an operation that goes over <paramref name="length"/> characters once.
		/// The VM counts the arguments and the result of every library function.
		/// </summary>
		internal void StringWork(int length)
		{
			if (m_Processor != null)
				m_Processor.StringWork(length);
		}

		/// <summary>
		/// <see cref="StringWork(int)"/> for a key that a table is about to hash, when it is a string.
		/// </summary>
		internal void KeyWork(DynValue key)
		{
			if (key.Type == DataType.String && key.String.Length >= 1024)
				StringWork(key.String.Length);
		}

		/// <summary>
		/// Gets the coroutine which is performing the call
		/// </summary>
		public Coroutine GetCallingCoroutine()
		{
			return m_Processor.AssociatedCoroutine;
		}

		/// <summary>
		/// Calls a callback function implemented in "classic way".
		/// Useful to port C code from Lua, or C# code from UniLua and KopiLua.
		/// Lua : http://www.lua.org/
		/// UniLua : http://github.com/xebecnan/UniLua
		/// KopiLua : http://github.com/NLua/KopiLua
		/// </summary>
		/// <param name="args">The arguments.</param>
		/// <param name="functionName">Name of the function - for error messages.</param>
		/// <param name="callback">The callback.</param>
		/// <returns></returns>
		public DynValue EmulateClassicCall(CallbackArguments args, string functionName, Func<LuaState, int> callback)
		{
			LuaState L = new LuaState(this, args, functionName);
			int retvals = callback(L);
			return L.GetReturnValue(retvals);
		}

		/// <summary>
		/// Calls the specified function, supporting most cases. The called function must not yield.
		/// </summary>
		/// <param name="func">The function; it must be a Function or ClrFunction or have a call metamethod defined.</param>
		/// <param name="args">The arguments.</param>
		/// <returns></returns>
		/// <exception cref="ScriptRuntimeException">If the function yields, returns a tail call request with continuations/handlers or, of course, if it encounters errors.</exception>
		// A C# function, without a level of the native stack for it: Call counts one, and a __close that is a
		// C# function gets none, so that it runs at the last level too. What it calls is counted again.
		internal DynValue CallClr(DynValue func, DynValue[] args)
		{
			DynValue ret = InvokeFromClr(func.Callback, args);
			m_Processor.CountClrCall();
			return Finish(ret);
		}

		/// <summary>
		/// Carries out the tail call that a C# function asked for, when no frame of the VM can.
		/// </summary>
		internal DynValue Finish(DynValue ret)
		{
			if (ret.Type == DataType.YieldRequest)
				throw (ret.YieldRequest.Awaited != null ? ScriptRuntimeException.CannotWait(false) : ScriptRuntimeException.CannotYield()).WithoutLuaPosition();

			if (ret.Type != DataType.TailCallRequest)
				return ret;

			TailCallData tail = ret.TailCallData;

			return tail.Continuation != null || tail.ErrorHandler != null
				? this.GetScript().FinishTailCall(ret)
				: Call(tail.Function, tail.Args);
		}

		public DynValue Call(DynValue func, params DynValue[] args)
		{
			if (func.Type == DataType.Function)
			{
				return this.GetScript().Call(func, args);
			}
			else if (func.Type == DataType.ClrFunction)
			{
				Processor.EnterNative();

				try
				{
					return CallClr(func, args);
				}
				finally
				{
					Processor.LeaveNative();
				}
			}
			else
			{
				for (int maxloops = 10; maxloops > 0; maxloops--)
				{
					DynValue v = this.GetMetamethod(func, "__call");

					if (v == null || v.IsNil())
					{
						throw ScriptRuntimeException.AttemptToCallNonFunc(func.Type).WithoutLuaPosition();
					}

					// __call receives the called value before the arguments.
					DynValue[] metaargs = new DynValue[args.Length + 1];
					metaargs[0] = func;
					Array.Copy(args, 0, metaargs, 1, args.Length);

					args = metaargs;
					func = v;

					if (func.Type == DataType.Function || func.Type == DataType.ClrFunction)
					{
						return Call(func, args);
					}
				}

				throw ScriptRuntimeException.LoopInCall().WithoutLuaPosition();
			}
		}

		// Lua gives an error the position of the Lua code that called the C function which raised it. A C#
		// function that another C# function called (table.sort(t, math.max)) has no such position.
		private DynValue InvokeFromClr(CallbackFunction callback, DynValue[] args)
		{
			try
			{
				return callback.Invoke(For(callback), args, false);
			}
#if ENABLE_IL2CPP && !UNITY_6000_0_OR_NEWER
			catch (ScriptRuntimeException ex) // a filter loses the stack trace of every exception: see Processing_LoopValue
			{
				if (GetScript().Options.UseLuaErrorLocations)
					Processor.HasNoLuaPosition(ex);

				throw;
			}
#else
			catch (ScriptRuntimeException ex) when (GetScript().Options.UseLuaErrorLocations && Processor.HasNoLuaPosition(ex))
			{
				throw; // not reached: the filter only looks
			}
#endif
		}

		/// <summary>
		/// Tries to get the reference of a symbol in the current execution state
		/// </summary>
		public DynValue EvaluateSymbol(SymbolRef symref)
		{
			if (symref == null)
				return DynValue.Nil;

			return m_Processor.GetGenericSymbol(symref, StackFrameIndex);
		}

		/// <summary>
		/// Tries to get the value of a symbol in the current execution state
		/// </summary>
		public DynValue EvaluateSymbolByName(string symbol)
		{
			return this.EvaluateSymbol(this.FindSymbolByName(symbol));
		}

		/// <summary>
		/// Finds a symbol by name in the current execution state
		/// </summary>
		public SymbolRef FindSymbolByName(string symbol)
		{
			return m_Processor.FindSymbolByName(symbol, StackFrameIndex);
		}

		/// <summary>
		/// Gets the current global env, or null if not found.
		/// </summary>
		public Table CurrentGlobalEnv
		{
			get
			{
				DynValue env = EvaluateSymbolByName(WellKnownSymbols.ENV);

				if (env == null || env.Type != DataType.Table)
					return null;
				else return env.Table;
			}
		}

		/// <summary>
		/// Performs a message decoration before unwinding after an error. To be used in the implementation of xpcall like functions.
		/// </summary>
		/// <param name="messageHandler">The message handler.</param>
		/// <param name="exception">The exception.</param>
		public void PerformMessageDecorationBeforeUnwind(DynValue messageHandler, ScriptRuntimeException exception)
		{
			if (messageHandler != null)
				exception.SetErrorValue(m_Processor.PerformMessageDecorationBeforeUnwind(messageHandler, exception.ErrorValue, CallingLocation, exception.Kind == ScriptErrorKind.Memory));
			else
				exception.DecoratedMessage = exception.DecoratedMessage ?? exception.Message;
		}


		/// <summary>
		/// Gets the script owning this resource.
		/// </summary>
		/// <value>
		/// The script owning this resource.
		/// </value>
		public Script OwnerScript
		{
			get { return this.GetScript(); }
		}

	}
}
