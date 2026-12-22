using System.Runtime.CompilerServices;

namespace MoonSharp.Interpreter
{
	/// <summary>
	/// PROTOTYPE. How a <see cref="Script"/> reuses userdata, see <see cref="ScriptOptions.UserDataCache"/>.
	/// </summary>
	public enum UserDataCacheMode
	{
		/// <summary>A new userdata per conversion.</summary>
		None,
		/// <summary>One userdata per live object, in a weak table: the cache does not keep the object alive.</summary>
		WeakTable,
		/// <summary>
		/// The userdata of the last 256 or fewer objects, in a direct-mapped array: it keeps those objects
		/// alive, and an object pushed out by another gets a new userdata next time.
		/// </summary>
		Recent
	}
}

namespace MoonSharp.Interpreter.Interop.Converters
{
	/// <summary>
	/// The userdata one script has for C# objects, by reference (an overridden Equals plays no part). An entry
	/// whose descriptor is no longer the one of the object's type is replaced.
	/// </summary>
	internal sealed class UserDataCache
	{
		const int RECENT_BITS = 8;

		ConditionalWeakTable<object, UserData> m_Weak;
		UserData[] m_Recent;

		internal UserData Get(object o, IUserDataDescriptor descriptor, UserDataCacheMode mode)
		{
			return mode == UserDataCacheMode.WeakTable ? GetWeak(o, descriptor) : GetRecent(o, descriptor);
		}

		UserData GetWeak(object o, IUserDataDescriptor descriptor)
		{
			ConditionalWeakTable<object, UserData> weak = m_Weak;
			UserData ud;

			if (weak != null && weak.TryGetValue(o, out ud) && ud.Descriptor == descriptor)
				return ud;

			// Two threads converting one object must get one userdata, and Add throws on a key it has.
			lock (this)
			{
				if (m_Weak == null)
					m_Weak = new ConditionalWeakTable<object, UserData>();

				if (m_Weak.TryGetValue(o, out ud))
				{
					if (ud.Descriptor == descriptor)
						return ud;

					m_Weak.Remove(o);
				}

				ud = UserData.New(o, descriptor);
				m_Weak.Add(o, ud);
				return ud;
			}
		}

		// Threads that race here lose an entry at worst: a slot is one reference to an object that never
		// changes its Object or Descriptor.
		UserData GetRecent(object o, IUserDataDescriptor descriptor)
		{
			UserData[] recent = m_Recent ?? (m_Recent = new UserData[1 << RECENT_BITS]);
			// Fibonacci hashing: the low bits of an address-based hash repeat.
			int slot = (int)(((uint)RuntimeHelpers.GetHashCode(o) * 2654435769u) >> (32 - RECENT_BITS));
			UserData ud = recent[slot];

			if (ud == null || ud.Object != o || ud.Descriptor != descriptor)
				recent[slot] = ud = UserData.New(o, descriptor);

			return ud;
		}
	}
}
