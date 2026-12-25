using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;
using MoonSharp.Interpreter.Interop.BasicDescriptors;
using MoonSharp.Interpreter.Interop.StandardDescriptors.HardwiredDescriptors;

namespace MoonSharp.LuaCats
{
	/// <summary>
	/// Lists what a script can reach, one sorted line each: the functions and objects in its globals, and every member of
	/// every registered type. A game keeps the text in version control; a new line in it is a review.
	/// </summary>
	public static class ReachReport
	{
		const string Header = @"# What a script can reach. Written by MoonSharp.LuaCats; do not edit. A new line is something new that a script can call.
# [type]    takes or gives a System.Type or a class of System.Reflection: with it a script can reach any class
# [name]    seems to take the name of a C# member or class as text, by its own name or that of its parameter
# [engine]  comes from a class of Unity or Godot
# [static]  belongs to the class and not to an object
# [object]  gives an object of any registered type
# Left out: Equals, GetHashCode, GetType (which gives a script the static members of a registered type only) and ToString.
";

		// Methods that find a C# member or class by a text, whatever their parameters are called.
		static readonly HashSet<string> s_ByName = new HashSet<string>
		{
			"SendMessage", "SendMessageUpwards", "BroadcastMessage", "Invoke", "InvokeRepeating", "StartCoroutine", "InvokeMember",
			"CreateInstance", "GetComponent", "AddComponent", "Call", "Callv", "CallDeferred", "EmitSignal", "Rpc",
		};

		static readonly Regex s_NameParameter = new Regex("(method|member|function|class|type|assembly|event|property|field|signal)(_?name)?$", RegexOptions.IgnoreCase);

		/// <summary>The report for a script made by the setup code of the game, as text with '\n' line ends.</summary>
		public static string Create(Script script)
		{
			if (script == null)
				throw new ArgumentNullException("script");

			var lines = new HashSet<string>();
			Globals(script, lines);

			var emitter = new Emitter(script);

			foreach (Type t in UserData.GetRegisteredTypes())
			{
				IUserDataDescriptor d = t.IsGenericTypeDefinition || t.Assembly == typeof(Script).Assembly ? null : UserData.GetDescriptorForType(t, false);

				if (d != null)
					Members(emitter, d, lines);
			}

			// Any type will do: this one is certainly not in a list of the game.
			if (UserData.RegistrationPolicy.AllowTypeAutoRegistration(typeof(Emitter)))
				lines.Add("! The registration policy registers a type when a script meets one: a script reaches more than this list has.");

			return Header + "\n" + string.Join("\n", lines.OrderBy(l => l, StringComparer.Ordinal).ToArray()) + "\n";
		}

		// ---- globals ----------------------------------------------------------------------------------------

		// The nearest path to each table, so that _G and package.loaded do not repeat what is a global already.
		static void Globals(Script script, HashSet<string> lines)
		{
			var seen = new HashSet<Table>();
			var tables = new Queue<KeyValuePair<string, Table>>();
			tables.Enqueue(new KeyValuePair<string, Table>("", script.Globals));

			foreach (DataType type in new[] { DataType.Nil, DataType.Boolean, DataType.Number, DataType.String, DataType.Function })
				if (script.GetTypeMetatable(type) != null)
					tables.Enqueue(new KeyValuePair<string, Table>("metatable of a " + type.ToString().ToLowerInvariant(), script.GetTypeMetatable(type)));

			while (tables.Count > 0)
			{
				KeyValuePair<string, Table> next = tables.Dequeue();

				if (!seen.Add(next.Value))
					continue;

				if (next.Value.MetaTable != null)
					tables.Enqueue(new KeyValuePair<string, Table>("metatable of " + (next.Key.Length > 0 ? next.Key : "_G"), next.Value.MetaTable));

				foreach (TablePair pair in next.Value.Pairs.OrderBy(p => p.Key.ToPrintString(), StringComparer.Ordinal))
				{
					bool named = pair.Key.Type == DataType.String;
					string path = next.Key + (!named ? "[" + (pair.Key.Type == DataType.Number ? pair.Key.ToPrintString() : pair.Key.Type.ToString().ToLowerInvariant()) + "]"
						: (next.Key.Length > 0 ? "." : "") + pair.Key.String);

					if (pair.Value.Type == DataType.Table)
						tables.Enqueue(new KeyValuePair<string, Table>(path, pair.Value.Table));
					else if (pair.Value.Type == DataType.Function)
						lines.Add("global " + path + ": Lua function");
					else if (pair.Value.Type == DataType.UserData)
						lines.Add("global " + path + ": " + Object(pair.Value.UserData));
					else if (pair.Value.Type == DataType.ClrFunction)
						lines.Add("global " + path + Function(pair.Value.Callback));
				}
			}
		}

		static string Object(UserData userData)
		{
			return userData.Descriptor == null ? "userdata" : (userData.Object == null ? "static members of " : "") + Name(userData.Descriptor.Type);
		}

		static string Function(CallbackFunction function)
		{
			MethodMemberDescriptor method = Emitter.MethodOf(function);

			if (method != null)
				return Signature(method.MethodInfo) + Marks(method.MethodInfo, false);

			Type type = function.ClrCallback.Method.DeclaringType;

			// The name of a lambda changes with the code around it.
			while (type != null && type.DeclaringType != null)
				type = type.DeclaringType;

			return type != null && type.Assembly == typeof(Script).Assembly ? ": library function"
				: ": C# function with any arguments" + (type != null ? ", in " + Name(type) : "");
		}

		// ---- types ------------------------------------------------------------------------------------------

		static void Members(Emitter emitter, IUserDataDescriptor d, HashSet<string> lines)
		{
			string name = Name(d.Type);
			var proxy = d as ProxyUserDataDescriptor;
			lines.Add("type " + name + (proxy != null ? ", through " + Name(proxy.InnerDescriptor.Type) : "") + Text(new[] { IsReflection(d.Type) ? "type" : null, IsEngine(d.Type) ? "engine" : null }));

			if (proxy != null)
				d = proxy.InnerDescriptor;

			var dispatching = d as DispatchingUserDataDescriptor;

			if (dispatching == null)
			{
				lines.Add("type " + name + ": its members are not known, " + Name(d.GetType()) + " decides");
				return;
			}

			foreach (KeyValuePair<string, IMemberDescriptor> pair in dispatching.Members.Concat(dispatching.MetaMembers))
			{
				string path = name + "." + pair.Key;
				var overloaded = pair.Value as OverloadedMethodMemberDescriptor;

				if (overloaded == null)
				{
					lines.Add(path + Value(d.Type, pair.Value));
					continue;
				}

				// The accessor of a property or an event that is in the list gives nothing new.
				Match accessor = Regex.Match(pair.Key, "^(get|set|add|remove)_(.+)$");

				if (accessor.Success && dispatching.FindMember(accessor.Groups[2].Value) != null)
					continue;

				foreach (IOverloadableMemberDescriptor o in overloaded.Overloads.Where(o => !IsOfEveryObject(o)))
					lines.Add(path + Overload(d.Type, o));
			}

			foreach (string extension in emitter.ExtensionNames())
				foreach (IOverloadableMemberDescriptor o in UserData.GetExtensionMethodsByNameAndType(extension, d.Type) ?? new List<IOverloadableMemberDescriptor>())
					lines.Add(name + "." + extension + Overload(d.Type, o) + ", an extension method");
		}

		static bool IsOfEveryObject(IOverloadableMemberDescriptor o)
		{
			return o.Parameters.Length == 0 ? o.Name == "GetHashCode" || o.Name == "GetType" || o.Name == "ToString"
				: o.Parameters.Length == 1 && o.Name == "Equals" && o.Parameters[0].OriginalType == typeof(object);
		}

		static string Overload(Type type, IOverloadableMemberDescriptor o)
		{
			o = Emitter.Reflected(type, o);
			var method = o as MethodMemberDescriptor;

			if (method != null)
				return Signature(method.MethodInfo) + Marks(method.MethodInfo, o.ExtensionMethodType != null);

			// A binding that knows its parameters only.
			return "(" + string.Join(", ", o.Parameters.Select(p => Name(p.OriginalType) + " " + p.Name).ToArray()) + ")"
				+ Text(new[] { o.Parameters.Any(p => IsReflection(p.OriginalType)) ? "type" : null,
					o.Parameters.Any(p => IsNameParameter(o.Name, p.OriginalType, p.Name)) ? "name" : null, o.IsStatic && o.Name != "__new" ? "static" : null });
		}

		static string Value(Type type, IMemberDescriptor m)
		{
			var property = m as PropertyMemberDescriptor;
			var field = m as FieldMemberDescriptor;
			var ev = m as EventMemberDescriptor;
			var hardwired = m as HardwiredMemberDescriptor;
			var constant = m as DynValueMemberDescriptor;

			if (constant != null)
				return constant.Value.Type == DataType.UserData ? ": " + Object(constant.Value.UserData) : constant.Value.Type == DataType.ClrFunction ? ": library function" : ": " + constant.Value.Type.ToString().ToLowerInvariant();

			MemberInfo info = property != null ? property.PropertyInfo : field != null ? field.FieldInfo : ev != null ? (MemberInfo)ev.EventInfo
				: type.GetMember(m.Name).FirstOrDefault();
			Type value = property != null ? property.PropertyInfo.PropertyType : field != null ? field.FieldInfo.FieldType : ev != null ? ev.EventInfo.EventHandlerType
				: hardwired != null ? hardwired.MemberType : null;
			bool read = (m.MemberAccess & MemberDescriptorAccess.CanRead) != 0, write = (m.MemberAccess & MemberDescriptorAccess.CanWrite) != 0;

			return ": " + (ev != null ? "event " : "") + (value != null ? Name(value) : m.GetType().Name) + (ev != null || read && write ? "" : read ? ", read-only" : ", write-only")
				+ Text(new[] { value != null && IsReflection(value) ? "type" : null, info != null && IsEngine(info.DeclaringType) ? "engine" : null,
					m.IsStatic ? "static" : null, value != null && IsAnything(value) && read ? "object" : null });
		}

		// ---- text -------------------------------------------------------------------------------------------

		static string Signature(MethodBase method)
		{
			var info = method as MethodInfo;
			return "(" + string.Join(", ", method.GetParameters().Select(p => Name(p.ParameterType) + " " + p.Name).ToArray()) + ")" + (info != null ? ": " + Name(info.ReturnType) : "");
		}

		static string Marks(MethodBase method, bool extension)
		{
			var info = method as MethodInfo;
			ParameterInfo[] parameters = method.GetParameters();

			return Text(new[]
			{
				parameters.Any(p => IsReflection(p.ParameterType)) || info != null && IsReflection(info.ReturnType) ? "type" : null,
				parameters.Any(p => IsNameParameter(method.Name, p.ParameterType, p.Name)) ? "name" : null,
				IsEngine(method.DeclaringType) ? "engine" : null,
				method.IsStatic && !extension && !method.Name.StartsWith("op_", StringComparison.Ordinal) ? "static" : null,
				info != null && IsAnything(info.ReturnType) ? "object" : null,
			});
		}

		static string Text(IEnumerable<string> marks)
		{
			string text = string.Join("] [", marks.Where(m => m != null).ToArray());
			return text.Length > 0 ? " [" + text + "]" : "";
		}

		static bool IsNameParameter(string method, Type type, string parameter)
		{
			return (type == typeof(string) || type.FullName == "Godot.StringName") && (s_ByName.Contains(method) || s_NameParameter.IsMatch(parameter ?? ""));
		}

		static bool IsEngine(Type type)
		{
			return type != null && Regex.IsMatch(type.Namespace ?? "", @"^(UnityEngine|Godot)(\.|$)");
		}

		// Also in a list, an array, a task or a function: List<Type>, Type[].
		static bool IsReflection(Type type)
		{
			return Any(type, t => t == typeof(Type) || typeof(MemberInfo).IsAssignableFrom(t) || t.Namespace == "System.Reflection" || (t.Namespace ?? "").StartsWith("System.Reflection.", StringComparison.Ordinal));
		}

		static bool IsAnything(Type type)
		{
			return Any(type, t => t == typeof(object) || t == typeof(DynValue));
		}

		static bool Any(Type type, Func<Type, bool> test)
		{
			return test(type) || type.HasElementType && Any(type.GetElementType(), test) || type.IsGenericType && type.GetGenericArguments().Any(t => Any(t, test));
		}

		// Without "System." for the types of that namespace itself: String, Action<Int32>.
		static string Name(Type type)
		{
			return Regex.Replace(Emitter.Display(type), @"\bSystem\.(?=\w+([^\w.]|$))", "");
		}
	}
}
