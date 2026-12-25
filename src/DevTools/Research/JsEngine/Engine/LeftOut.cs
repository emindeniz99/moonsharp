namespace JsEngine
{
	// Parts of the engine that a Unity game can leave out with a tick, which is a scripting define symbol: JSENGINE_NO_PROXY and so on. #if stands around the whole file of a part, and its
	// #else has the few members that the rest calls, as they are when no script uses the part. So the rest of the engine has no #if for it. .NET has all parts.
	// In Unity: Editor/JsModules.cs. What each saves: ../Unity/Size/README.md.
	static class LeftOut
	{
		// The names of the ticks on that page.
		public const string Proxy = "Proxy", Eval = "eval and with", Decorators = "Decorators", WeakRef = "WeakRef and using", TypedArrays = "Typed arrays", BigIntegers = "Big integers",
			RegExp = "Regular expressions", UnicodePatterns = "\\p{..} in regular expressions", TypeScript = "TypeScript", Jsx = "JSX";

		// For an error about a name that a script knows from other engines: the tick, or null.
		static string PartOf(string name)
		{
			switch (name)
			{
#if JSENGINE_NO_PROXY
				case "Proxy": return Proxy;
#endif
#if JSENGINE_NO_WEAKREF && !JSENGINE_WEB
				case "WeakRef": case "FinalizationRegistry": case "DisposableStack": case "AsyncDisposableStack": case "SuppressedError": return WeakRef;
#endif
#if JSENGINE_NO_TYPED_ARRAYS && !JSENGINE_ATOMICS && !JSENGINE_WEB
				case "ArrayBuffer": case "DataView": case "Int8Array": case "Uint8Array": case "Uint8ClampedArray": case "Int16Array": case "Uint16Array": case "Int32Array": case "Uint32Array":
				case "Float16Array": case "Float32Array": case "Float64Array": case "BigInt64Array": case "BigUint64Array": return TypedArrays;
#endif
#if JSENGINE_NO_BIG_INTEGERS && !JSENGINE_TEMPORAL
				case "BigInt": return BigIntegers;
#endif
#if JSENGINE_NO_REGEXP
				case "RegExp": return RegExp;
#endif
				default: return null;
			}
		}

		public static string NotDefined(string name)
		{
			string tick = PartOf(name);
			return name + " is not defined" + (tick != null ? ": " + Why("it", tick) : "");
		}

		// In what nobody calls without the part. A stub that does nothing would hide a fault: one wrote no variable.
		public static System.Exception Never() { return new System.InvalidOperationException("a part that is left out"); }

		// In what only a file with compiled code can call, from an engine that has the part.
		public static System.Exception InFile(string what, string tick) { return new DamagedException(Why(what, tick)); }

		// "using is not in this game: ..", for a mistake in the syntax or a call.
		public static string Why(string what, string tick) { return what + " is not in this game: Project Settings > JavaScript Engine, tick \"" + tick + "\""; }
	}
}
