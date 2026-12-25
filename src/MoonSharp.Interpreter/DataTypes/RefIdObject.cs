
namespace MoonSharp.Interpreter
{
	/// <summary>
	/// A base class for many MoonSharp objects, with a number that tells one from another: what tostring shows of a table.
	/// The number is given when somebody asks for the first time. An object of a script takes the next one of that script, so
	/// that two equal runs print the same; objects of two scripts can have the same number.
	/// </summary>
	public class RefIdObject
	{
		private static int s_LastNumber;

		// 0 until somebody asks, so that a new object does nothing for it.
		private int m_RefID;

		// The script that counted (Script.Number), 0 for s_LastNumber, -1 for an object that only one script can have. Not a field
		// here: a table would be 8 bytes larger.
		internal virtual int CountedBy { get { return -1; } set { } }

		/// <summary>
		/// Gets the number of the object. It is unique among the objects of a script, and among those that belong to none, if one
		/// thread at a time asks.
		/// </summary>
		public int ReferenceID { get { return m_RefID != 0 ? m_RefID : NumberIn(null); } }

		/// <summary>
		/// The number that a script shows. <paramref name="script"/> is for an object that knows no script, such as a userdata.
		/// </summary>
		internal int NumberIn(Script script)
		{
			IScriptPrivateResource resource = this as IScriptPrivateResource;

			if (resource != null && resource.OwnerScript != null)
				script = resource.OwnerScript;

			if (m_RefID == 0)
			{
				m_RefID = script != null ? ++script.LastObjectNumber : ++s_LastNumber;
				CountedBy = script != null ? script.Number : 0;
			}
			else if (script != null && CountedBy >= 0 && CountedBy != script.Number)
			{
				// A method of a userdata, for example, is one object for all scripts.
				return script.NumberOfShared(this);
			}

			return m_RefID;
		}

		/// <summary>
		/// Formats a string with a type name and a ref-id
		/// </summary>
		/// <param name="typeString">The type name.</param>
		/// <returns></returns>
		public string FormatTypeString(string typeString)
		{
			return FormatTypeString(typeString, null);
		}

		internal string FormatTypeString(string typeString, Script script)
		{
			return string.Format("{0}: 0x{1:x8}", typeString, NumberIn(script));
		}
	}
}
