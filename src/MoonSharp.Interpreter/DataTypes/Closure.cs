using System;
using System.Collections.Generic;
using MoonSharp.Interpreter.Execution;
using MoonSharp.Interpreter.Execution.VM;
using MoonSharp.Interpreter.Interop;
using MoonSharp.Interpreter.Interop.Converters;

namespace MoonSharp.Interpreter
{
	/// <summary>
	/// A class representing a script function
	/// </summary>
	public sealed class Closure : RefIdObject, IScriptPrivateResource
	{
		/// <summary>
		/// Type of closure based on upvalues
		/// </summary>
		public enum UpvaluesType
		{
			/// <summary>
			/// The closure has no upvalues (thus, technically, it's a function and not a closure!)
			/// </summary>
			None,
			/// <summary>
			/// The closure has _ENV as its only upvalue
			/// </summary>
			Environment,
			/// <summary>
			/// The closure is a "real" closure, with multiple upvalues
			/// </summary>
			Closure
		}


		/// <summary>
		/// Gets the entry point location in bytecode .
		/// </summary>
		public int EntryPointByteCodeLocation { get; private set; }


		/// <summary>
		/// Gets the script owning this function
		/// </summary>
		public Script OwnerScript
		{
			// IL2CPP inlines the getter of a field, and this one only when it is told to.
			[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
			get { return Chunk.Script; }
		}

		internal ByteCode Chunk;


		static readonly Upvalue[] s_NoUpvalues = new Upvalue[0];
		static readonly SymbolRef[] s_NoSymbols = new SymbolRef[0];

		/// <summary>
		/// The captured variables, in the order of the function's upvalue symbols.
		/// </summary>
		internal Upvalue[] Upvalues;

		// The register code of the function, or null: set where the closure is made, or when the stack loop enters it.
		internal Execution.VM.RegisterProto Register;

		// The upvalue symbols of the function prototype (a SymbolRef[]), shared by every closure made from it;
		// only the debugger and the debug library read their names. Once ToDelegate has made a delegate, a
		// DelegateCache that holds the symbols and the delegates: closures that never become delegates pay
		// no field for the cache.
		object m_SymbolsOrDelegates;

		sealed class DelegateCache
		{
			public SymbolRef[] Symbols;
			public Delegate First;
			public Dictionary<Type, Delegate> More;
		}

		internal SymbolRef[] UpvalueSymbols
		{
			get { return m_SymbolsOrDelegates as SymbolRef[] ?? ((DelegateCache)m_SymbolsOrDelegates).Symbols; }
		}


		/// <summary>
		/// Initializes a new instance of the <see cref="Closure"/> class whose upvalues hold the given values.
		/// </summary>
		/// <param name="script">The script.</param>
		/// <param name="idx">The index.</param>
		/// <param name="symbols">The symbols.</param>
		/// <param name="resolvedLocals">The resolved locals.</param>
		internal Closure(ByteCode chunk, int idx, SymbolRef[] symbols, DynValue[] resolvedLocals)
		{
			Chunk = chunk;

			EntryPointByteCodeLocation = idx;

			Upvalues = resolvedLocals.Length > 0 ? new Upvalue[resolvedLocals.Length] : s_NoUpvalues;

			for (int k = 0; k < resolvedLocals.Length; k++)
				Upvalues[k] = Upvalue.CreateClosed(resolvedLocals[k].ToLuaValue());

			m_SymbolsOrDelegates = symbols.Length > 0 ? symbols : s_NoSymbols;
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Closure"/> class over captured upvalues, one per
		/// symbol.
		/// </summary>
		internal Closure(ByteCode chunk, int idx, SymbolRef[] symbols, Upvalue[] upvalues)
		{
			Chunk = chunk;
			EntryPointByteCodeLocation = idx;
			Upvalues = upvalues ?? s_NoUpvalues;
			m_SymbolsOrDelegates = symbols ?? s_NoSymbols;
		}

		/// <summary>
		/// Gives this function the code of another text (HotFile). Whoever holds it calls that from now on. No symbols: those it has.
		/// </summary>
		internal void Exchange(ByteCode chunk, int address, Execution.VM.RegisterProto code, SymbolRef[] symbols, Upvalue[] upvalues)
		{
			Chunk = chunk;
			EntryPointByteCodeLocation = address;
			Register = code;
			Upvalues = upvalues;
			DelegateCache cache = m_SymbolsOrDelegates as DelegateCache;

			if (symbols != null && cache != null)
				cache.Symbols = symbols;
			else if (symbols != null)
				m_SymbolsOrDelegates = symbols;
		}

		/// <summary>
		/// Calls this function with the specified args
		/// </summary>
		/// <returns></returns>
		/// <exception cref="System.ArgumentException">Thrown if function is not of DataType.Function</exception>
		public DynValue Call()
		{
			return OwnerScript.Call(DynValue.NewClosure(this), DynValue.NoValues);
		}

		/// <summary>
		/// Calls this function with the specified args
		/// </summary>
		/// <param name="args">The arguments to pass to the function.</param>
		/// <returns></returns>
		/// <exception cref="System.ArgumentException">Thrown if function is not of DataType.Function</exception>
		public DynValue Call(params object[] args)
		{
			return OwnerScript.Call(this, args);
		}

		/// <summary>
		/// Calls this function with the specified args
		/// </summary>
		/// <param name="args">The arguments to pass to the function.</param>
		/// <returns></returns>
		/// <exception cref="System.ArgumentException">Thrown if function is not of DataType.Function</exception>
		public DynValue Call(params DynValue[] args)
		{
			return OwnerScript.Call(this, args);
		}


		/// <summary>
		/// Calls this function and returns its first result as a <typeparamref name="TResult"/>, converted as
		/// <see cref="DynValue.ToObject{T}"/> converts it. With <see cref="DynValue"/> as
		/// <typeparamref name="TResult"/>, all the results come back, as <see cref="Call()"/> returns them.
		/// </summary>
		/// <remarks>
		/// The typed calls convert arguments as <see cref="Call(object[])"/> does, but numbers, booleans,
		/// strings, tables, functions and <see cref="DynValue"/>s go to the function without boxing, without an
		/// argument array and without a <see cref="DynValue"/> each; a result of type double, float, int, long,
		/// bool, string, <see cref="Table"/> or <see cref="Closure"/> comes back without a <see cref="DynValue"/>.
		/// For a value that may be a C# function or a table with __call, and so has no Closure:
		/// <c>script.Call(value, 1, 2).ToScalar().ToObject&lt;double&gt;()</c>.
		/// </remarks>
		/// <exception cref="ScriptRuntimeException">An error of the script, or a result that is no
		/// <typeparamref name="TResult"/>.</exception>
		public TResult Call<TResult>()
		{
			return ScriptToClr<TResult>.ConvertResult(OwnerScript, OwnerScript.MainProcessor.CallFromHost(this));
		}

		/// <summary>
		/// Calls this function with one argument and returns its first result as a <typeparamref name="TResult"/>
		/// (see <see cref="Call{TResult}()"/>).
		/// </summary>
		public TResult Call<T1, TResult>(T1 arg1)
		{
			Script s = OwnerScript;
			LuaValue a1 = ClrToScript<T1>.Convert(s, arg1);
			return ScriptToClr<TResult>.ConvertResult(s, s.MainProcessor.CallFromHost(this, 1, ref a1, ref a1, ref a1, ref a1));
		}

		/// <summary>
		/// Calls this function with two arguments and returns its first result as a <typeparamref name="TResult"/>
		/// (see <see cref="Call{TResult}()"/>).
		/// </summary>
		public TResult Call<T1, T2, TResult>(T1 arg1, T2 arg2)
		{
			Script s = OwnerScript;
			LuaValue a1 = ClrToScript<T1>.Convert(s, arg1);
			LuaValue a2 = ClrToScript<T2>.Convert(s, arg2);
			return ScriptToClr<TResult>.ConvertResult(s, s.MainProcessor.CallFromHost(this, 2, ref a1, ref a2, ref a2, ref a2));
		}

		/// <summary>
		/// Calls this function with three arguments and returns its first result as a
		/// <typeparamref name="TResult"/> (see <see cref="Call{TResult}()"/>).
		/// </summary>
		public TResult Call<T1, T2, T3, TResult>(T1 arg1, T2 arg2, T3 arg3)
		{
			Script s = OwnerScript;
			LuaValue a1 = ClrToScript<T1>.Convert(s, arg1);
			LuaValue a2 = ClrToScript<T2>.Convert(s, arg2);
			LuaValue a3 = ClrToScript<T3>.Convert(s, arg3);
			return ScriptToClr<TResult>.ConvertResult(s, s.MainProcessor.CallFromHost(this, 3, ref a1, ref a2, ref a3, ref a3));
		}

		/// <summary>
		/// Calls this function with four arguments and returns its first result as a
		/// <typeparamref name="TResult"/> (see <see cref="Call{TResult}()"/>).
		/// </summary>
		public TResult Call<T1, T2, T3, T4, TResult>(T1 arg1, T2 arg2, T3 arg3, T4 arg4)
		{
			Script s = OwnerScript;
			LuaValue a1 = ClrToScript<T1>.Convert(s, arg1);
			LuaValue a2 = ClrToScript<T2>.Convert(s, arg2);
			LuaValue a3 = ClrToScript<T3>.Convert(s, arg3);
			LuaValue a4 = ClrToScript<T4>.Convert(s, arg4);
			return ScriptToClr<TResult>.ConvertResult(s, s.MainProcessor.CallFromHost(this, 4, ref a1, ref a2, ref a3, ref a4));
		}

		/// <summary>
		/// Gets a delegate of type <typeparamref name="TDelegate"/> that calls this function, converting its
		/// arguments and result as the typed <see cref="Call{T1, TResult}"/> calls do. The delegate type may
		/// be any whose Invoke has up to four parameters, none by reference. The same function returns the
		/// same delegate for a type every time, so it can be removed from an event it was added to.
		/// </summary>
		/// <remarks>
		/// On AOT platforms (IL2CPP, NativeAOT), a delegate type with value-type parameters or result needs
		/// code compiled ahead of time: list the type in <c>[assembly: MoonSharpUserDataTypes]</c> and call
		/// <c>GeneratedUserData.RegisterAll()</c>, or register a factory with
		/// <see cref="UserData.RegisterDelegateType{TDelegate}"/>. The delegate keeps this function and its
		/// script alive. <see cref="GetDelegate()"/> is the older way: its delegate takes an object[].
		/// </remarks>
		/// <exception cref="ScriptRuntimeException">The delegate type has more parameters or one by reference, or its
		/// code was not compiled ahead of time.</exception>
		public TDelegate ToDelegate<TDelegate>() where TDelegate : Delegate
		{
			return (TDelegate)ToDelegate(typeof(TDelegate));
		}

		internal Delegate ToDelegate(Type delegateType)
		{
			string error;
			Delegate d = TryToDelegate(delegateType, out error);

			if (d == null)
				throw new ScriptRuntimeException(error);

			return d;
		}

		/// <summary>Null, with the reason, when a Lua function cannot be such a delegate.</summary>
		internal Delegate TryToDelegate(Type delegateType, out string error)
		{
			DelegateCache cache = m_SymbolsOrDelegates as DelegateCache;
			Delegate d;
			error = null;

			if (cache != null)
			{
				if (cache.First.GetType() == delegateType)
					return cache.First;

				if (cache.More != null && cache.More.TryGetValue(delegateType, out d))
					return d;
			}

			d = ClosureDelegates.Create(this, delegateType, out error);

			if (d == null)
				return null;

			if (cache == null)
			{
				m_SymbolsOrDelegates = new DelegateCache() { Symbols = (SymbolRef[])m_SymbolsOrDelegates, First = d };
			}
			else
			{
				if (cache.More == null)
					cache.More = new Dictionary<Type, Delegate>();

				cache.More.Add(delegateType, d);
			}

			return d;
		}

		/// <summary>
		/// Gets a delegate wrapping calls to this scripted function
		/// </summary>
		/// <returns></returns>
		public ScriptFunctionDelegate GetDelegate()
		{
			return args => this.Call(args).ToObject();
		}

		/// <summary>
		/// Gets a delegate wrapping calls to this scripted function
		/// </summary>
		/// <typeparam name="T">The type of return value of the delegate.</typeparam>
		/// <returns></returns>
		public ScriptFunctionDelegate<T> GetDelegate<T>()
		{
			return args =>
			{
				DynValue result = this.Call(args);
				// The first of several results, as the typed calls give it; DynValue and object hold them all.
				return (typeof(T) == typeof(DynValue) || typeof(T) == typeof(object) ? result : result.ToScalar()).ToObject<T>();
			};
		}

		/// <summary>
		/// Gets the number of upvalues in this closure
		/// </summary>
		/// <returns>The number of upvalues in this closure</returns>
		public int GetUpvaluesCount()
		{
			return Upvalues.Length;
		}

		/// <summary>
		/// Gets the name of the specified upvalue.
		/// </summary>
		/// <param name="idx">The index of the upvalue.</param>
		/// <returns>The upvalue name</returns>
		public string GetUpvalueName(int idx)
		{
			return UpvalueSymbols[idx].i_Name;
		}

		/// <summary>
		/// Gets the value of an upvalue, as a read-only copy; to change the variable, use
		/// <see cref="SetUpvalue"/>.
		/// </summary>
		/// <param name="idx">The index of the upvalue.</param>
		/// <returns>The value of an upvalue </returns>
		public DynValue GetUpvalue(int idx)
		{
			return Upvalues[idx].Get().ToDynValue();
		}

		/// <summary>
		/// Sets the value of an upvalue, as debug.setupvalue does. Every closure that shares the variable,
		/// and the function that declared it while it runs, sees the new value.
		/// </summary>
		/// <param name="idx">The index of the upvalue.</param>
		/// <param name="value">The new value.</param>
		public void SetUpvalue(int idx, DynValue value)
		{
			Upvalues[idx].Set(value.ToLuaValue(OwnerScript));
		}

		/// <summary>
		/// Gets the type of the upvalues contained in this closure
		/// </summary>
		/// <returns></returns>
		public UpvaluesType GetUpvaluesType()
		{
			int count = GetUpvaluesCount();

			if (count == 0)
				return UpvaluesType.None;
			else if (count == 1 && GetUpvalueName(0) == WellKnownSymbols.ENV)
				return UpvaluesType.Environment;
			else
				return UpvaluesType.Closure;
		}


	}
}
