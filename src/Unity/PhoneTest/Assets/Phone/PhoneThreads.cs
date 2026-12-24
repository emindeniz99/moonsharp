// Scripts on several threads, a Script each. IL2CPP stores a reference like a number, and an ARM64 processor may show
// that store to another thread before the fields of the object. Only a phone can show a barrier that MoonSharp forgot
// (docs/research/2026-12-24-arm64-publication.md). The first two checks say whether this phone and this test can see one.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;
using MoonSharp.Interpreter.Interop.BasicDescriptors;

namespace MoonSharp.PhoneTest
{
	public static class PhoneThreads
	{
		const int Threads = 4;

		const string Code = @"return function(own, other, other2, C)
			return table.concat({ C.Which(1), C.Which('a'), C.Which(own), own:Plus(1), own:Late(),
				other:Plus(2), other.Kind(1), other.Kind('a'), (other + other2).Value, tostring(other < other2) }, ' ')
		end";
		const string Expected = "int string PhoneApi 2 late 7 int string 10 false";

		/// <summary>What scripts use on all threads at once; found by reflection, as PhoneReflected.</summary>
		public class Shared : IComparable
		{
			public int Value = 5;
			public int Plus(int x) { return Value + x; }
			public static string Kind(int x) { return "int"; }
			public static string Kind(string x) { return "string"; }
			public static Shared operator +(Shared a, Shared b) { return new Shared { Value = a.Value + b.Value }; }
			public int CompareTo(object other) { return Value.CompareTo(((Shared)other).Value); }
		}

		/// <summary>A descriptor that gets its last member after the scripts have it: the test has to notice.</summary>
		public static string Planted()
		{
			int rounds;
			string failure = Run(3, true, out rounds);
			if (failure == null)
				throw new Exception("the planted fault was not noticed in " + rounds + " rounds");
			return "noticed in round " + rounds;
		}

		/// <summary>First calls on new descriptors, on all threads at once.</summary>
		public static string FirstCalls()
		{
			int rounds;
			string failure = Run(4, false, out rounds);
			if (failure != null)
				throw new Exception("round " + rounds + ": " + failure);
			return rounds + " rounds of " + Threads + " threads";
		}

		static string Run(double seconds, bool planted, out int rounds)
		{
			Script.WarmUp();
			PhoneChecks.NewScript(); // registers the types

			string failure = null;
			int round = 0, running = 0;
			bool stop = false;
			var threads = new Thread[Threads];

			for (int i = 0; i < Threads; i++)
			{
				Script script = PhoneChecks.NewScript(); // here, because Unity loads scripts on the main thread only
				Closure function = script.DoString(Code).Function;

				threads[i] = new Thread(() =>
				{
					for (int mine = 1; ; mine++)
					{
						var wait = new SpinWait();
						while (Volatile.Read(ref round) < mine) wait.SpinOnce();
						if (Volatile.Read(ref stop)) return;

						string result;
						try { result = function.Call(new PhoneApi(), new Shared(), new Shared(), UserData.CreateStatic(typeof(PhoneApi))).String; }
						catch (Exception e) { result = e.GetType().Name + ": " + e.Message; }
						if (result != Expected) Interlocked.CompareExchange(ref failure, result, null);
						Interlocked.Decrement(ref running);
					}
				}, 1024 * 1024);
				threads[i].IsBackground = true;
				threads[i].Start();
			}

			rounds = 0;
			var watch = Stopwatch.StartNew();
			while (watch.Elapsed.TotalSeconds < seconds && Volatile.Read(ref failure) == null)
			{
				var descriptor = (DispatchingUserDataDescriptor)MoonSharp.Generated.GeneratedUserData.CreateDescriptor(typeof(PhoneApi));
				var late = new ObjectCallbackMemberDescriptor("Late", (o, context, args) => DynValue.NewString("late"));
				if (!planted) descriptor.AddMember("Late", late);

				UserData.UnregisterType<PhoneApi>();
				UserData.UnregisterType<Shared>();
				UserData.RegisterType<PhoneApi>(descriptor);
				UserData.RegisterType<Shared>(InteropAccessMode.Reflection);
				rounds++;
				Volatile.Write(ref running, Threads);
				Volatile.Write(ref round, rounds);
				if (planted) { Thread.Sleep(1); descriptor.AddMember("Late", late); }
				while (Volatile.Read(ref running) > 0) Thread.SpinWait(20);
			}

			Volatile.Write(ref stop, true);
			Volatile.Write(ref round, rounds + 1);
			foreach (Thread thread in threads) thread.Join();
			UserData.UnregisterType<PhoneApi>();
			UserData.RegisterType<PhoneApi>(MoonSharp.Generated.GeneratedUserData.CreateDescriptor(typeof(PhoneApi)));
			UserData.UnregisterType<Shared>();
			return failure;
		}

		sealed class Parcel { public int First, Second; }

		static Parcel s_Plain; // on purpose without Volatile

		/// <summary>
		/// Objects given to other threads by a plain store. A number above 0 says that this phone shows objects before
		/// their fields, and that the checks above would meet a forgotten barrier. 0 proves nothing.
		/// </summary>
		public static string PlainStores()
		{
			int early = 0, made = 0;
			bool stop = false;
			s_Plain = new Parcel { First = 1, Second = 1 };
			var readers = new Thread[Threads - 1];

			for (int i = 0; i < readers.Length; i++)
			{
				readers[i] = new Thread(() =>
				{
					while (!Volatile.Read(ref stop))
					{
						Parcel parcel = s_Plain;
						int second = parcel.Second, first = parcel.First;
						if (first == 0 || second == 0 || first != second) Interlocked.Increment(ref early);
					}
				}, 256 * 1024);
				readers[i].IsBackground = true;
				readers[i].Start();
			}

			var watch = Stopwatch.StartNew();
			while (watch.ElapsedMilliseconds < 2000)
			{
				for (int i = 0; i < 1000; i++)
				{
					made++;
					s_Plain = new Parcel { First = made, Second = made };
				}
			}

			Volatile.Write(ref stop, true);
			foreach (Thread reader in readers) reader.Join();
			return early + " half-built objects seen, " + made + " made";
		}
	}
}
