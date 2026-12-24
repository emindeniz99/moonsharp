using MoonSharp.Interpreter.Debugging;

namespace MoonSharp.Interpreter.Execution.VM
{
	/// <summary>
	/// One call frame. A struct stored in <see cref="CallStack"/> and used through ref, so a call allocates
	/// no frame object. Fields that only a few calls set (pcall/xpcall handlers, continuations) live in a
	/// side object, which keeps the struct small for every other call.
	/// </summary>
	internal struct CallStackItem
	{
		public int Debug_EntryPoint;
		// The names of the locals: 1 + their place in ByteCode.SymbolLists, 0 before the function has its locals.
		public int Debug_Symbols;

		// Where the call is, of a call from C# or of a C# function; for others Processor.CallLocation finds it.
		public SourceRef CallingSourceRef;

		public CallbackFunction ClrFunction;
		public CallStackItemHandlers Handlers;

		// For a Lua function: the value stack holds the function, then ArgCount arguments, then the
		// function's locals (BeginFn reserves one slot per local symbol), then its temporaries. BasePointer
		// is the index of the first local, just past the last argument. -1 for a C# function, whose
		// function and ArgCount arguments are the top of the value stack while it runs; once it has
		// returned a tail call or a yield, and waits for its result (a pending frame), ArgCount is -1 and
		// BasePointer is -2 - n, where n is the height of the value stack its result goes to.
		public int BasePointer;
		public int ReturnAddress;
		public int ArgCount;
		public CallStackItemFlags Flags;

		// Metamethod calls nested below and in this frame since the host entered the VM: Lua's nCcalls,
		// which Lua raises for each metamethod call. Normal calls keep the caller's count.
		public int CCalls;

		// Register code: a register frame's next pc while it waits for a call or a slow path.
		public int SavedPc;
		// Register code: 1 + the number of results that stand in a register frame from the function on, 0 when
		// the top of the value stack is the result.
		public int Results;

		// The running closure and its upvalues (the same array; kept here to save a load per access, but on IL2CPP a store
		// of a reference costs more than many loads).
		public Closure Function;
#if ENABLE_IL2CPP
		public Upvalue[] Upvalues { get { return Function.Upvalues; } }
#else
		public Upvalue[] Upvalues;
#endif

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
		public void SetFunction(Closure function)
		{
			Function = function;
#if !ENABLE_IL2CPP
			Upvalues = function.Upvalues;
#endif
		}

		/// <summary>
		/// Resets every field, one by one: assigning default(CallStackItem) goes through a temporary on Mono, and has a
		/// write barrier for every reference on IL2CPP.
		/// </summary>
		public void Clear()
		{
			Debug_EntryPoint = 0;
			Debug_Symbols = 0;

			if (WriteBarrier.IsFree || CallingSourceRef != null)
				CallingSourceRef = null;

			if (WriteBarrier.IsFree || ClrFunction != null)
				ClrFunction = null;

			if (WriteBarrier.IsFree || Handlers != null)
				Handlers = null;

			if (WriteBarrier.IsFree || Function != null)
				Function = null;

			BasePointer = 0;
			ReturnAddress = 0;
			ArgCount = 0;
			Flags = CallStackItemFlags.None;
			CCalls = 0;
			SavedPc = 0;
			Results = 0;
#if !ENABLE_IL2CPP
			Upvalues = null;
#endif
		}

		public CallbackFunction Continuation { get { return Handlers != null ? Handlers.Continuation : null; } }
		public CallbackFunction ErrorHandler { get { return Handlers != null ? Handlers.ErrorHandler : null; } }
		public DynValue ErrorHandlerBeforeUnwind { get { return Handlers != null ? Handlers.ErrorHandlerBeforeUnwind : null; } }
	}

	/// <summary>
	/// The rarely set parts of a call frame: a continuation (a C# function that receives the callee's
	/// result), the error handlers of pcall and xpcall, and what happens to the result on return. A frame
	/// with handlers returns through the slow path of ExecRet.
	/// </summary>
	internal sealed class CallStackItemHandlers
	{
		public CallbackFunction Continuation;
		public CallbackFunction ErrorHandler;
		public DynValue ErrorHandlerBeforeUnwind;

		// A metamethod call: its result is adjusted to one value, as Lua does (t.x is nil, not nothing,
		// when __index returns nothing).
		public bool Metamethod;

		// The frame below is a pending C# frame (see CallStackItem.ArgCount): this call's result is its
		// result, so it returns next.
		public bool ReturnsToPending;

		// The frame of a Lua function that the VM set up for pcall or xpcall
		// (Processor.ProtectedCallOfLuaFunction): the VM builds the (true, results) tuple itself on
		// return instead of calling the continuation.
		public bool ProtectedLuaCall;

		static readonly CallStackItemHandlers s_Metamethod = new CallStackItemHandlers() { Metamethod = true };

		/// <summary>
		/// The handlers of a Lua function that the VM calls for pcall (Processor.ProtectedCallOfLuaFunction):
		/// the ones the library's pcall asks for in its tail call request. One object for every such frame
		/// of every script, since handlers are never changed once a frame has them.
		/// </summary>
		internal static readonly CallStackItemHandlers ProtectedCall = new CallStackItemHandlers()
		{
			Continuation = new CallbackFunction(CoreLib.ErrorHandlingModule.pcall_continuation, "pcall"),
			ErrorHandler = new CallbackFunction(CoreLib.ErrorHandlingModule.pcall_onerror, "pcall"),
			ProtectedLuaCall = true,
		};

		static readonly CallbackFunction s_MessageHandlerContinuation = new CallbackFunction(CoreLib.ErrorHandlingModule.pcall_continuation, "xpcall");
		static readonly CallbackFunction s_MessageHandlerErrorHandler = new CallbackFunction(CoreLib.ErrorHandlingModule.pcall_onerror, "xpcall");

		/// <summary>
		/// The handlers of a Lua function that the VM calls for xpcall with message handler
		/// <paramref name="messageHandler"/>: the ones the library's xpcall asks for in its tail call
		/// request. The two callbacks are shared; the object itself is per message handler.
		/// </summary>
		internal static CallStackItemHandlers ProtectedCallWithMessageHandler(DynValue messageHandler)
		{
			return new CallStackItemHandlers()
			{
				Continuation = s_MessageHandlerContinuation,
				ErrorHandler = s_MessageHandlerErrorHandler,
				ErrorHandlerBeforeUnwind = messageHandler,
				ProtectedLuaCall = true,
			};
		}

		/// <summary>
		/// Returns the handlers object for a frame, or null when none of them is set.
		/// </summary>
		public static CallStackItemHandlers Create(CallbackFunction continuation, CallbackFunction errorHandler, DynValue errorHandlerBeforeUnwind,
			bool metamethod = false, bool returnsToPending = false)
		{
			if (continuation == null && errorHandler == null && errorHandlerBeforeUnwind == null && !returnsToPending)
				return metamethod ? s_Metamethod : null;

			return new CallStackItemHandlers()
			{
				Continuation = continuation,
				ErrorHandler = errorHandler,
				ErrorHandlerBeforeUnwind = errorHandlerBeforeUnwind,
				Metamethod = metamethod,
				ReturnsToPending = returnsToPending,
			};
		}
	}

}
