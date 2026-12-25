#if !UNITY_5_3_OR_NEWER
using System;
using System.Collections.Generic;
using System.Linq;
using MoonSharp.Generated;
using MoonSharp.Interpreter.Interop;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// What a script of a stranger reaches through each way to give it C# objects, in Script.CreateSandboxed. HardwireCheck asks
	/// the same of descriptors that Hardwire writes. The table is in docs/research/2026-12-25-sandbox-bindings.md.
	/// </summary>
	[TestFixture]
	[EveryLuaVersion]
	public class SandboxBindingTests
	{
		static readonly Type[] s_Bound = { typeof(Room), typeof(Tile), typeof(Angry), typeof(AngryTile), typeof(Kit) };

		// Without the types that a runner registers: Mono's has System.Array, whose methods a script would call too.
		static RegistrySnapshot OnlyWhatTheTestRegisters()
		{
			return new RegistrySnapshot(RegistrySnapshot.UserTypes().Concat(s_Bound).Concat(SandboxCrawler.Types).Concat(new[] { typeof(Room.Nested), typeof(Kit.Mode) }).Distinct().ToArray());
		}

		// The assembly's own registration would take the types of every other test, so "attribute" registers what it finds by name.
		static readonly string[] s_Modes = { "Reflection", "LazyOptimized", "Preoptimized", "attribute", "generated" };

		static void Register(string mode)
		{
			UserData.RegisterType<Oracle>();
			RegisterExtensions();

			foreach (Type t in s_Bound)
			{
				if (mode == "generated")
					UserData.RegisterType(GeneratedUserData.CreateDescriptor(t));
				else if (mode == "attribute")
					UserData.RegisterType(t, ((MoonSharpUserDataAttribute)t.GetCustomAttributes(typeof(MoonSharpUserDataAttribute), false)[0]).AccessMode);
				else
					UserData.RegisterType(t, (InteropAccessMode)Enum.Parse(typeof(InteropAccessMode), mode));
			}
		}

		static bool s_Extended;

		// Nothing takes an extension method out again: once.
		static void RegisterExtensions()
		{
			if (!s_Extended)
				UserData.RegisterExtensionType(typeof(RoomExtensions));

			s_Extended = true;
		}

		static void InEveryMode(Action<string> test)
		{
			foreach (string mode in s_Modes)
			{
				using (OnlyWhatTheTestRegisters())
				{
					Register(mode);
					test(mode);
				}
			}
		}

		[Test]
		public void SandboxBindings_AScriptReachesWhatIsPublicAndNotHidden()
		{
			string first = null;

			InEveryMode(mode =>
			{
				string found = SandboxCrawler.Crawl(Script.CreateSandboxed());
				StringAssert.EndsWith("\nSECRETS \nSPRUNG ", found, mode);
				StringAssert.Contains(" room.Name ", found, mode);
				StringAssert.Contains(" room.get_Half ", found, mode);
				StringAssert.Contains(" room.Extended ", found, mode);
				StringAssert.Contains(" room.GetOracle().Say ", found, mode);
				Assert.AreEqual(first ?? (first = found), found, mode);
				Assert.IsFalse(UserData.IsTypeRegistered(typeof(Vault)), mode);
				Assert.IsFalse(UserData.IsTypeRegistered(typeof(SecretRoom)), mode);
			});
		}

		// The accessors of a property and of an event are public methods, and x[1] calls get_Item.
		[Test]
		public void SandboxBindings_TheAccessorsOfAHiddenMemberAreHidden()
		{
			InEveryMode(mode =>
			{
				Script s = Script.CreateSandboxed();
				s.Globals["room"] = new Room();
				s.Globals["tile"] = new Tile();
				Trap.Sprung.Clear();

				foreach (string code in new[] { "room:get_HiddenProperty()", "room:set_HiddenProperty('x')", "room:get_HiddenPropertyByName()", "room:set_HiddenPropertyByName('x')", "room:get_HiddenPropertyInBase()",
					"room:add_HiddenEvent(print)", "room:remove_HiddenEventByName(print)", "room[1] = 'x'", "local x = room[1]", "room:get_Item(1)", "tile:get_HiddenProperty()" })
					Assert.Throws<ScriptRuntimeException>(() => s.DoString(code), mode + ": " + code);

				Assert.AreEqual("", string.Join(" ", Trap.Sprung.ToArray()), mode);
				Assert.AreEqual("half closed", s.DoString("return room:get_Half() .. ' ' .. room:get_Closed()").String, mode);
			});
		}

		// The policy opens every type that a script meets, but not the way from a type to all of C#.
		[Test]
		public void SandboxBindings_AutomaticRegistrationGivesNoReflection()
		{
			using (OnlyWhatTheTestRegisters())
			{
				UserData.RegistrationPolicy = InteropRegistrationPolicy.Automatic;
				Script s = Script.CreateSandboxed();
				s.Globals["room"] = new Room();
				s.Globals["Vault"] = typeof(Vault);

				foreach (string code in new[] { "room:GetType().Assembly", "room:GetType():InvokeMember('x')", "room:GetVault():GetType().Module", "room:Method()" })
					Assert.Throws<ScriptRuntimeException>(() => s.DoString("local x = " + code), code);

				// As with other policies: a type is its static members.
				Assert.AreEqual("room SECRET", s.DoString("return room:GetType().__new().Name .. ' ' .. Vault.Master()").String);
				Assert.IsFalse(UserData.GetRegisteredTypes().Any(t => typeof(System.Reflection.ICustomAttributeProvider).IsAssignableFrom(t)));
			}
		}

		[Test]
		public void SandboxBindings_AProxyShowsNothingOfItsTarget()
		{
			using (OnlyWhatTheTestRegisters())
			{
				UserData.RegisterType<Room>();
				UserData.RegisterType<Tile>();
				UserData.RegisterProxyType<VaultProxy, Vault>(v => new VaultProxy(v));
				Script s = Script.CreateSandboxed();
				string found = SandboxCrawler.Crawl(s);
				StringAssert.EndsWith("\nSECRETS \nSPRUNG ", found);
				StringAssert.Contains(" room.GetVault().Look ", found);
				Assert.AreEqual("closed closed true", s.DoString("local v = room:GetVault() return v:Look() .. ' ' .. v.Target.Target:Look() .. ' ' .. tostring(v:Is(v))").String);
			}
		}

		// docs/safe-scripts.md: an exception of C# passes pcall and is the host's. The next call runs.
		[Test]
		public void SandboxBindings_AnExceptionOfAMemberReachesTheHostAsItIs()
		{
			InEveryMode(mode =>
			{
				foreach (bool registers in new[] { true, false })
				{
					Script s = Script.CreateSandboxed();
					s.TimeLimitMs = 0;
					s.Options.RegisterVm = registers;
					s.Globals["a"] = new Angry();
					s.Globals["b"] = new Angry();
					s.Globals["t"] = new AngryTile();
					s.Globals["A"] = UserData.CreateStatic(typeof(Angry));
					s.Globals["T"] = UserData.CreateStatic(typeof(AngryTile));

					foreach (string code in new[] { "a:Method()", "a:Overloaded(1)", "A.Static()", "local x = a.Property", "a.Property = 'x'", "local x = a[1]", "a[1] = 'x'", "a.Event.add(function() end)",
						"local x = #a", "local x = a + a", "local x = -a", "local x = a == b", "local x = a < b", "for x in a do end", "for x in a:Breaks() do end", "a:Later()()", "A.__new(1)", "a:ToString()", "table.sort({ a, b })",
						"t:Method()", "local x = t.Property", "t.Property = 'x'", "local x = ({})[t]", "local x = t == T.__new()", "local x = -t", "T.__new(1)" })
					{
						foreach (string way in new[] { "{0}", "pcall(function() {0} end)", "coroutine.wrap(function() {0} end)()" })
						{
							string all = way.Replace("{0}", code);
							StringAssert.StartsWith("angry ", Assert.Throws<InvalidOperationException>(() => s.DoString(all), mode + ": " + all).Message, mode + ": " + all);
							Assert.AreEqual(3, s.DoString("return 1 + 2").Number, mode + ": " + all);
						}
					}

					Assert.AreEqual("false angry Task", s.DoString("local ok, message = pcall(a.Task, a) return tostring(ok) .. ' ' .. message").String, mode);
				}
			});
		}

		// What a generator of an older version wrote: every public method, and nothing about its rules.
		class OldGenerated : Interop.BasicDescriptors.GeneratedUserDataDescriptor
		{
			public OldGenerated(Type t, params string[] names) : base(t) { Add(this, t, names); }
			public OldGenerated(int rules, Type t, params string[] names) : base(new[] { t }, 0, "") { Add(this, t, names); }

			internal static void Add(Interop.BasicDescriptors.DispatchingUserDataDescriptor d, Type t, string[] names)
			{
				foreach (string name in names)
					foreach (System.Reflection.MethodInfo m in t.GetMethods().Where(m => m.Name == name))
						d.AddMember(name, new MethodMemberDescriptor(m, InteropAccessMode.Reflection));
			}
		}

		class OldHardwired : Interop.StandardDescriptors.HardwiredDescriptors.HardwiredUserDataDescriptor
		{
			public OldHardwired(Type t, params string[] names) : base(t) { OldGenerated.Add(this, t, names); }
		}

		public class Old
		{
			[MoonSharpHidden] public int Secret { get; set; }
			[MoonSharpHidden] public virtual int Base { get { return 1; } }
			[MoonSharpHidden] public string this[int i] { get { return "hidden"; } }
			public string this[string s] { get { return "shown"; } }
			public int Shown { get; set; }
			public int Half { get; [MoonSharpHidden] set; }
			[MoonSharpHidden] public int Open { [MoonSharpVisible(true)] get; set; }
		}

		public class NewOld : Old { public new int Secret { get; set; } public override int Base { get { return 2; } } }

		public class OldUnit : UnityEngine.MonoBehaviour { }

		[MoonSharpShowMember("SendMessage")]
		public class OldTalker : UnityEngine.MonoBehaviour { }

		[MoonSharpHideMember("Named")]
		public class OldBase
		{
			public int Named { get; set; }
			[MoonSharpHidden] public event EventHandler Rang;
			[MoonSharpHidden] public string this[int i] { get { return "hidden"; } }
			private string this[string s] { get { return "private"; } }
			public void Ring() { Rang(this, EventArgs.Empty); }
		}

		public class OldDerived : OldBase { }

		[Test]
		public void SandboxBindings_AnOldBindingThatShowsAHiddenMethodIsRefused()
		{
			using (new RegistrySnapshot(typeof(Old), typeof(NewOld), typeof(OldUnit), typeof(OldTalker), typeof(OldBase), typeof(OldDerived)))
			{
				var refused = new Dictionary<IUserDataDescriptor, string>
				{
					{ new OldGenerated(typeof(Old), "get_Shown", "get_Secret", "set_Secret"), "get_Secret, set_Secret" },
					{ new OldHardwired(typeof(Old), "get_Secret"), "get_Secret" },
					{ new OldGenerated(typeof(Old), "get_Item"), "get_Item" },
					{ new OldGenerated(typeof(NewOld), "get_Base"), "get_Base" },
					{ new OldHardwired(typeof(OldUnit), "SendMessage"), "SendMessage" },
					{ new OldGenerated(typeof(OldDerived), "get_Named"), "get_Named" },
					{ new OldGenerated(typeof(OldBase), "get_Item"), "get_Item" },
					{ new OldHardwired(typeof(OldBase), "add_Rang"), "add_Rang" },
				};

				foreach (var pair in refused)
				{
					StringAssert.Contains(pair.Key.Type.FullName + " was made by an older MoonSharp and shows scripts what is hidden: " + pair.Value + ". Make it again",
						Assert.Throws<InvalidOperationException>(() => UserData.RegisterType(pair.Key)).Message);
					Assert.IsFalse(UserData.IsTypeRegistered(pair.Key.Type));
				}

				// The indexer with a string, which is not hidden, without the one with a number, which is.
				var visible = new OldGenerated(typeof(Old));
				visible.AddMember("get_Item", new MethodMemberDescriptor(typeof(Old).GetMethod("get_Item", new[] { typeof(string) }), InteropAccessMode.Reflection));

				// Nothing hidden in it, or hidden by whoever says that they know.
				foreach (IUserDataDescriptor fine in new IUserDataDescriptor[] { new OldGenerated(typeof(Old), "get_Shown", "set_Shown", "get_Half", "get_Open"), new OldHardwired(typeof(Old), "ToString"),
					new OldGenerated(1, typeof(Old), "get_Secret"), new OldHardwired(typeof(OldUnit), "GetComponent", "CancelInvoke"),
					new OldGenerated(typeof(OldTalker), "SendMessage"), visible })
				{
					Assert.AreSame(fine, UserData.RegisterType(fine));
					UserData.UnregisterType(fine.Type);
				}
			}
		}

		[Test]
		public void SandboxBindings_TheLibraryRaisesOnlyErrorsOfLua()
		{
			InEveryMode(mode => Assert.AreEqual("", string.Join("\n", SandboxCrawler.Misuse(() => Script.CreateSandboxed(), 3000).Take(5).ToArray()), mode));
		}
	}
}
#endif
