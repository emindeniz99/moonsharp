#if !UNITY_5_3_OR_NEWER
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MoonSharp.Generated;
using MoonSharp.Interpreter.Interop;
using MoonSharp.Interpreter.Interop.BasicDescriptors;
using NUnit.Framework;

[assembly: MoonSharp.Interpreter.MoonSharpUserDataTypes(typeof(UnityEngine.GameObject), typeof(UnityEngine.Component), typeof(UnityEngine.Object), typeof(UnityEngine.MonoBehaviour), typeof(UnityEngine.Animator),
	typeof(Godot.Tween), typeof(Godot.MultiplayerApi), typeof(Godot.ClassDB))]
[assembly: MoonSharp.Interpreter.MoonSharpShowMember(typeof(UnityEngine.Animator), "SendMessage")]
[assembly: MoonSharp.Interpreter.MoonSharpShowMember(typeof(UnityEngine.Animator), "Instantiate")]

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// A type that derives from an engine's class does not show scripts what reaches C# by a name in text, nor the static
	/// members of the engine's classes, in every way to bind.
	/// </summary>
	[TestFixture]
	public class EngineMembersTests
	{
		public class Unit : UnityEngine.MonoBehaviour
		{
			public static int Units() { return 3; }
			public int Secrets;
			private void Secret() { Secrets++; }
		}

		[MoonSharpUserData]
		public class Hero : Unit
		{
			public int Hp { get { return 100; } }
			public string Say(string s) { return s; }
		}

		[MoonSharpUserData, MoonSharpShowMember("SendMessage"), MoonSharpShowMember("Destroy"), MoonSharpShowMember("Count"), MoonSharpShowMember("Invoke"), MoonSharpHideMember("Invoke")]
		public class Marked : Unit { }

		[MoonSharpUserData]
		public class HeirOfMarked : Marked { }

		// Its own members of these names are its own.
		[MoonSharpUserData]
		public class Own : UnityEngine.MonoBehaviour
		{
			public string SendMessage(int channel) { return "channel " + channel; }
			public new string Invoke(string what, float time) { return "own " + what; }
			public static new string Destroy(UnityEngine.Object o) { return "own destroy"; }
		}

		[MoonSharpUserData]
		public class NamedEvent : UnityEngine.Events.UnityEvent<string> { }

		[MoonSharpUserData]
		public class Mob : Godot.Node { public int Speed { get { return 9; } } }

		[MoonSharpUserData]
		public class OldMob : Godot.Object { }

		[MoonSharpUserData]
		public class Letter : UnityEngineering.Component { }

		public class HeirOfAnimator : UnityEngine.Animator { }

		static readonly Type[] s_Types = { typeof(Hero), typeof(Marked), typeof(HeirOfMarked), typeof(Own), typeof(NamedEvent), typeof(Mob), typeof(OldMob), typeof(Letter) };

		static readonly InteropAccessMode?[] s_Modes = { InteropAccessMode.Reflection, InteropAccessMode.LazyOptimized, InteropAccessMode.Preoptimized,
			InteropAccessMode.BackgroundOptimized, InteropAccessMode.Hardwired, null };

		// Null for the generated descriptors.
		static void InEveryMode(Action<string, Script> test, params Type[] engine)
		{
			foreach (InteropAccessMode? mode in s_Modes)
			{
				using (new RegistrySnapshot(s_Types.Concat(engine).ToArray()))
				{
					foreach (Type t in s_Types)
					{
						if (mode.HasValue)
							UserData.RegisterType(t, mode.Value);
						else
							UserData.RegisterType(GeneratedUserData.CreateDescriptor(t));
					}

					foreach (Type t in engine)
					{
						if (mode.HasValue || t == typeof(HeirOfAnimator))
							UserData.RegisterType(t, mode ?? InteropAccessMode.Default);
						else
							UserData.RegisterType(GeneratedUserData.CreateDescriptor(t));
					}

					Script script = new Script();

					foreach (Type t in s_Types.Concat(engine))
					{
						if (!t.IsAbstract)
							script.Globals[t.Name.ToLowerInvariant()] = Activator.CreateInstance(t);

						script.Globals[t.Name] = UserData.CreateStatic(t);
					}

					test((mode.HasValue ? mode.Value.ToString() : "generated") + ": ", script);
				}
			}
		}

		static string ErrorOf(Script script, string code)
		{
			try
			{
				script.DoString(code);
			}
			catch (ScriptRuntimeException ex)
			{
				return ex.Message;
			}

			return "no error";
		}

		static string MembersOf(Type type)
		{
			return string.Join(" ", ((DispatchingUserDataDescriptor)UserData.GetDescriptorForType(type, false)).MemberNames.OrderBy(n => n, StringComparer.Ordinal).ToArray());
		}

		[Test]
		public void EngineMembers_AScriptCannotCallByName()
		{
			InEveryMode((mode, script) =>
			{
				foreach (string call in new[] { "hero:SendMessage('Secret')", "hero:SendMessage('Secret', 1)", "hero:SendMessageUpwards('Secret')", "hero:BroadcastMessage('Secret')",
					"hero:Invoke('Secret', 0)", "hero:InvokeRepeating('Secret', 0, 1)", "hero:StartCoroutine('Secret')", "hero:StartCoroutine('Secret', 1)", "hero:sendMessage('Secret')",
					"hero.Destroy(hero)", "Hero.Destroy(hero)", "Hero.Instantiate(hero)", "return Hero.Count", "return Hero.get_Count()", "return Hero.print", "Hero.Loaded.add(function() end)",
					"mob:Call('Secret')", "mob:Set('Speed', 1)", "mob:RpcId(1, 'Secret')", "mob:rpc_id(1, 'Secret')", "mob:Rpc(nil)", "mob:PropagateCall(nil)", "mob:Connect('s', mob, 'Secret')",
					"oldmob:Call('Secret')", "oldmob:Connect('s', oldmob, 'Secret')", "Mob.IsInstanceValid(mob)" })
					Assert.AreNotEqual("no error", ErrorOf(script, call), mode + call);

				Assert.AreEqual(0, ((Hero)script.Globals["hero"]).Secrets, mode);
				Assert.AreEqual("", ((Mob)script.Globals["mob"]).Called, mode);
				Assert.AreEqual("", ((OldMob)script.Globals["oldmob"]).Called, mode);
			});

			Assert.AreEqual(0, UnityEngine.Object.Destroyed);
		}

		[Test]
		public void EngineMembers_TheOthersStay()
		{
			InEveryMode((mode, script) =>
			{
				Assert.AreEqual("100 orc Player true true 7 3 started orc! hi true", script.DoString(@"
					hero.name = 'orc' hero.enabled = true
					hero:CancelInvoke('x') hero:CancelInvoke() hero:StopCoroutine('y')
					return table.concat({ hero.Hp, hero.name, hero.tag, tostring(hero.enabled), tostring(hero:CompareTag('Player')), hero:GetInstanceID(), Hero.Units(),
						hero:StartCoroutine(nil), hero + '!', hero:Say('hi'), tostring(hero.transform == hero) }, ' ')").String, mode);
				Assert.AreEqual("x all y ", ((Hero)script.Globals["hero"]).Stopped, mode);
				Assert.AreEqual("9 Node", script.DoString("return mob.Speed .. ' ' .. mob:GetClass()").String, mode);
				Assert.AreEqual("text", script.DoString("namedevent:Invoke('text') return namedevent.Last").String, mode);
				Assert.AreEqual("sent x42", script.DoString("return letter:SendMessage('x') .. Letter.Answer()").String, mode);
			});
		}

		[Test]
		public void EngineMembers_WhatATypeDeclaresOrMarksIsShown()
		{
			InEveryMode((mode, script) =>
			{
				Assert.AreEqual("channel 4 own x own destroy", script.DoString("return own:SendMessage(4) .. ' ' .. own:Invoke('x', 0) .. ' ' .. Own.Destroy(own)").String, mode);

				foreach (string name in new[] { "marked", "heirofmarked" })
				{
					script.DoString(name + ":SendMessage('Secret') " + name + ":SendMessage('Secret', 1)");
					Assert.AreEqual(2, ((Marked)script.Globals[name]).Secrets, mode + name);
					Assert.AreEqual(DataType.Number, script.DoString("return " + name + ".Count").Type, mode + name);
					// [MoonSharpHideMember] wins, and a mark is for one name.
					Assert.AreNotEqual("no error", ErrorOf(script, name + ":Invoke('Secret', 0)"), mode + name);
					Assert.AreNotEqual("no error", ErrorOf(script, name + ":BroadcastMessage('Secret')"), mode + name);
				}
			});
		}

		[Test]
		public void EngineMembers_AnEngineClassShowsWhatItDeclares()
		{
			InEveryMode((mode, script) =>
			{
				StringAssert.Contains(" GetComponent ", MembersOf(typeof(UnityEngine.Component)), mode);
				StringAssert.DoesNotContain("SendMessage", MembersOf(typeof(UnityEngine.Component)), mode);
				StringAssert.DoesNotContain("Destroy", MembersOf(typeof(UnityEngine.Component)), mode);
				StringAssert.Contains("Destroy ", MembersOf(typeof(UnityEngine.Object)), mode);
				// Its own, and not those of Component.
				StringAssert.Contains("CancelInvoke ", MembersOf(typeof(UnityEngine.MonoBehaviour)), mode);
				StringAssert.DoesNotContain(" Invoke ", MembersOf(typeof(UnityEngine.MonoBehaviour)), mode);
				StringAssert.DoesNotContain("SendMessage", MembersOf(typeof(UnityEngine.MonoBehaviour)), mode);
				// A hero stays a hero.
				StringAssert.DoesNotContain("SendMessage", MembersOf(typeof(Hero)), mode);
			}, typeof(UnityEngine.Component), typeof(UnityEngine.Object), typeof(UnityEngine.MonoBehaviour));
		}

		[Test]
		public void EngineMembers_AGameObjectSendsNothing()
		{
			InEveryMode((mode, script) =>
			{
				foreach (string call in new[] { "gameobject:SendMessage('Secret')", "gameobject:SendMessage('Secret', 1)", "gameobject:SendMessageUpwards('Secret')",
					"gameobject:BroadcastMessage('Secret')", "gameobject.SendMessage(gameobject, 'Secret')", "GameObject.Destroy(gameobject)" })
					Assert.AreNotEqual("no error", ErrorOf(script, call), mode + call);

				Assert.AreEqual("", ((UnityEngine.GameObject)script.Globals["gameobject"]).Sent, mode);
				// Its own static members came with the registration.
				Assert.AreEqual("orc", script.DoString("return GameObject.Find('orc').name").String, mode);
				StringAssert.EndsWith("SendMessage is a method of UnityEngine.GameObject that reaches C# by a name in text. "
					+ "[assembly: MoonSharpShowMember(typeof(GameObject), \"SendMessage\")] in C# shows it to scripts", ErrorOf(script, "gameobject:SendMessage('Secret')"), mode);
			}, typeof(UnityEngine.GameObject));
		}

		// Checked against GodotSharp 4.6.0: what a node gives out, and what calls C# by a name on another object.
		[Test]
		public void EngineMembers_WhatANodeGivesOutReachesNothingByName()
		{
			InEveryMode((mode, script) =>
			{
				Godot.Tween.Reached = 0;
				script.Globals["ClassDB"] = UserData.CreateStatic(typeof(Godot.ClassDB));

				foreach (string call in new[] { "mob:CreateTween():TweenProperty(mob, 'Secret', 1, 0)", "mob.Multiplayer:Rpc(1, mob, nil)", "ClassDB.ClassCallStatic(nil, nil)", "mob:CreateTween():Call('Secret')" })
					Assert.AreNotEqual("no error", ErrorOf(script, call), mode + call);

				Assert.AreEqual(0, Godot.Tween.Reached, mode);
				Assert.AreEqual("waits 1 true", script.DoString("return mob:CreateTween():TweenInterval(1) .. ' ' .. mob.Multiplayer:GetUniqueId() .. ' ' .. tostring(ClassDB.ClassExists('x'))").String, mode);
			}, typeof(Godot.Tween), typeof(Godot.MultiplayerApi), typeof(Godot.ClassDB));
		}

		// The policy for hosts that trust their scripts registers what a script meets, but not this.
		[Test]
		public void EngineMembers_AutomaticRegistrationShowsNoMore()
		{
			using (new RegistrySnapshot(typeof(Hero), typeof(Mob), typeof(Godot.SceneTree), typeof(UnityEngine.GameObject)))
			{
				UserData.RegistrationPolicy = InteropRegistrationPolicy.Automatic;
				Script script = new Script();
				script.Globals["gameobject"] = new UnityEngine.GameObject();
				script.Globals["mob"] = new Mob();
				Assert.AreEqual("5", script.DoString("return tostring(mob:GetTree():GetNodeCount())").String);
				Assert.AreNotEqual("no error", ErrorOf(script, "gameobject:SendMessage('Secret')"));
				Assert.AreNotEqual("no error", ErrorOf(script, "mob:GetTree():CallGroup('g', 'Secret')"));
				Assert.AreEqual(0, Godot.SceneTree.Calls);
			}
		}

		[Test]
		public void EngineMembers_TheAssemblyShowsAMemberOfAClassOfTheEngine()
		{
			InEveryMode((mode, script) =>
			{
				foreach (string name in new[] { "animator", "heirofanimator" })
				{
					// Unity's class has no private methods for scripts, but the stand-in shows what is called.
					script.DoString(name + ":SendMessage('Secret') " + name + ":SendMessage('Secret', 1) " + name + ".Instantiate(" + name + ")");
					Assert.AreEqual(2, ((UnityEngine.Animator)script.Globals[name]).Secrets, mode + name);
					Assert.AreNotEqual("no error", ErrorOf(script, name + ":BroadcastMessage('Secret')"), mode + name);
				}
			}, typeof(UnityEngine.Animator), typeof(HeirOfAnimator));
		}

		[Test]
		public void EngineMembers_ShowMemberInCode()
		{
			InEveryMode((mode, script) =>
			{
				for (int twice = 0; twice < 2; twice++)
				{
					UserData.ShowMember(typeof(UnityEngine.GameObject), "SendMessage");
					UserData.ShowMember(typeof(Hero), "StartCoroutine");
					UserData.ShowMember(typeof(Hero), "Count");
					UserData.ShowMember(typeof(Hero), "print");
					UserData.ShowMember(typeof(Hero), "Loaded");
					UserData.ShowMember(typeof(Hero), "name");
				}

				Assert.AreEqual("by name by name started 0 0 nil", script.DoString(@"
					gameobject:SendMessage('a') gameobject:SendMessage('b', 1)
					Hero.Loaded.add(function() end)
					return hero:StartCoroutine('Secret') .. ' ' .. hero:StartCoroutine('Secret', 1) .. ' ' .. hero:StartCoroutine(nil) .. ' ' .. Hero.Count .. ' ' .. Hero.print .. ' ' .. tostring(hero.name)").String, mode);
				Assert.AreEqual("ab1", ((UnityEngine.GameObject)script.Globals["gameobject"]).Sent, mode);
				Assert.AreEqual(2, ((Hero)script.Globals["hero"]).Secrets, mode);
				Assert.AreNotEqual("no error", ErrorOf(script, "gameobject:BroadcastMessage('Secret')"), mode);

				var overloads = (OverloadedMethodMemberDescriptor)((DispatchingUserDataDescriptor)UserData.GetDescriptorForType(typeof(Hero), false)).FindMember("StartCoroutine");
				Assert.AreEqual(3, overloads.Overloads.Length, mode);
			}, typeof(UnityEngine.GameObject));

			Assert.Throws<ArgumentException>(() => UserData.ShowMember(typeof(UnityEngine.GameObject), "SendMessage"));

			using (new RegistrySnapshot(typeof(Hero)))
			{
				UserData.RegisterType<Hero>();
				Assert.Throws<ArgumentException>(() => UserData.ShowMember(typeof(Hero), "Nothing"));
			}
		}

		[Test]
		public void EngineMembers_EveryWayToBindShowsTheSame()
		{
			var seen = new List<string>();
			Type[] engine = { typeof(UnityEngine.GameObject), typeof(UnityEngine.Component), typeof(UnityEngine.Object), typeof(UnityEngine.MonoBehaviour), typeof(UnityEngine.Animator) };
			InEveryMode((mode, script) => seen.Add(string.Join("\n", s_Types.Concat(engine).Select(t => t.Name + ": " + MembersOf(t)).ToArray())), engine);

			foreach (string members in seen)
				Assert.AreEqual(seen[0], members);
		}

		[Test]
		public void EngineMembers_TheErrorSaysWhy()
		{
			InEveryMode((mode, script) =>
			{
				StringAssert.EndsWith("cannot access field SendMessage of userdata<" + UserData.GetDescriptorForType<Hero>(false).Name + ">: SendMessage is a method of UnityEngine.Component "
					+ "that reaches C# by a name in text. [assembly: MoonSharpShowMember(typeof(Hero), \"SendMessage\")] in C# shows it to scripts", ErrorOf(script, "hero:SendMessage('Secret')"), mode);
				StringAssert.Contains("destroy of userdata", ErrorOf(script, "hero.destroy(hero)"), mode);
				StringAssert.EndsWith("Destroy is a static member of UnityEngine.Object, and scripts see those only on UnityEngine.Object itself. Register it, or put "
					+ "[MoonSharpShowMember(\"Destroy\")] on the class", ErrorOf(script, "hero.destroy(hero)"), mode);
				StringAssert.EndsWith("it has no public member of that name", ErrorOf(script, "return hero.Mana"), mode);
				StringAssert.EndsWith("it has no public member of that name", ErrorOf(script, "return hero.Call"), mode);
			});
		}

		// With the folder of Unity's managed assemblies in MOONSHARP_UNITY_ASSEMBLIES, as Editor/Data/Managed/UnityEngine.
		// It reads names and signatures: an engine method with a text parameter that this list does not know fails here.
		[Test]
		public void EngineMembers_NoOtherMethodOfUnityTakesAName()
		{
			string folder = Environment.GetEnvironmentVariable("MOONSHARP_UNITY_ASSEMBLIES");

			if (string.IsNullOrEmpty(folder))
				return;

			string[] harmless = { "CompareTag", "GetComponent", "CancelInvoke", "IsInvoking", "StopCoroutine", "set_name", "set_tag", "AddComponent" };
			Assembly core = Assembly.LoadFrom(Path.Combine(folder, "UnityEngine.CoreModule.dll"));
			Type[] classes = new[] { "Object", "GameObject", "Component", "Behaviour", "MonoBehaviour", "ScriptableObject", "StateMachineBehaviour" }
				.Select(n => core.GetType("UnityEngine." + n)).Where(t => t != null).ToArray();
			Assert.GreaterOrEqual(classes.Length, 5);
			int hidden = 0;

			foreach (Type type in classes)
				foreach (MethodInfo method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
				{
					ParameterInfo[] parameters = method.GetParameters();

					if (parameters.Length == 0 || !parameters.Any(p => p.ParameterType == typeof(string)))
						continue;

					if (EngineMemberNames(type.FullName, method.Name))
						hidden++;
					else
						Assert.IsTrue(harmless.Contains(method.Name), type.FullName + "." + method);
				}

			Assert.GreaterOrEqual(hidden, 8);
		}

		static bool EngineMemberNames(string declaring, string method)
		{
			return (bool)typeof(Script).Assembly.GetType("MoonSharp.Interpreter.Interop.EngineMemberNames")
				.GetMethod("ReachesByName", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { declaring, method });
		}
	}
}
#endif
