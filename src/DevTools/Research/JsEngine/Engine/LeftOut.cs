namespace JsEngine
{
	// Parts of the engine that a Unity game can leave out with a tick, which is a scripting define symbol: JSENGINE_NO_PROXY and so on. #if stands around the whole file of a part, and its
	// #else has the few members that the rest calls, as they are when no script uses the part. So the rest of the engine has no #if for it. .NET has all parts.
	// In Unity: Editor/JsModules.cs. What each saves: ../Unity/Size/README.md.
	static class LeftOut
	{
		const string Where = " is not in this game: Project Settings > JavaScript Engine";

		// For an error about a name that a script knows from other engines: the name of the part, or null.
		static string PartOf(string name)
		{
			switch (name)
			{
#if JSENGINE_NO_PROXY
				case "Proxy": return name;
#endif
#if JSENGINE_NO_WEAKREF
				case "WeakRef": case "FinalizationRegistry": case "DisposableStack": case "AsyncDisposableStack": case "SuppressedError": return name;
#endif
#if JSENGINE_NO_TYPED_ARRAYS
				case "ArrayBuffer": case "DataView": case "Int8Array": case "Uint8Array": case "Uint8ClampedArray": case "Int16Array": case "Uint16Array": case "Int32Array": case "Uint32Array":
				case "Float16Array": case "Float32Array": case "Float64Array": case "BigInt64Array": case "BigUint64Array": return name;
#endif
#if JSENGINE_NO_BIG_INTEGERS
				case "BigInt": return name;
#endif
#if JSENGINE_NO_REGEXP
				case "RegExp": return name;
#endif
				default: return null;
			}
		}

		public static string NotDefined(string name) { return name + " is not defined" + (PartOf(name) != null ? ": it" + Where : ""); }

		// In what nobody calls without the part, unless a file has code compiled by an engine with it. A stub that does nothing would hide a fault: one wrote no variable.
		public static System.Exception Never() { return new DamagedException(Why("a part of the engine that a script uses")); }

		// For a mistake in the syntax, or a call: "eval is not in this game: ..".
		public static string Why(string what) { return what + Where; }
	}
}
