// In the shape that MoonSharp.Hardwire of 2.0.0 writes.
namespace Wired
{
	public sealed class StatsDescriptor : MoonSharp.Interpreter.Interop.StandardDescriptors.HardwiredDescriptors.HardwiredUserDataDescriptor
	{
		public StatsDescriptor() :
				base(typeof(Stats))
		{
			this.AddMember("Add", new MoonSharp.Interpreter.Interop.OverloadedMethodMemberDescriptor("Add", typeof(Stats), new MoonSharp.Interpreter.Interop.BasicDescriptors.IOverloadableMemberDescriptor[] {
                                new MTHD_1()}));
			this.AddMember("Level", new PROP_1());
		}
		private sealed class MTHD_1 : MoonSharp.Interpreter.Interop.StandardDescriptors.HardwiredDescriptors.HardwiredMethodMemberDescriptor
		{
			internal MTHD_1()
			{
				this.Initialize("Add", false, new MoonSharp.Interpreter.Interop.BasicDescriptors.ParameterDescriptor[] {
                                new MoonSharp.Interpreter.Interop.BasicDescriptors.ParameterDescriptor("a", typeof(int), false, null, false, false, false),
                                new MoonSharp.Interpreter.Interop.BasicDescriptors.ParameterDescriptor("b", typeof(int), false, null, false, false, false)}, false);
			}
			protected override object Invoke(MoonSharp.Interpreter.Script script, object obj, object[] pars, int argscount)
			{
				Stats self = ((Stats)(obj));
				return self.Add(((int)(pars[0])), ((int)(pars[1])));
			}
		}
		private sealed class PROP_1 : MoonSharp.Interpreter.Interop.StandardDescriptors.HardwiredDescriptors.HardwiredMemberDescriptor
		{
			internal PROP_1() :
					base(typeof(int), "Level", false, ((MoonSharp.Interpreter.Interop.BasicDescriptors.MemberDescriptorAccess.CanRead | MoonSharp.Interpreter.Interop.BasicDescriptors.MemberDescriptorAccess.CanWrite)))
			{
			}
			protected override object GetValueImpl(MoonSharp.Interpreter.Script script, object obj)
			{
				Stats self = ((Stats)(obj));
				return self.Level;
			}
			protected override void SetValueImpl(MoonSharp.Interpreter.Script script, object obj, object value)
			{
				Stats self = ((Stats)(obj));
				self.Level = ((int)(value));
			}
		}
	}
}
