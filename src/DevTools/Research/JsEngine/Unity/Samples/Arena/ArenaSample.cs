using JsEngine.Generated;
using UnityEngine;

namespace JsEngine.Samples
{
	/// <summary>Add this to an empty object and press Play: three cubes walk to the middle, and the script Resources/Brain.ts takes health from who arrives.</summary>
	public class ArenaSample : MonoBehaviour
	{
		// Gives the classes with [JsExport] to the scripts. A game needs this once.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
		static void AddExports() { JsGame.Add(JsExports.AddTo); }

		void Start()
		{
			for (int k = 0; k < 3; k++)
			{
				GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
				cube.name = "Enemy " + (k + 1);
				cube.transform.position = new Vector3(4 * k - 4, 0, 5);
				cube.AddComponent<Enemy>();
				cube.AddComponent<JsBehaviour>().Script = Resources.Load<JsFile>("Brain");
			}
		}
	}
}
