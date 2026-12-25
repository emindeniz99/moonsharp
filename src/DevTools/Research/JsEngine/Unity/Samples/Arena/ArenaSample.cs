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
				GameObject cube = Cube("Enemy " + (k + 1));
				cube.transform.position = new Vector3(4 * k - 4, 0, 5);
				cube.AddComponent<Enemy>();
				cube.AddComponent<JsBehaviour>().Script = Resources.Load<JsFile>("Brain");
			}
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
			cube.AddComponent<MeshRenderer>().material = new Material(Resources.Load<Shader>("ArenaCube"));
			return cube;
		}
	}
}
