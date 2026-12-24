using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace MoonSharp.Interpreter.Serialization.Json
{
	/// <summary>
	/// UserData representing an empty array in a table converted from Json. A Lua table cannot say whether it is an empty
	/// array or an empty object; this one is written as [].
	/// </summary>
	public sealed class JsonEmptyArray
	{
		/// <summary>
		/// For scripts, which can call it on the value.
		/// </summary>
		public static bool isEmptyArray() { return true; }

		/// <summary>
		/// Whether a value is the empty array.
		/// </summary>
		[MoonSharpHidden]
		public static bool IsJsonEmptyArray(DynValue v)
		{
			return v.Type == DataType.UserData &&
				v.UserData.Descriptor != null &&
				v.UserData.Descriptor.Type == typeof(JsonEmptyArray);
		}

		/// <summary>
		/// The value for a table that is written as [].
		/// </summary>
		[MoonSharpHidden]
		public static DynValue Create()
		{
			return UserData.CreateStatic<JsonEmptyArray>();
		}
	}
}
