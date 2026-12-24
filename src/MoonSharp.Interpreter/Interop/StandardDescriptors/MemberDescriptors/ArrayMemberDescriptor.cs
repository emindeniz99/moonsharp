using System;
using MoonSharp.Interpreter.Interop.BasicDescriptors;
using MoonSharp.Interpreter.Interop.Converters;

namespace MoonSharp.Interpreter.Interop
{
	/// <summary>
	/// Member descriptor for indexer of array types
	/// </summary>
	public class ArrayMemberDescriptor : ObjectCallbackMemberDescriptor, IWireableDescriptor 
	{
		bool m_IsSetter;

		/// <summary>
		/// Initializes a new instance of the <see cref="ArrayMemberDescriptor"/> class.
		/// </summary>
		/// <param name="name">The name.</param>
		/// <param name="isSetter">if set to <c>true</c> is a setter indexer.</param>
		/// <param name="indexerParams">The indexer parameters.</param>
		public ArrayMemberDescriptor(string name, bool isSetter, ParameterDescriptor[] indexerParams)
			: base(
			name,
			isSetter ? (Func<object, ScriptExecutionContext, CallbackArguments, object>)ArrayIndexerSet : (Func<object, ScriptExecutionContext, CallbackArguments, object>)ArrayIndexerGet,
			indexerParams)
		{
			m_IsSetter = isSetter;
			ExecuteKeepsNoContext = true;
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="ArrayMemberDescriptor"/> class.
		/// </summary>
		/// <param name="name">The name.</param>
		/// <param name="isSetter">if set to <c>true</c> [is setter].</param>
		public ArrayMemberDescriptor(string name, bool isSetter)
			: base(
			name,
			isSetter ? (Func<object, ScriptExecutionContext, CallbackArguments, object>)ArrayIndexerSet : (Func<object, ScriptExecutionContext, CallbackArguments, object>)ArrayIndexerGet)
		{
			m_IsSetter = isSetter;
			ExecuteKeepsNoContext = true;
		}

		/// <summary>
		/// Prepares the descriptor for hard-wiring.
		/// The descriptor fills the passed table with all the needed data for hardwire generators to generate the appropriate code.
		/// </summary>
		/// <param name="t">The table to be filled</param>
		public void PrepareForWiring(Table t)
		{
			t.Set("class", DynValue.NewString(this.GetType().FullName));
			t.Set("name", DynValue.NewString(Name));
			t.Set("setter", DynValue.NewBoolean(m_IsSetter));

			if (this.Parameters != null)
			{
				var pars = DynValue.NewPrimeTable();

				t.Set("params", pars);

				int i = 0;

				foreach (var p in Parameters)
				{
					DynValue pt = DynValue.NewPrimeTable();
					pars.Table.Set(++i, pt);
					p.PrepareForWiring(pt.Table);
				}
			}
		}

		// The usual array, without an array for its index.
		private static bool HasOneIndex(Array array, int count)
		{
			return count == 1 && array.Rank == 1;
		}

		private static int[] BuildArrayIndices(Array array, CallbackArguments args, int count)
		{
			if (count != array.Rank)
				throw new ScriptRuntimeException("wrong number of indices for an array ({0} expected, got {1})", array.Rank, count);

			int[] indices = new int[count];

			for (int i = 0; i < count; i++)
				indices[i] = ArrayIndex(array, args, i);

			return indices;
		}

		private static int ArrayIndex(Array array, CallbackArguments args, int i)
		{
			// Without a DynValue for the usual index.
			long integer = 0;
			int index = args.Lua55 && args.TryGetIntegral(i, int.MinValue, int.MaxValue, "index", out integer) ? (int)integer
				: args.TypeAt(i) == DataType.Number ? NumericConversions.TruncateToInt32(args.NumberAt(i)) : args.AsInt(i, "userdata_array_indexer");

			if (index < array.GetLowerBound(i) || index > array.GetUpperBound(i))
				throw new ScriptRuntimeException("array index out of range ({0})", index);

			return index;
		}

		private static object ArrayIndexerSet(object arrayObj, ScriptExecutionContext ctx, CallbackArguments args)
		{
			Array array = (Array)arrayObj;
			int last = args.Count - 1;
			bool oneIndex = HasOneIndex(array, last);
			int index = oneIndex ? ArrayIndex(array, args, 0) : 0;
			int[] indices = oneIndex ? null : BuildArrayIndices(array, args, last);
			object value = ScriptToClrConversions.ArgumentToObject(args, last, array.GetType().GetElementType(), "value", null, false);

			if (oneIndex)
				array.SetValue(value, index);
			else
				array.SetValue(value, indices);

			return DynValue.Void;
		}


		private static object ArrayIndexerGet(object arrayObj, ScriptExecutionContext ctx, CallbackArguments args)
		{
			Array array = (Array)arrayObj;

			return HasOneIndex(array, args.Count)
				? array.GetValue(ArrayIndex(array, args, 0))
				: array.GetValue(BuildArrayIndices(array, args, args.Count));
		}

	}
}
