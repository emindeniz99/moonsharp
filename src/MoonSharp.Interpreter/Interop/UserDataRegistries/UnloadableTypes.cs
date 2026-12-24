using System;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace MoonSharp.Interpreter.Interop.UserDataRegistries
{
	/// <summary>
	/// Lets go of types whose code is unloaded. On .NET Core an assembly can be loaded into a collectible
	/// AssemblyLoadContext; Unity 7 reloads changed code that way while this library stays loaded. A type
	/// that a static registry here still names would keep the whole context in memory. So every place that
	/// keeps a type in a static field calls <see cref="Watch"/>, and when the context of such a type starts
	/// to unload, the registries drop what they hold of it.
	/// The API is read by name: netstandard2.0 does not have it. Where it does not exist (.NET Framework,
	/// Mono, IL2CPP), or where no assembly is collectible (NativeAOT), this class does nothing.
	/// </summary>
	internal static class UnloadableTypes
	{
		static readonly PropertyInfo s_IsCollectible = typeof(Assembly).GetProperty("IsCollectible");
		static readonly MethodInfo s_GetLoadContext = s_IsCollectible == null ? null
			: Type.GetType("System.Runtime.Loader.AssemblyLoadContext")?.GetMethod("GetLoadContext", new Type[] { typeof(Assembly) });

		// The assemblies already looked at. Weak keys: this table must not keep them either.
		static readonly ConditionalWeakTable<Assembly, object> s_Seen = new ConditionalWeakTable<Assembly, object>();

		/// <summary>
		/// Call before a static field keeps <paramref name="type"/>, or anything made from it.
		/// </summary>
		internal static void Watch(Type type)
		{
			if (s_GetLoadContext == null || type == null)
				return;

			if (type.HasElementType)
				Watch(type.GetElementType());

			// List<Player> is defined in the core library; the game's type is its argument.
			if (type.IsGenericType && !type.IsGenericTypeDefinition)
			{
				foreach (Type argument in type.GetGenericArguments())
					Watch(argument);
			}

			Assembly assembly = type.Assembly;
			object seen;

			lock (s_Seen)
			{
				if (s_Seen.TryGetValue(assembly, out seen))
					return;

				s_Seen.Add(assembly, s_Seen);
			}

			if (!IsCollectible(assembly))
				return;

			object context = s_GetLoadContext.Invoke(null, new object[] { assembly });
			EventInfo unloading = context.GetType().GetEvent("Unloading");

			// Action<AssemblyLoadContext> from a method that takes an object.
			unloading.AddEventHandler(context, Delegate.CreateDelegate(unloading.EventHandlerType,
				typeof(UnloadableTypes).GetMethod("ForgetContext", BindingFlags.NonPublic | BindingFlags.Static)));
		}

		internal static bool IsCollectible(Assembly assembly)
		{
			return s_GetLoadContext != null && (bool)s_IsCollectible.GetValue(assembly, null);
		}

		static void ForgetContext(object context)
		{
			Func<Type, bool> unloading = null;

			unloading = type =>
			{
				if (type == null)
					return false;

				if (type.HasElementType)
					return unloading(type.GetElementType());

				if (type.IsGenericType && !type.IsGenericTypeDefinition && Array.Exists(type.GetGenericArguments(), a => unloading(a)))
					return true;

				return ReferenceEquals(s_GetLoadContext.Invoke(null, new object[] { type.Assembly }), context);
			};

			if (unloading(typeof(CoreLib.IO.FileUserData)))
				CoreLib.IO.FileUserData.CloseAll();

			TypeDescriptorRegistry.Forget(unloading);
			ExtensionMethodsRegistry.Forget(unloading);
			ClosureDelegates.Forget(unloading);
			UserData.ForgetReferenceEquality(unloading);
			ModuleRegister.Forget(unloading);
			EngineMembers.Forget();
			Script.GlobalOptions.CustomConverters.Forget(unloading);
		}

		/// <summary>Removes the entries of a dictionary whose key is a type that is unloading.</summary>
		internal static void Forget<TValue>(System.Collections.Generic.Dictionary<Type, TValue> types, Func<Type, bool> unloading)
		{
			var gone = new System.Collections.Generic.List<Type>();

			foreach (Type type in types.Keys)
			{
				if (unloading(type))
					gone.Add(type);
			}

			foreach (Type type in gone)
				types.Remove(type);
		}
	}
}
