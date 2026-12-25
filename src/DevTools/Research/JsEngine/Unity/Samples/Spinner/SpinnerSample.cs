using UnityEngine;

namespace JsEngine.Samples
{
	/// <summary>
	/// Add this to an empty object and press Play: a cube turns. Then change the 90 in Resources/Spinner.js and save it, while the game runs.
	/// It makes by code what you do by hand in a game: add a JavaScript component to the cube and drag Spinner.js to its Script.
	/// </summary>
	public class SpinnerSample : MonoBehaviour
	{
		void Start()
		{
			GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
			cube.name = "Cube";
			cube.AddComponent<JsBehaviour>().Script = Resources.Load<JsFile>("Spinner");
		}
	}
}
