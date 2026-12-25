using System;
using UnityEngine;

namespace JsEngine
{
	/// <summary>A .js or .ts file of the project, as an asset. It holds the text of the files that it imports too, so a player needs nothing else.</summary>
	public sealed class JsFile : ScriptableObject
	{
		// A file by its path in the project, such as Assets/Scripts/enemy.ts.
		[Serializable]
		internal sealed class Module
		{
			public string Path = "", Code = "";
		}

		[SerializeField] internal Module[] m_Modules = new Module[0]; // the first one is the file itself
		[SerializeField] internal string[] m_Mistakes = new string[0]; // for the Console of the editor

		/// <summary>The path in the project, such as Assets/Scripts/enemy.ts. Errors show it.</summary>
		public string Path { get { return m_Modules.Length == 0 ? "" : m_Modules[0].Path; } }

		/// <summary>The text of the file.</summary>
		public string Code { get { return m_Modules.Length == 0 ? "" : m_Modules[0].Code; } }
	}
}
