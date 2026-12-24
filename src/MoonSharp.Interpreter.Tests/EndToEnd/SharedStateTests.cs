using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using MoonSharp.Interpreter.Interop;
using MoonSharp.Interpreter.Interop.RegistrationPolicies;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// One Script for each thread, on what all Scripts share: registered types, their descriptors, the caches in them and
	/// the converters. Every round starts with new descriptors and lets all threads make the first calls at once, because
	/// the first calls fill the caches.
	///
	/// It runs for a second and a half. MOONSHARP_THREAD_SECONDS=60 makes it longer, for a machine with an ARM64
	/// processor, which may show the stores of one thread to another in a different order. .NET and Mono order the store
	/// of a reference after the stores to the object it refers to, IL2CPP does not: only a build with IL2CPP can fail
	/// here because a Volatile.Write is missing.
	/// </summary>
	[TestFixture]
	public class SharedStateTests
	{
		public enum Color { Red, Green }

		public delegate void Raised(object sender, string text);

		public interface IHolder<T> { T Held { get; } }

		public class Shared : IComparable, IHolder<string>
		{
			public int Field = 3;
			public string Text { get; set; }
			public string Held { get { return "held"; } }
			public int Length { get { return 11; } }
			public event Raised Changed;

			public string One(int x) { return "one" + x; }
			public string Pick(int x) { return "int"; }
			public string Pick(string x) { return "string"; }
			public string Pick(bool x) { return "bool"; }
			public string Pick(Shared x) { return "shared"; }
			public string Pick(Color x) { return "color"; }
			public string Pick(int x, Shared y) { return "both"; }
			public string Mixed(int x) { return "own"; }
			public static string Still(int x) { return "still"; }
			public static string Still(Shared x) { return "quiet"; }
			public int this[int i] { get { return i * 2; } }
			public Color Next(Color c) { return c == Color.Red ? Color.Green : Color.Red; }
			public void Raise(string text) { if (Changed != null) Changed(this, text); }
			public int CompareTo(object other) { return Field.CompareTo(((Shared)other).Field); }
			public static Shared operator +(Shared a, Shared b) { return new Shared { Field = a.Field + b.Field }; }
		}

		// The same through generated bindings where the source generator ran.
		[MoonSharpUserData]
		public class Generated
		{
			public int Field = 5;
			public string Pick(int x) { return "int"; }
			public string Pick(string x) { return "string"; }
			public string Pick(Generated x) { return "generated"; }
			public static Generated operator +(Generated a, Generated b) { return new Generated { Field = a.Field + b.Field }; }
		}

		// Registered again and again while the scripts run.
		public class Bystander { public int X = 1; }

		const string Code = @"
			local seen
			local function handler(_, text) seen = text end

			return function(shared, own, other, generated, red, delegate)
				local r = {}
				local function add(v) r[#r + 1] = tostring(v) end

				add(shared:One(1)) add(shared:Pick(1)) add(shared:Pick('x')) add(shared:Pick(true))
				add(shared:Pick(other)) add(shared:Pick(red)) add(shared:Pick(1, own))
				add(shared.Pick('x')) add(shared:pick(2))
				add(shared.Still(1)) add(shared.Still(own)) add(shared:Mixed(1)) add(shared:Mixed('a', 'b')) add(shared:SharedStateSum(4)) add(shared:SharedStateHeld())
				add((own + other).Field) add(own < other) add(own <= other) add(own == own) add(#own)
				own.Text = 'set' add(own.Text) own.Field = 8 add(own.Field) add(own[21])
				add(own:Pick(own:Next(red)))

				seen = nil
				own.Changed.add(handler) own:Raise('raised') own.Changed.remove(handler)
				add(seen)

				add(generated:Pick(1)) add(generated:Pick('x')) add(generated:Pick(generated)) add((generated + generated).Field)
				add(delegate(20))
				return table.concat(r, ' ')
			end";

		const string Expected = "one1 int string bool shared color both string int still quiet own ext 7 held 7 true true true 11 set 8 42 color raised "
			+ "int string generated 10 41";

		[Lua52]
		[Test]
		public void SharedState_FirstCallsOnManyThreads()
		{
			int seconds;
			bool isLong = int.TryParse(Environment.GetEnvironmentVariable("MOONSHARP_THREAD_SECONDS"), out seconds);
			TimeSpan time = isLong ? TimeSpan.FromSeconds(seconds) : TimeSpan.FromSeconds(1.5);

			UserData.RegisterExtensionType(typeof(SharedStateExtensions));
			Assert.AreEqual("held", new Shared().SharedStateHeld()); // an AOT compiler makes the code that this names
			var failures = new List<string>();
			int rounds = 0, threads = Math.Max(4, Math.Min(8, Environment.ProcessorCount));

			using (new RegistrySnapshot(typeof(Shared), typeof(Generated), typeof(Color), typeof(Bystander)))
			{
				Func<int, int> twiceAndOne = x => 2 * x + 1;
				object[] arguments = null;
				int round = 0, running = 0;
				var workers = new Thread[threads];

				for (int i = 0; i < threads; i++)
				{
					workers[i] = new Thread(() =>
					{
						Script script = new Script();
						DynValue function = script.DoString(Code);

						for (int mine = 1; ; mine++)
						{
							var spin = new SpinWait();
							while (Volatile.Read(ref round) < mine) spin.SpinOnce();
							if (arguments == null) return;

							string result;

							try { result = script.Call(function, arguments[0], new Shared(), new Shared { Field = 4 }, new Generated(), Color.Red, twiceAndOne).String; }
							catch (Exception ex) { result = "round " + mine + ": " + ex; }

							if (result != Expected)
								lock (failures) failures.Add(result);

							Interlocked.Decrement(ref running);
						}
					}, 1024 * 1024);
					workers[i].IsBackground = true;
					workers[i].Start();
				}

				try
				{
					var watch = System.Diagnostics.Stopwatch.StartNew();

					while (watch.Elapsed < time && failures.Count == 0)
					{
						// Through reflection, as on IL2CPP; a round that compiles its calls takes 50 times longer.
						Register(rounds % 64 == 0 ? InteropAccessMode.LazyOptimized : InteropAccessMode.Reflection);

						// One userdata for all scripts.
						arguments = new object[] { UserData.Create(new Shared()) };
						running = threads;
						rounds++;
						Volatile.Write(ref round, round + 1);

						while (Volatile.Read(ref running) > 0)
							Disturb();
					}
				}
				finally
				{
					arguments = null;
					Volatile.Write(ref round, round + 1);
					foreach (Thread worker in workers) worker.Join();
					Script.GlobalOptions.CustomConverters.SetScriptToClrCustomConversion(DataType.Table, typeof(Bystander));
					Script.GlobalOptions.CustomConverters.SetClrToScriptCustomConversion(typeof(Bystander), (Func<Script, object, DynValue>)null);
				}
			}

			if (isLong)
				Console.WriteLine("{0} rounds of {1} threads, {2} failures", rounds, threads, failures.Count);

			Assert.IsTrue(failures.Count == 0, string.Join("\n", failures.ToArray()));
			Assert.Greater(rounds, 0);
		}

		[Test]
		public void SharedState_WarmUpRegistersNoType()
		{
			IRegistrationPolicy policy = UserData.RegistrationPolicy;
			HashSet<Type> before;

			try
			{
				UserData.RegistrationPolicy = InteropRegistrationPolicy.Automatic; // registers every type that a script gets
				new Script(CoreModules.Preset_Complete); // registers the types of its own modules
				before = new HashSet<Type>(UserData.GetRegisteredTypes());
				Script.WarmUp();
				Script.WarmUp();
			}
			finally
			{
				UserData.RegistrationPolicy = policy;
			}

			var added = new List<string>();
			foreach (Type type in UserData.GetRegisteredTypes())
				if (!before.Contains(type)) added.Add(type.ToString());

			Assert.AreEqual("", string.Join(", ", added.ToArray()));
		}

		static void Register(InteropAccessMode mode)
		{
			UserData.UnregisterType<Shared>();
			UserData.UnregisterType<Generated>();
			UserData.UnregisterType<Color>();
			UserData.RegisterType<Shared>(mode);
			UserData.RegisterType(MoonSharp.Generated.GeneratedUserData.CreateDescriptor(typeof(Generated)));
			UserData.RegisterType<Color>();
		}

		// What a host may do for a type of its own while scripts run on other threads. It takes back every choice
		// between overloads, and the descriptors found last.
		static void Disturb()
		{
			CustomConvertersCollection converters = Script.GlobalOptions.CustomConverters;
			UserData.RegisterType<Bystander>();
			converters.SetScriptToClrCustomConversion(DataType.Table, typeof(Bystander), v => new Bystander());
			converters.SetClrToScriptCustomConversion(typeof(Bystander), (s, o) => DynValue.NewNumber(1));
			Thread.SpinWait(20);
			UserData.UnregisterType<Bystander>();
			converters.SetScriptToClrCustomConversion(DataType.Table, typeof(Bystander));
			converters.SetClrToScriptCustomConversion(typeof(Bystander), (Func<Script, object, DynValue>)null);
			Thread.SpinWait(20);
		}

		[StructLayout(LayoutKind.Explicit, Size = 384)]
		struct Mailbox
		{
			[FieldOffset(128)] public int Message;
			[FieldOffset(256)] public int Number;
		}

		static Mailbox s_Mailbox;

		/// <summary>
		/// Two numbers, stored one after the other without a barrier. Another thread that sees the second must see the
		/// first on x64. On ARM64 it need not, and the count says that the processor does this under the test above.
		/// </summary>
		[Test]
		public void SharedState_PlainStoresKeepTheirOrderOnX64()
		{
			int early = 0;
			bool done = false;
			s_Mailbox = new Mailbox();

			var reader = new Thread(() =>
			{
				while (!Volatile.Read(ref done))
					early += SeesNumberBeforeMessage(ref s_Mailbox);
			});

			reader.Start();

			for (int i = 1; i <= 20000000; i++)
				Send(ref s_Mailbox, i);

			Volatile.Write(ref done, true);
			reader.Join();

#if NETFRAMEWORK
			string processor = "some processor"; // .NET Framework 4.5 cannot say
#else
			string processor = RuntimeInformation.ProcessArchitecture.ToString();
#endif
			if (Environment.GetEnvironmentVariable("MOONSHARP_THREAD_SECONDS") != null)
				Console.WriteLine("{0}: the second of two plain stores was seen before the first {1} times", processor, early);

			if (processor == "X64")
				Assert.AreEqual(0, early);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static void Send(ref Mailbox box, int i)
		{
			box.Message = i;
			box.Number = i;
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static int SeesNumberBeforeMessage(ref Mailbox box)
		{
			int number = Volatile.Read(ref box.Number); // or the JIT reads the message first
			return box.Message < number ? 1 : 0;
		}
	}

	public static class SharedStateExtensions
	{
		public static int SharedStateSum(this SharedStateTests.Shared s, int x) { return s.Field + x; }
		public static T SharedStateHeld<T>(this SharedStateTests.IHolder<T> s) { return s.Held; }
		public static string Mixed(this SharedStateTests.Shared s, string a, string b) { return "ext"; }
	}
}
