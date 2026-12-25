using UnityEditor;

namespace JsEngine.Editor
{
	static class JsMenu
	{
		[MenuItem("Assets/Create/TypeScript File", false, 80)]
		static void NewTypeScript()
		{
			ProjectWindowUtil.CreateAssetWithContent("NewScript.ts", "export default class NewScript {\n    constructor(private self: JsBehaviour) { }\n\n    update(seconds: number): void {\n        this.self.transform.rotate(0, 90 * seconds, 0);\n    }\n}\n");
		}

		[MenuItem("Assets/Create/JavaScript File", false, 80)]
		static void NewJavaScript()
		{
			ProjectWindowUtil.CreateAssetWithContent("NewScript.js", "export default class NewScript {\n    constructor(self) {\n        this.self = self;\n    }\n\n    update(seconds) {\n        this.self.transform.rotate(0, 90 * seconds, 0);\n    }\n}\n");
		}
	}
}
