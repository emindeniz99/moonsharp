using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using MoonSharp.Interpreter.Compatibility;
using MoonSharp.Interpreter.Interop.BasicDescriptors;
using MoonSharp.Interpreter.Interop.StandardDescriptors;

namespace MoonSharp.Interpreter.Interop
{
	/// <summary>
	/// Class providing easier marshalling of CLR events. Handling is limited to a narrow range of handler signatures, which,
	/// however, covers in practice most of all available events.
	/// </summary>
	public class EventMemberDescriptor : IMemberDescriptor
	{
		/// <summary>
		/// The maximum number of arguments supported in an event handler delegate
		/// </summary>
		public const int MAX_ARGS_IN_DELEGATE = 16;


		object m_Lock = new object();

		// The script handlers of one sender. The delegate on the sender's event holds this, so it lives as
		// long as that delegate, and nothing else needs to keep it.
		private sealed class Subscription
		{
			public readonly object Sender;
			public readonly List<Closure> Closures = new List<Closure>();
			public Delegate Handler;

			public Subscription(object sender)
			{
				Sender = sender;
			}
		}

		// Finds the subscription of a sender for add and remove. The keys are weak references to the
		// subscriptions, so a sender with handlers (and the scripts they belong to) can still be collected.
		// Not a ConditionalWeakTable: Mono's grows with every key it ever had, and each collection reads all of it.
		Dictionary<object, WeakReference> m_Subscriptions = new Dictionary<object, WeakReference>(SenderComparer.Instance);
		int m_SweepAt = 32;

		private sealed class SubscriptionReference : WeakReference
		{
			public readonly int SenderHash;

			public SubscriptionReference(Subscription subscription) : base(subscription)
			{
				SenderHash = RuntimeHelpers.GetHashCode(subscription.Sender);
			}
		}

		/// <summary>Compares senders by reference; a key is a sender to look for or a SubscriptionReference.</summary>
		private sealed class SenderComparer : IEqualityComparer<object>
		{
			public static readonly SenderComparer Instance = new SenderComparer();

			static object SenderOf(object key)
			{
				SubscriptionReference reference = key as SubscriptionReference;

				if (reference == null)
					return key;

				Subscription subscription = (Subscription)reference.Target;
				return subscription != null ? subscription.Sender : reference;
			}

			bool IEqualityComparer<object>.Equals(object x, object y)
			{
				return ReferenceEquals(SenderOf(x), SenderOf(y));
			}

			int IEqualityComparer<object>.GetHashCode(object key)
			{
				SubscriptionReference reference = key as SubscriptionReference;
				return reference != null ? reference.SenderHash : RuntimeHelpers.GetHashCode(key);
			}
		}

		private Subscription FindSubscription(object sender)
		{
			WeakReference reference;
			return m_Subscriptions.TryGetValue(sender, out reference) ? (Subscription)reference.Target : null;
		}

		private Subscription NewSubscription(object sender)
		{
			// Senders that were collected with their handlers still on them.
			if (m_Subscriptions.Count >= m_SweepAt)
			{
				var alive = new Dictionary<object, WeakReference>(SenderComparer.Instance);

				foreach (WeakReference old in m_Subscriptions.Values)
				{
					if (old.IsAlive)
						alive[old] = old;
				}

				m_Subscriptions = alive;
				m_SweepAt = Math.Max(32, alive.Count * 2);
			}

			var subscription = new Subscription(sender);
			var reference = new SubscriptionReference(subscription);
			m_Subscriptions[reference] = reference;
			return subscription;
		}

		/// <summary>
		/// Tries to create a new StandardUserDataEventDescriptor, returning <c>null</c> in case the method is not
		/// visible to script code.
		/// </summary>
		/// <param name="ei">The EventInfo.</param>
		/// <param name="accessMode">The <see cref="InteropAccessMode" /></param>
		/// <returns>A new StandardUserDataEventDescriptor or null.</returns>
		public static EventMemberDescriptor TryCreateIfVisible(EventInfo ei, InteropAccessMode accessMode)
		{
			if (!CheckEventIsCompatible(ei, false))
				return null;

	        MethodInfo addm = Framework.Do.GetAddMethod(ei);
	        MethodInfo remm = Framework.Do.GetRemoveMethod(ei);

	        if (ei.GetVisibilityFromAttributes() ?? ((remm != null && remm.IsPublic) && (addm != null && addm.IsPublic)))
	            return new EventMemberDescriptor(ei, accessMode);

			return null;
		}


		/// <summary>
		/// Checks if the event is compatible with a standard descriptor
		/// </summary>
		/// <param name="ei">The EventInfo.</param>
		/// <param name="throwException">if set to <c>true</c> an exception with the proper error message is thrown if not compatible.</param>
		/// <returns></returns>
		/// <exception cref="System.ArgumentException">
		/// Thrown if throwException is <c>true</c> and one of this applies:
		/// The event is declared in a value type
		/// or
		/// The event does not have both add and remove methods
		/// or
		/// The event handler type doesn't implement a public Invoke method
		/// or
		/// The event handler has a return type which is not System.Void
		/// or
		/// The event handler has more than MAX_ARGS_IN_DELEGATE parameters
		/// or
		/// The event handler has a value type parameter or a by ref parameter
		/// or
		/// The event handler signature is not a valid method according to <see cref="MethodMemberDescriptor.CheckMethodIsCompatible"/>
		/// </exception>
		public static bool CheckEventIsCompatible(EventInfo ei, bool throwException)
		{
			if (Framework.Do.IsValueType(ei.DeclaringType))
			{
				if (throwException) throw new ArgumentException("Events are not supported on value types");
				return false;
			}

			if ((Framework.Do.GetAddMethod(ei) == null) || (Framework.Do.GetRemoveMethod(ei) == null))
			{
				if (throwException) throw new ArgumentException("Event must have add and remove methods");
				return false;
			}

			MethodInfo invoke = Framework.Do.GetMethod(ei.EventHandlerType, "Invoke");

			if (invoke == null)
			{
				if (throwException) throw new ArgumentException("Event handler type doesn't seem to be a delegate");
				return false;
			}

			if (!MethodMemberDescriptor.CheckMethodIsCompatible(invoke, throwException))
				return false;

			if (invoke.ReturnType != typeof(void))
			{
				if (throwException) throw new ArgumentException("Event handler cannot have a return type");
				return false;
			}

			ParameterInfo[] pars = invoke.GetParameters();

			if (pars.Length > MAX_ARGS_IN_DELEGATE)
			{
				if (throwException) throw new ArgumentException(string.Format("Event handler cannot have more than {0} parameters", MAX_ARGS_IN_DELEGATE));
				return false;
			}

			foreach (ParameterInfo pi in pars)
			{
				if (Framework.Do.IsValueType(pi.ParameterType))
				{
					if (throwException) throw new ArgumentException("Event handler cannot have value type parameters");
					return false;
				}
				else if (pi.ParameterType.IsByRef)
				{
					if (throwException) throw new ArgumentException("Event handler cannot have by-ref type parameters");
					return false;
				}
			}

			return true;
		}


		/// <summary>
		/// Initializes a new instance of the <see cref="EventMemberDescriptor"/> class.
		/// </summary>
		/// <param name="ei">The ei.</param>
		/// <param name="accessMode">The access mode.</param>
		public EventMemberDescriptor(EventInfo ei, InteropAccessMode accessMode = InteropAccessMode.Default)
		{
			CheckEventIsCompatible(ei, true);
			EventInfo = ei;
			m_Add = Framework.Do.GetAddMethod(ei);
			m_Remove = Framework.Do.GetRemoveMethod(ei);
			IsStatic = m_Add.IsStatic;
		}



		/// <summary>
		/// Gets the EventInfo object of the event described by this descriptor
		/// </summary>
		public EventInfo EventInfo { get; private set; }
		/// <summary>
		/// Gets a value indicating whether the event described by this descriptor is static.
		/// </summary>
		public bool IsStatic { get; private set; }

		private MethodInfo m_Add, m_Remove;

		/// <summary>
		/// Gets a dynvalue which is a facade supporting add/remove methods which is callable from scripts
		/// </summary>
		/// <param name="script">The script.</param>
		/// <param name="obj">The object for which the facade should be written.</param>
		/// <returns></returns>
		public DynValue GetValue(Script script, object obj)
		{
			this.CheckAccess(MemberDescriptorAccess.CanRead, obj);

			if (IsStatic)
				obj = this;

			return UserData.Create(new EventFacade(this, obj));
		}


		internal DynValue AddCallback(object o, ScriptExecutionContext context, CallbackArguments args)
		{
			lock (m_Lock)
			{
				Closure closure = args.AsType(0, string.Format("userdata<{0}>.{1}.add", EventInfo.DeclaringType, EventInfo.Name),
					DataType.Function, false).Function;

				Subscription subscription = FindSubscription(o) ?? NewSubscription(o);
				subscription.Closures.Add(closure);

				if (subscription.Handler == null)
				{
					try
					{
						RegisterCallback(o, subscription);
					}
					catch
					{
						m_Subscriptions.Remove(o);
						throw;
					}
				}

				return DynValue.Void;
			}
		}

		internal DynValue RemoveCallback(object o, ScriptExecutionContext context, CallbackArguments args)
		{
			lock (m_Lock)
			{
				Closure closure = args.AsType(0, string.Format("userdata<{0}>.{1}.remove", EventInfo.DeclaringType, EventInfo.Name),
					DataType.Function, false).Function;

				Subscription subscription = FindSubscription(o);

				if (subscription != null)
				{
					subscription.Closures.Remove(closure);

					if (subscription.Closures.Count == 0)
					{
						// In this order: when the event's remove throws, the handler is still attached and a
						// later add uses it.
						m_Remove.InvokeUnwrapped(o, new object[] { subscription.Handler });
						m_Subscriptions.Remove(o);
					}
				}

				return DynValue.Void;
			}
		}

		private void RegisterCallback(object o, Subscription subscription)
		{
			Delegate d = CreateDelegate(subscription);
			Delegate handler = Delegate.CreateDelegate(EventInfo.EventHandlerType, d.Target, d.Method);
			m_Add.InvokeUnwrapped(o, new object[] { handler });
			subscription.Handler = handler;
		}


		private Delegate CreateDelegate(Subscription subscription)
		{
			switch (Framework.Do.GetMethod(EventInfo.EventHandlerType, "Invoke").GetParameters().Length)
			{
				case 0:
					return (EventWrapper00)(() => DispatchEvent(subscription));
				case 1:
					return (EventWrapper01)((o1) => DispatchEvent(subscription, o1));
				case 2:
					return (EventWrapper02)((o1, o2) => DispatchEvent(subscription, o1, o2));
				case 3:
					return (EventWrapper03)((o1, o2, o3) => DispatchEvent(subscription, o1, o2, o3));
				case 4:
					return (EventWrapper04)((o1, o2, o3, o4) => DispatchEvent(subscription, o1, o2, o3, o4));
				case 5:
					return (EventWrapper05)((o1, o2, o3, o4, o5) => DispatchEvent(subscription, o1, o2, o3, o4, o5));
				case 6:
					return (EventWrapper06)((o1, o2, o3, o4, o5, o6) => DispatchEvent(subscription, o1, o2, o3, o4, o5, o6));
				case 7:
					return (EventWrapper07)((o1, o2, o3, o4, o5, o6, o7) => DispatchEvent(subscription, o1, o2, o3, o4, o5, o6, o7));
				case 8:
					return (EventWrapper08)((o1, o2, o3, o4, o5, o6, o7, o8) => DispatchEvent(subscription, o1, o2, o3, o4, o5, o6, o7, o8));
				case 9:
					return (EventWrapper09)((o1, o2, o3, o4, o5, o6, o7, o8, o9) => DispatchEvent(subscription, o1, o2, o3, o4, o5, o6, o7, o8, o9));
				case 10:
					return (EventWrapper10)((o1, o2, o3, o4, o5, o6, o7, o8, o9, o10) => DispatchEvent(subscription, o1, o2, o3, o4, o5, o6, o7, o8, o9, o10));
				case 11:
					return (EventWrapper11)((o1, o2, o3, o4, o5, o6, o7, o8, o9, o10, o11) => DispatchEvent(subscription, o1, o2, o3, o4, o5, o6, o7, o8, o9, o10, o11));
				case 12:
					return (EventWrapper12)((o1, o2, o3, o4, o5, o6, o7, o8, o9, o10, o11, o12) => DispatchEvent(subscription, o1, o2, o3, o4, o5, o6, o7, o8, o9, o10, o11, o12));
				case 13:
					return (EventWrapper13)((o1, o2, o3, o4, o5, o6, o7, o8, o9, o10, o11, o12, o13) => DispatchEvent(subscription, o1, o2, o3, o4, o5, o6, o7, o8, o9, o10, o11, o12, o13));
				case 14:
					return (EventWrapper14)((o1, o2, o3, o4, o5, o6, o7, o8, o9, o10, o11, o12, o13, o14) => DispatchEvent(subscription, o1, o2, o3, o4, o5, o6, o7, o8, o9, o10, o11, o12, o13, o14));
				case 15:
					return (EventWrapper15)((o1, o2, o3, o4, o5, o6, o7, o8, o9, o10, o11, o12, o13, o14, o15) => DispatchEvent(subscription, o1, o2, o3, o4, o5, o6, o7, o8, o9, o10, o11, o12, o13, o14, o15));
				case 16:
					return (EventWrapper16)((o1, o2, o3, o4, o5, o6, o7, o8, o9, o10, o11, o12, o13, o14, o15, o16) => DispatchEvent(subscription, o1, o2, o3, o4, o5, o6, o7, o8, o9, o10, o11, o12, o13, o14, o15, o16));
				default:
					throw new InternalErrorException("too many args in delegate type");
			}
		}

		private void DispatchEvent(Subscription subscription, params object[] args)
		{
			Closure[] closures = null;
			lock (m_Lock)
			{
				closures = subscription.Closures.ToArray();
			}

			foreach (Closure c in closures)
			{
				c.Call(args);
			}
		}

		private delegate void EventWrapper00();
		private delegate void EventWrapper01(object o1);
		private delegate void EventWrapper02(object o1, object o2);
		private delegate void EventWrapper03(object o1, object o2, object o3);
		private delegate void EventWrapper04(object o1, object o2, object o3, object o4);
		private delegate void EventWrapper05(object o1, object o2, object o3, object o4, object o5);
		private delegate void EventWrapper06(object o1, object o2, object o3, object o4, object o5, object o6);
		private delegate void EventWrapper07(object o1, object o2, object o3, object o4, object o5, object o6, object o7);
		private delegate void EventWrapper08(object o1, object o2, object o3, object o4, object o5, object o6, object o7, object o8);
		private delegate void EventWrapper09(object o1, object o2, object o3, object o4, object o5, object o6, object o7, object o8, object o9);
		private delegate void EventWrapper10(object o1, object o2, object o3, object o4, object o5, object o6, object o7, object o8, object o9, object o10);
		private delegate void EventWrapper11(object o1, object o2, object o3, object o4, object o5, object o6, object o7, object o8, object o9, object o10, object o11);
		private delegate void EventWrapper12(object o1, object o2, object o3, object o4, object o5, object o6, object o7, object o8, object o9, object o10, object o11, object o12);
		private delegate void EventWrapper13(object o1, object o2, object o3, object o4, object o5, object o6, object o7, object o8, object o9, object o10, object o11, object o12, object o13);
		private delegate void EventWrapper14(object o1, object o2, object o3, object o4, object o5, object o6, object o7, object o8, object o9, object o10, object o11, object o12, object o13, object o14);
		private delegate void EventWrapper15(object o1, object o2, object o3, object o4, object o5, object o6, object o7, object o8, object o9, object o10, object o11, object o12, object o13, object o14, object o15);
		private delegate void EventWrapper16(object o1, object o2, object o3, object o4, object o5, object o6, object o7, object o8, object o9, object o10, object o11, object o12, object o13, object o14, object o15, object o16);


		/// <summary>
		/// Gets the name of the member
		/// </summary>
		public string Name
		{
			get { return this.EventInfo.Name; }
		}

		/// <summary>
		/// Gets the types of access supported by this member
		/// </summary>
		public MemberDescriptorAccess MemberAccess
		{
			get { return MemberDescriptorAccess.CanRead; }
		}

		/// <summary>
		/// Sets the value.
		/// </summary>
		/// <param name="script">The script.</param>
		/// <param name="obj">The object.</param>
		/// <param name="v">The v.</param>
		public void SetValue(Script script, object obj, DynValue v)
		{
			this.CheckAccess(MemberDescriptorAccess.CanWrite, obj);
		}

	}
}


