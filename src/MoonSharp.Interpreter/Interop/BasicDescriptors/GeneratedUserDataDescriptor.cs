using System;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using MoonSharp.Interpreter.Execution.VM;
using MoonSharp.Interpreter.Interop.Converters;
using MoonSharp.Interpreter.Interop.StandardDescriptors.HardwiredDescriptors;

namespace MoonSharp.Interpreter.Interop.BasicDescriptors
{
	/// <summary>
	/// The base of the descriptors that MoonSharp.SourceGenerator writes. A class derived from it only adds members: the
	/// interpreter does not look for overrides of the methods of <see cref="DispatchingUserDataDescriptor"/> and may go
	/// past them. Derive a descriptor of your own from <see cref="DispatchingUserDataDescriptor"/>.
	/// </summary>
	[EditorBrowsable(EditorBrowsableState.Never)]
	public abstract class GeneratedUserDataDescriptor : DispatchingUserDataDescriptor
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="GeneratedUserDataDescriptor"/> class.
		/// </summary>
		/// <param name="type">The type this descriptor refers to.</param>
		protected GeneratedUserDataDescriptor([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] Type type) // for OldBindings
			: base(type)
		{
			IsOldBinding = true;
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="GeneratedUserDataDescriptor"/> class.
		/// </summary>
		/// <param name="types">The types that the bindings of the assembly name by number.</param>
		/// <param name="type">The place in it of the type this descriptor refers to.</param>
		/// <param name="members">What <see cref="AddMembers"/> takes. Such code hides the accessors of a hidden property.</param>
		protected GeneratedUserDataDescriptor(Type[] types, int type, string members)
			: base(types[type])
		{
			AddMembers(members, types);
		}

		int m_Methods, m_Values;

		/// <summary>
		/// Adds members from a list, which is far smaller than code that makes each. A line for each member, fields separated
		/// by tabs; a type is a character, its place in <paramref name="types"/> counted from '0':
		/// <list type="bullet">
		/// <item><c>i</c>, <c>s</c>, <c>e</c> name [parameters]: an instance, static or extension method. The name in C# follows
		/// after a vertical tab where it is another one. <c>c</c> [tab parameters]: a constructor.</item>
		/// <item>A parameter is its type, a digit from '0' on (1 optional, 2 out, 4 by reference, 8 params) and its name.</item>
		/// <item><c>v</c> type, access, name: a property or field. The access counts from '0': 1 read, 2 write, 4 static.</item>
		/// <item><c>g</c> or <c>w</c>, type, access, name, the number of the value: its method get_name or set_name.</item>
		/// <item><c>o</c> and first letters: these methods of System.Object, which no binding needs code for.</item>
		/// </list>
		/// Methods and values each have the numbers 0, 1, ... in <see cref="Read"/>, <see cref="Write"/> and <see cref="Call"/>, on from the last call.
		/// </summary>
		protected void AddMembers(string members, Type[] types)
		{
			for (int at = 0, end; at < members.Length; at = end + 1)
			{
				end = members.IndexOf('\n', at);

				if (end < 0)
					end = members.Length;

				char kind = members[at++];

				if (kind == 'v' || kind == 'g' || kind == 'w')
				{
					Type type = types[members[at++] - '0'];
					int access = members[at++] - '0';
					string name = Field(members, ref at, end);

					if (kind == 'v')
					{
						Add(name, new GeneratedValue(this, m_Values++, type, name, access));
						continue;
					}

					int value = 0;

					for (; at < end; at++)
						value = 10 * value + members[at] - '0';

					name = (kind == 'g' ? "get_" : "set_") + name;
					Add(name, new GeneratedAccessor(this, value, name, (access & 4) != 0, kind == 'w' ? type : null));
				}
				else if (kind == 'o')
				{
					for (; at < end; at++)
					{
						var method = new ObjectMethod(members[at]);
						Add(method.Name, method);
					}
				}
				else
				{
					string name = Field(members, ref at, end), clrName = name;
					int other = name.IndexOf('\v');

					if (other >= 0)
					{
						clrName = name.Substring(other + 1);
						name = name.Substring(0, other);
					}

					Add(kind == 'c' ? "__new" : name, new GeneratedMethod(this, m_Methods++, kind == 'c' ? ".ctor" : clrName, kind != 'i', Parameters(members, at, end, types), kind == 'e'));
				}
			}
		}

		private void Add(string name, IMemberDescriptor member)
		{
			LastMember = member;
			AddMember(name, member);
		}

		// The text from at to the next tab, and at goes behind that.
		private static string Field(string members, ref int at, int end)
		{
			int tab = members.IndexOf('\t', at, end - at), from = at;

			if (tab < 0)
				tab = end;

			at = tab + 1;
			return members.Substring(from, tab - from);
		}

		private static ParameterDescriptor[] Parameters(string members, int at, int end, Type[] types)
		{
			if (at >= end)
				return GeneratedAccessor.None;

			int count = 1;

			for (int k = at; k < end; k++)
			{
				if (members[k] == '\t')
					count++;
			}

			var parameters = new ParameterDescriptor[count];

			for (int k = 0; k < count; k++)
			{
				Type type = types[members[at++] - '0'];
				int flags = members[at++] - '0';
				parameters[k] = new ParameterDescriptor(Field(members, ref at, end), type, (flags & 1) != 0, null, (flags & 2) != 0, (flags & 4) != 0, (flags & 8) != 0);
			}

			return parameters;
		}

		/// <summary>
		/// The member that <see cref="AddMembers"/> added last.
		/// </summary>
		protected IMemberDescriptor LastMember { get; private set; }

		/// <summary>
		/// Lets <paramref name="writer"/> write <see cref="LastMember"/>, a value that generated code cannot write.
		/// </summary>
		protected void WriteBy(IMemberDescriptor writer)
		{
			((GeneratedValue)LastMember).Writer = writer;
		}

		// A binding with members overrides these, and only the library calls them. They are public because a protected
		// internal method is overridden with another keyword in the assembly of the library, where a game can have both.
		// obj is null for a static member, and name is what an error calls the value: a text, or the method, which knows the
		// names of its parameters.

		/// <summary>
		/// Reads value <paramref name="id"/>. A context can take the result, as <see cref="ScriptExecutionContext.Return(double)"/>
		/// does; it can be null.
		/// </summary>
		public virtual DynValue Read(ScriptExecutionContext context, Script script, object obj, int id)
		{
			throw new NotSupportedException();
		}

		/// <summary>
		/// Writes argument <paramref name="j"/> to value <paramref name="id"/>.
		/// </summary>
		public virtual void Write(object obj, int id, CallbackArguments args, int j, object name)
		{
			throw new NotSupportedException();
		}

		/// <summary>
		/// Calls method <paramref name="id"/>, whose arguments begin with number <paramref name="j"/>. The result is null for a
		/// method without one.
		/// </summary>
		public virtual DynValue Call(ScriptExecutionContext context, Script script, object obj, int id, CallbackArguments args, int j, object name)
		{
			throw new NotSupportedException();
		}
	}

	internal sealed class GeneratedMethod : FunctionMemberDescriptorBase
	{
		readonly GeneratedUserDataDescriptor m_Owner;
		readonly int m_Id;

		public GeneratedMethod(GeneratedUserDataDescriptor owner, int id, string name, bool isStatic, ParameterDescriptor[] parameters, bool isExtensionMethod)
		{
			m_Owner = owner;
			m_Id = id;
			Initialize(name, isStatic, parameters, isExtensionMethod);
			ExecuteKeepsNoContext = true; // it goes only to a ScriptExecutionContext parameter
		}

		public override DynValue Execute(Script script, object obj, ScriptExecutionContext context, CallbackArguments args)
		{
			if (obj == null && !IsStatic) // the only way it refuses a method
				this.CheckAccess(MemberDescriptorAccess.CanExecute, obj);

			return m_Owner.Call(context, script, obj, m_Id, args, args.IsMethodCall ? 1 : 0, this) ?? DynValue.Void;
		}
	}

	/// <summary>
	/// A method of System.Object, which every type has. The call is virtual, so one class does for all.
	/// </summary>
	internal sealed class ObjectMethod : FunctionMemberDescriptorBase
	{
		readonly char m_Kind;

		public ObjectMethod(char kind)
		{
			m_Kind = kind;
			Initialize(kind == 'E' ? "Equals" : kind == 'H' ? "GetHashCode" : kind == 'T' ? "GetType" : "ToString", false,
				kind == 'E' ? new[] { new ParameterDescriptor("obj", typeof(object)) } : GeneratedAccessor.None, false);
			ExecuteKeepsNoContext = true;
		}

		public override DynValue Execute(Script script, object obj, ScriptExecutionContext context, CallbackArguments args)
		{
			if (obj == null)
				this.CheckAccess(MemberDescriptorAccess.CanExecute, obj);

			switch (m_Kind)
			{
				case 'E': return CompiledAccess.Return(context, CompiledAccess.Value(script, obj.Equals(args.ToObject(args.IsMethodCall ? 1 : 0, TypeOf<object>.Value, this))));
				case 'H': return CompiledAccess.Return(context, CompiledAccess.Value(script, obj.GetHashCode()));
				default: return CompiledAccess.Return(context, script, m_Kind == 'T' ? obj.GetType() : (object)obj.ToString());
			}
		}
	}

	/// <summary>
	/// The method get_Name or set_Name of a property, over the code that reads and writes the property.
	/// </summary>
	internal sealed class GeneratedAccessor : FunctionMemberDescriptorBase
	{
		internal static readonly ParameterDescriptor[] None = new ParameterDescriptor[0];

		readonly GeneratedUserDataDescriptor m_Owner;
		readonly int m_Id;
		readonly bool m_Writes;

		public GeneratedAccessor(GeneratedUserDataDescriptor owner, int id, string name, bool isStatic, Type written)
		{
			m_Owner = owner;
			m_Id = id;
			m_Writes = written != null;
			Initialize(name, isStatic, m_Writes ? new[] { new ParameterDescriptor("value", written) } : None, false);
			ExecuteKeepsNoContext = true;
		}

		public override DynValue Execute(Script script, object obj, ScriptExecutionContext context, CallbackArguments args)
		{
			if (obj == null && !IsStatic) // the only way it refuses a method
				this.CheckAccess(MemberDescriptorAccess.CanExecute, obj);

			if (!m_Writes)
				return m_Owner.Read(context, script, obj, m_Id);

			m_Owner.Write(obj, m_Id, args, args.IsMethodCall ? 1 : 0, this);
			return DynValue.Void;
		}
	}

	internal sealed class GeneratedValue : HardwiredMemberDescriptor, IValueMemberDescriptor
	{
		readonly GeneratedUserDataDescriptor m_Owner;
		readonly int m_Id;
		readonly bool m_Reads, m_Writes;
		internal IMemberDescriptor Writer;

		public GeneratedValue(GeneratedUserDataDescriptor owner, int id, Type type, string name, int access)
			: base(type, name, (access & 4) != 0, ((access & 1) != 0 ? MemberDescriptorAccess.CanRead : 0) | ((access & 2) != 0 ? MemberDescriptorAccess.CanWrite : 0))
		{
			m_Owner = owner;
			m_Id = id;
			m_Reads = (access & 1) != 0;
			m_Writes = (access & 2) != 0;
		}

		// Both as the base class does it, without its virtual methods in between.
		bool IValueMemberDescriptor.TryGetLuaValue(Script script, object obj, out LuaValue value)
		{
			if (!m_Reads || obj == null)
				this.CheckAccess(MemberDescriptorAccess.CanRead, obj);

			ScriptExecutionContext context = script.MemberContext;
			DynValue result = m_Owner.Read(context, script, obj, m_Id);
			value = ReferenceEquals(result, ScriptExecutionContext.ResultInContext) ? context.TakeResult() : result.ToLuaValue(script);
			return true;
		}

		bool IValueMemberDescriptor.TrySetLuaValue(Script script, object obj, LuaValue value)
		{
			if (!m_Writes || obj == null)
				this.CheckAccess(MemberDescriptorAccess.CanWrite, obj);

			// A setter that runs a script may get here again: that call finds null and makes its own.
			CallbackArguments.StackArguments args = script.FreeValueArguments ?? CallbackArguments.StackArguments.ForValue(script);
			script.FreeValueArguments = null;
			args.SetValue(value);

			if (Writer != null)
				SetValueImpl(script, obj, args);
			else
				m_Owner.Write(obj, m_Id, args, 0, Name);

			args.SetValue(LuaValue.Nil);
			script.FreeValueArguments = args;
			return true;
		}

		protected override DynValue GetValueImpl(Script script, object obj, ScriptExecutionContext context)
		{
			return m_Owner.Read(context, script, obj, m_Id);
		}

		protected override void SetValueImpl(Script script, object obj, CallbackArguments args)
		{
			if (Writer != null)
				Writer.SetValue(script, obj, args.RawGet(0, false) ?? DynValue.Void);
			else
				m_Owner.Write(obj, m_Id, args, 0, Name);
		}
	}
}
