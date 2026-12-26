using UnityEditor;
using UnityEngine;

namespace JsEngine.Editor
{
	/// <summary>The tick, for everybody who has the project.</summary>
	[FilePath("ProjectSettings/JsEngineTypeCheck.asset", FilePathAttribute.Location.ProjectFolder)]
	sealed class TypeCheckSettings : ScriptableSingleton<TypeCheckSettings>
	{
		[SerializeField] bool isOn;

		public static bool IsOn
		{
			get { return instance.isOn; }
			set
			{
				instance.isOn = value;
				instance.Save(true);
			}
		}
	}
}
