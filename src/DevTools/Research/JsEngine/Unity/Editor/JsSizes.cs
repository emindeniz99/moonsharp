// Written by Unity/Size/ticks.sh of the repository. Do not edit.
namespace JsEngine.Editor
{
	static class JsSizes
	{
		// What a game downloads more with a part, in KB of 1,000 bytes: with the stripping level High, and with another one.
		public static int Of(string symbol, bool isHigh)
		{
			switch (symbol)
			{
				case "JSENGINE_NO_PROXY": return isHigh ? 12 : 12;
				case "JSENGINE_NO_TYPED_ARRAYS": return isHigh ? 48 : 49;
				case "JSENGINE_NO_CONSOLE_TEXT": return isHigh ? 24 : 23;
				case "JSENGINE_NO_WEAKREF": return isHigh ? 13 : 12;
				case "JSENGINE_NO_BIG_INTEGERS": return isHigh ? 19 : 17;
				case "JSENGINE_NO_DECORATORS": return isHigh ? 9 : 11;
				case "JSENGINE_NO_EVAL": return isHigh ? 8 : 8;
				case "JSENGINE_NO_REGEXP": return isHigh ? 98 : 101;
				case "JSENGINE_NO_UNICODE_PATTERNS": return isHigh ? 27 : 35;
				case "JSENGINE_NO_TYPESCRIPT": return isHigh ? 26 : 21;
				case "SMALL": return isHigh ? 130 : 135;
				case "JSENGINE_TEMPORAL": return isHigh ? 104 : 106;
				case "JSENGINE_INTL": return isHigh ? 199 : 213;
				case "JSENGINE_SOURCEMAPS": return isHigh ? 18 : 14;
				case "JSENGINE_DEBUGGER": return isHigh ? 158 : 156;
				case "JSENGINE_HEAP": return isHigh ? 0 : 30;
				case "JSENGINE_JSX": return isHigh ? 16 : 17;
				case "JSENGINE_PACKAGES": return isHigh ? 29 : 28;
				case "JSENGINE_PACKAGE": return isHigh ? 10 : 52;
				case "JSENGINE_WEB": return isHigh ? 29 : 67;
				case "JSENGINE_ATOMICS": return isHigh ? 11 : 12;
				case "JSENGINE_DETERMINISTICMATH": return isHigh ? 14 : 17;
				default: return 0;
			}
		}
	}
}
