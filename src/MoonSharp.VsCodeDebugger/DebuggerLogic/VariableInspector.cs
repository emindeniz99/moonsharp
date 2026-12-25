#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || MOONSHARP_DEBUG_SERVER // see ReleaseBuild.cs

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using MoonSharp.Interpreter;
using MoonSharp.VsCodeDebugger.SDK;

namespace MoonSharp.VsCodeDebugger.DebuggerLogic
{
	internal static class VariableInspector
	{
		// A client asks for the locals at every stop. A string of 20 MB or a table of a million fields would keep the
		// script, the connection and the editor busy for seconds each time.
		private const int MAX_TEXT = 10000;
		// Of a value in a list: 10,000 fields with a long text each would still be 100 MB.
		private const int MAX_LISTED_TEXT = 1000;
		private const int MAX_FIELDS = 10000;

		private static readonly Regex s_Name = new Regex(@"\A[A-Za-z_][A-Za-z0-9_]*\z");

		/// <summary>
		/// A value as the client shows it. A string that is cut off has no quote at the end: the client offers this
		/// text when the user edits the value, and it must not be taken for the whole string.
		/// </summary>
		internal static string Format(DynValue v, Script script, int most = MAX_TEXT)
		{
			// Cut first: ToDebugPrintString copies the whole string to put it in quotes.
			if (v.Type == DataType.String && v.String != null && v.String.Length + 2 > most)
				return "\"" + v.String.Substring(0, most - 1) + Rest(v.String.Length + 2);

			if (v.Type == DataType.Tuple)
			{
				string values = string.Join("\t", v.Tuple.Take(100).Select(i => Shorten((i ?? DynValue.Void).ToPrintString(script))).ToArray());
				return v.Tuple.Length > 100 ? values + "\t..." : values;
			}

			return Shorten(v.ToDebugPrintString(script), most);
		}

		/// <summary>
		/// The type of a value for the client: of a number in a Lua 5.5 script its subtype, as math.type gives it.
		/// </summary>
		internal static string TypeOf(DynValue v, Script script)
		{
			if (v.Type == DataType.Number && script.Options.LanguageVersion == LuaVersion.Lua55)
				return v.IsInteger ? "integer" : "float";

			return v.Type.ToLuaDebuggerString();
		}

		private static string Shorten(string text, int most = MAX_TEXT)
		{
			return text.Length <= most ? text : text.Substring(0, most) + Rest(text.Length);
		}

		private static string Rest(int length)
		{
			return "... (" + length.ToString(CultureInfo.InvariantCulture) + " characters)";
		}

		/// <param name="reference">Gives the variablesReference of a value, 0 when it has nothing to show.</param>
		internal static void InspectVariable(DynValue v, Script script, List<Variable> variables, Func<DynValue, int> reference)
		{
			if (v.Type != DataType.Table && v.Type != DataType.Tuple)
			{
				variables.Add(new Variable("(value)", Shorten(v.ToPrintString(script)), TypeOf(v, script)));
				variables.Add(new Variable("(val #id)", v.ReferenceID.ToString(), null));
			}

			switch (v.Type)
			{
				case DataType.Tuple:
					for (int i = 0; i < v.Tuple.Length && !IsFull(variables); i++)
					{
						DynValue value = v.Tuple[i] ?? DynValue.Void;
						variables.Add(new Variable("[" + (i + 1) + "]", Format(value, script, MAX_LISTED_TEXT), TypeOf(value, script), reference(value)));
					}
					break;
				case DataType.Function:
					variables.Add(new Variable("(address)", v.Function.EntryPointByteCodeLocation.ToString("X8"), null));
					variables.Add(new Variable("(upvalues)", v.Function.GetUpvaluesCount().ToString(), null));
					variables.Add(new Variable("(upvalues type)", v.Function.GetUpvaluesType().ToString(), null));
					break;
				case DataType.Table:
					InspectTable(v.Table, script, variables, reference);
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

		private static void InspectTable(Table table, Script script, List<Variable> variables, Func<DynValue, int> reference)
		{
			if (table.MetaTable != null)
			{
				variables.Add(new Variable("(metatable)", "CLR Table", "Table", reference(DynValue.NewTable(table.MetaTable))));
			}

			foreach (TablePair p in table.Pairs)
			{
				if (IsFull(variables))
					break;

				variables.Add(new Variable(GetFieldName(p.Key, script), Format(p.Value, script, MAX_LISTED_TEXT), TypeOf(p.Value, script), reference(p.Value)));
			}
		}

		private static bool IsFull(List<Variable> variables)
		{
			if (variables.Count < MAX_FIELDS)
				return false;

			variables.Add(new Variable("...", "only the first " + MAX_FIELDS.ToString(CultureInfo.InvariantCulture) + " are shown", null));
			return true;
		}

		// A key as Lua code writes it: x, ["not a name"], [1], [true].
		private static string GetFieldName(DynValue key, Script script)
		{
			return key.Type == DataType.String && s_Name.IsMatch(key.String) ? key.String : "[" + Format(key, script, MAX_LISTED_TEXT) + "]";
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
		internal static void SetField(DynValue owner, Script script, string name, DynValue value)
		{
			if (owner.Type == DataType.Table)
			{
				foreach (TablePair p in owner.Table.Pairs)
				{
					if (GetFieldName(p.Key, script) == name)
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
