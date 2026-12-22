#if (!UNITY_5) || UNITY_STANDALONE

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using MoonSharp.Interpreter;
using MoonSharp.VsCodeDebugger.SDK;

namespace MoonSharp.VsCodeDebugger.DebuggerLogic
{
	internal static class VariableInspector
	{
		private static readonly Regex s_Name = new Regex(@"^[A-Za-z_][A-Za-z0-9_]*$");

		/// <param name="reference">Gives the variablesReference of a value, 0 when it has nothing to show.</param>
		internal static void InspectVariable(DynValue v, List<Variable> variables, Func<DynValue, int> reference)
		{
			if (v.Type != DataType.Table && v.Type != DataType.Tuple)
			{
				variables.Add(new Variable("(value)", v.ToPrintString(), v.Type.ToLuaDebuggerString()));
				variables.Add(new Variable("(val #id)", v.ReferenceID.ToString(), null));
			}

			switch (v.Type)
			{
				case DataType.Tuple:
					for (int i = 0; i < v.Tuple.Length; i++)
					{
						DynValue value = v.Tuple[i] ?? DynValue.Void;
						variables.Add(new Variable("[" + (i + 1) + "]", value.ToDebugPrintString(), value.Type.ToLuaDebuggerString(), reference(value)));
					}
					break;
				case DataType.Function:
					variables.Add(new Variable("(address)", v.Function.EntryPointByteCodeLocation.ToString("X8"), null));
					variables.Add(new Variable("(upvalues)", v.Function.GetUpvaluesCount().ToString(), null));
					variables.Add(new Variable("(upvalues type)", v.Function.GetUpvaluesType().ToString(), null));
					break;
				case DataType.Table:
					InspectTable(v.Table, variables, reference);
					break;
				case DataType.UserData:
					if (v.UserData.Descriptor != null)
					{
						variables.Add(new Variable("(descriptor)", v.UserData.Descriptor.Name, null));
					}
					else
					{
						variables.Add(new Variable("(descriptor)", "null!", DataType.Nil.ToLuaDebuggerString()));
					}

					variables.Add(new Variable("(native object)", v.UserData.Object != null ? v.UserData.Object.GetType().Name : "(null)", null));
					break;
				case DataType.Thread:
					variables.Add(new Variable("(coroutine state)", v.Coroutine.State.ToString(), null));
					variables.Add(new Variable("(coroutine type)", v.Coroutine.Type.ToString(), null));
					variables.Add(new Variable("(auto-yield counter)", v.Coroutine.AutoYieldCounter.ToString(), null));
					break;
				case DataType.ClrFunction:
					variables.Add(new Variable("(name)", v.Callback.Name ?? "(unnamed)", null));
					break;
				case DataType.TailCallRequest:
				case DataType.YieldRequest:
				case DataType.Nil:
				case DataType.Void:
				case DataType.Boolean:
				case DataType.Number:
				case DataType.String:
				default:
					break;
			}
		}

		private static void InspectTable(Table table, List<Variable> variables, Func<DynValue, int> reference)
		{
			if (table.MetaTable != null)
			{
				variables.Add(new Variable("(metatable)", "CLR Table", "Table", reference(DynValue.NewTable(table.MetaTable))));
			}

			foreach (TablePair p in table.Pairs)
			{
				variables.Add(new Variable(GetFieldName(p.Key), p.Value.ToDebugPrintString(), p.Value.Type.ToLuaDebuggerString(), reference(p.Value)));
			}
		}

		// A key as Lua code writes it: x, ["not a name"], [1], [true].
		private static string GetFieldName(DynValue key)
		{
			return key.Type == DataType.String && s_Name.IsMatch(key.String) ? key.String : "[" + key.ToDebugPrintString() + "]";
		}

		internal static bool HasChildren(DynValue v)
		{
			switch (v.Type)
			{
				case DataType.Table:
				case DataType.Tuple:
				case DataType.Function:
				case DataType.ClrFunction:
				case DataType.UserData:
				case DataType.Thread:
					return true;
				default:
					return false;
			}
		}

		/// <summary>
		/// Assigns a field of a table that <see cref="InspectVariable"/> showed under this name.
		/// </summary>
		internal static void SetField(DynValue owner, string name, DynValue value)
		{
			if (owner.Type == DataType.Table)
			{
				foreach (TablePair p in owner.Table.Pairs)
				{
					if (GetFieldName(p.Key) == name)
					{
						owner.Table.Set(p.Key, value);
						return;
					}
				}
			}

			throw new ArgumentException("cannot assign '" + name + "'");
		}
	}
}

#endif
