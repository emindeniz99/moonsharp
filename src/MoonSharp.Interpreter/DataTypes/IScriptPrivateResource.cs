
namespace MoonSharp.Interpreter
{
	/// <summary>
	/// Common interface for all resources which are uniquely bound to a script.
	/// </summary>
	public interface IScriptPrivateResource
	{
		/// <summary>
		/// Gets the script owning this resource.
		/// </summary>
		/// <value>
		/// The script owning this resource.
		/// </value>
		Script OwnerScript { get; }
	}

	internal static class ScriptPrivateResource_Extension
	{
		public static void CheckScriptOwnership(this IScriptPrivateResource containingResource,  DynValue[] values)
		{
			foreach (DynValue v in values)
				CheckScriptOwnership(containingResource, v);
		}


		public static void CheckScriptOwnership(this IScriptPrivateResource containingResource, DynValue value)
		{
			// Only these belong to a script. The type is asked first: "as" of an interface is a search.
			if (value != null && IsPrivate(value.Type))
			{
				var otherResource = value.GetAsPrivateResource();

				if (otherResource != null)
				{
					CheckScriptOwnership(containingResource, otherResource);
				}
			}
		}

		internal static bool IsPrivate(DataType type)
		{
			return type == DataType.Table || type == DataType.Function || type == DataType.Thread;
		}

		public static void CheckScriptOwnership(this IScriptPrivateResource resource, Script script)
		{
			if (resource.OwnerScript != null && resource.OwnerScript != script && script != null)
			{
				throw new ScriptRuntimeException("Attempt to access a resource owned by a script, from another script");
			}
		}

		public static void CheckScriptOwnership(this IScriptPrivateResource containingResource, IScriptPrivateResource itemResource)
		{
			if (itemResource != null)
			{
				if (containingResource.OwnerScript != null && containingResource.OwnerScript != itemResource.OwnerScript && itemResource.OwnerScript != null)
				{
					throw new ScriptRuntimeException(itemResource is Closure ? "attempt to use a function owned by another script"
						: "Attempt to perform operations with resources owned by different scripts.");
				}
				else if (containingResource.OwnerScript == null && itemResource.OwnerScript != null)
				{
					throw new ScriptRuntimeException("Attempt to perform operations with a script private resource on a shared resource.");
				}
				else if (itemResource.OwnerScript == null && itemResource is Table)
				{
					if (containingResource.OwnerScript != null)
						((Table)itemResource).EnterScript(containingResource.OwnerScript);
					else if (containingResource is Table)
						((Table)containingResource).Hold((Table)itemResource);
				}
			}
		}
	}

}
