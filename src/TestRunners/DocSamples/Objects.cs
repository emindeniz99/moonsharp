using System;
using MoonSharp.Interpreter;

namespace DocSamples
{
	/// <summary>The objects that Lua samples of MIGRATING.md speak of.</summary>
	static class Objects
	{
		public interface IFirst { int A { get; } }
		public interface ISecond { int B { get; } }

		// Not registered: a script sees it through its two interfaces.
		sealed class Both : IFirst, ISecond
		{
			public int A { get { return 1; } }
			public int B { get { return 2; } }
		}

		public struct Counter
		{
			public int Count;
			public void Increment() { Count++; }
		}

		public class Thing { public void Method() { } }

		[Flags]
		public enum MyFlags { A = 1, B = 2, AB = 3 }

		public static void AddTo(Script script)
		{
			UserData.RegisterType<IFirst>();
			UserData.RegisterType<ISecond>();
			UserData.RegisterType<Counter>(InteropAccessMode.Preoptimized);
			UserData.RegisterType<Thing>();
			UserData.RegisterType<MyFlags>();
			var both = new Both();
			script.Globals["x"] = both;
			script.Globals["y"] = both;
			script.Globals["v"] = new Counter();
			script.Globals["obj"] = new Thing();
			script.Globals["other"] = new Thing();
			script.Globals["MyFlags"] = typeof(MyFlags);
		}
	}
}
