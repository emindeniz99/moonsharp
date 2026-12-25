using UnityEditor;

namespace JsEngine.Editor
{
	static class JsMenu
	{
		[MenuItem("Assets/Create/TypeScript File", false, 80)]
		static void NewTypeScript()
		{
			ProjectWindowUtil.CreateAssetWithContent("NewScript.ts", "export default class NewScript extends JsBehaviour {\n    update(seconds: number): void {\n        this.transform.rotate(0, 90 * seconds, 0);\n    }\n}\n");
		}

		[MenuItem("Assets/Create/JavaScript File", false, 80)]
		static void NewJavaScript()
		{
			ProjectWindowUtil.CreateAssetWithContent("NewScript.js", "export default class NewScript extends JsBehaviour {\n    update(seconds) {\n        this.transform.rotate(0, 90 * seconds, 0);\n    }\n}\n");
		}
	}
}
