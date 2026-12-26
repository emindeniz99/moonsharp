using System.Runtime.CompilerServices;

// The other two assemblies of the Unity package.
[assembly: InternalsVisibleTo("JsEngine.Unity")]
[assembly: InternalsVisibleTo("JsEngine.Editor")]

#if JSENGINE_CONSOLE
[assembly: InternalsVisibleTo("JsEngine.Unity.Console")]
#endif

// The modules (../Modules/README.md), each with the symbol that Unity compiles it with, so that a game without one has not even its name. Engine.csproj names them for .NET.
#if JSENGINE_TEMPORAL
[assembly: InternalsVisibleTo("JsEngine.Temporal")]
#endif
#if JSENGINE_INTL
[assembly: InternalsVisibleTo("JsEngine.Intl")]
#endif
#if JSENGINE_SOURCEMAPS
[assembly: InternalsVisibleTo("JsEngine.SourceMaps")]
#endif
#if JSENGINE_ATOMICS
[assembly: InternalsVisibleTo("JsEngine.Atomics")]
#endif
#if JSENGINE_DETERMINISTICMATH
[assembly: InternalsVisibleTo("JsEngine.DeterministicMath")]
#endif
#if JSENGINE_WEB
[assembly: InternalsVisibleTo("JsEngine.Web")]
#endif
#if JSENGINE_PACKAGE
[assembly: InternalsVisibleTo("JsEngine.Package")]
#endif
#if JSENGINE_JSX
[assembly: InternalsVisibleTo("JsEngine.Jsx")]
#endif
#if JSENGINE_PACKAGES
[assembly: InternalsVisibleTo("JsEngine.Packages")]
#endif
