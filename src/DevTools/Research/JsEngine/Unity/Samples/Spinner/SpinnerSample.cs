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
			Cube("Cube").AddComponent<JsBehaviour>().Script = Resources.Load<JsFile>("Spinner");
		}

		// A cube of its own, since one of Unity needs a collider and a shader that a player may not have.
		static GameObject Cube(string name)
		{
			var cube = new GameObject(name);
			var mesh = new Mesh();
			mesh.vertices = new[]
			{
				new Vector3(-0.5f, -0.5f, -0.5f), new Vector3(0.5f, -0.5f, -0.5f), new Vector3(0.5f, 0.5f, -0.5f), new Vector3(-0.5f, 0.5f, -0.5f),
				new Vector3(-0.5f, -0.5f, 0.5f), new Vector3(0.5f, -0.5f, 0.5f), new Vector3(0.5f, 0.5f, 0.5f), new Vector3(-0.5f, 0.5f, 0.5f)
			};
			mesh.triangles = new[] { 0, 2, 1, 0, 3, 2, 5, 7, 4, 5, 6, 7, 4, 3, 0, 4, 7, 3, 1, 6, 5, 1, 2, 6, 3, 6, 2, 3, 7, 6, 4, 1, 5, 4, 0, 1 };
			mesh.RecalculateBounds();
			cube.AddComponent<MeshFilter>().mesh = mesh;
			cube.AddComponent<MeshRenderer>().material = new Material(Resources.Load<Shader>("SpinnerCube"));
			return cube;
		}
	}
}
