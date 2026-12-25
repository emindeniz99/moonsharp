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

		[Test]
		public void SandboxBindings_TheLibraryRaisesOnlyErrorsOfLua()
		{
			InEveryMode(mode => Assert.AreEqual("", string.Join("\n", SandboxCrawler.Misuse(() => Script.CreateSandboxed(), 3000).Take(5).ToArray()), mode));
		}
	}
}
#endif
