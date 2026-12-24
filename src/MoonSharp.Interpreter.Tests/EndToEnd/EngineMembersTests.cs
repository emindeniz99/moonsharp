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

[assembly: MoonSharp.Interpreter.MoonSharpUserDataTypes(typeof(UnityEngine.GameObject), typeof(UnityEngine.Component), typeof(UnityEngine.Object), typeof(UnityEngine.MonoBehaviour), typeof(UnityEngine.Animator))]
[assembly: MoonSharp.Interpreter.MoonSharpShowMember(typeof(UnityEngine.Animator), "SendMessage")]
[assembly: MoonSharp.Interpreter.MoonSharpShowMember(typeof(UnityEngine.Animator), "Instantiate")]

// Stand-ins with the names and signatures of the engines' classes.
namespace UnityEngine
{
	public class Object
	{
		public string name { get; set; }
		public int GetInstanceID() { return 7; }
		public static int Destroyed;
		public static void Destroy(Object o) { Destroyed++; }
		public static Object Instantiate(Object o) { return o; }
		public static bool operator true(Object o) { return o != null; }
		public static bool operator false(Object o) { return o == null; }
		public static string operator +(Object o, string s) { return o.name + s; }
	}

	public class Component : Object
	{
		public string tag { get { return "Player"; } }
		public Component transform { get { return this; } }
		public Component GetComponent(string type) { return this; }
		public bool CompareTag(string tag) { return tag == this.tag; }
		public void SendMessage(string method) { Call(method); }
		public void SendMessage(string method, object value) { Call(method); }
		public void SendMessageUpwards(string method) { Call(method); }
		public void BroadcastMessage(string method) { Call(method); }

		protected void Call(string method)
		{
			System.Reflection.MethodInfo found = null;

			// Private methods too, also those of base classes, as Unity does.
			for (System.Type t = GetType(); t != null && found == null; t = t.BaseType)
				found = t.GetMethod(method, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

			found.Invoke(this, null);
		}
	}

	public sealed class GameObject : Object
	{
		public string Sent = "";
		public void SendMessage(string method) { Sent += method; }
		public void SendMessage(string method, object value) { Sent += method + value; }
		public void SendMessageUpwards(string method) { Sent += method; }
		public void BroadcastMessage(string method) { Sent += method; }
		public Component GetComponent(string type) { return null; }
		public static GameObject Find(string name) { return new GameObject { name = name }; }
	}

	// The assembly shows two of its members.
	public class Animator : Component
	{
		public int Secrets;
		private void Secret() { Secrets++; }
	}

	public class MonoBehaviour : Component
	{
		public bool enabled { get; set; }
		public static int print;
		public static int Count { get; set; }
		public static event System.Action Loaded { add { } remove { } }
		public string Stopped = "";
		public void Invoke(string method, float time) { Call(method); }
		public void InvokeRepeating(string method, float time, float rate) { Call(method); }
		public void CancelInvoke() { Stopped += "all "; }
		public void CancelInvoke(string method) { Stopped += method + " "; }
		public string StartCoroutine(System.Collections.IEnumerator routine) { return "started"; }
		public string StartCoroutine(string method) { Call(method); return "by name"; }
		public string StartCoroutine(string method, object value) { Call(method); return "by name"; }
		public void StopCoroutine(string method) { Stopped += method + " "; }
	}
}

namespace UnityEngine.Events
{
	public class UnityEvent<T>
	{
		public T Last;
		public void Invoke(T value) { Last = value; }
	}
}

namespace Godot
{
	public class GodotObject
	{
		public string Called = "";
		public void Call(string method, params object[] args) { Called += method; }
		public void Set(string property, object value) { Called += property; }
		public string GetClass() { return "Node"; }
		public void Connect(string signal, GodotObject target, string method) { Called += method; }
		public static bool IsInstanceValid(GodotObject o) { return o != null; }
	}

	public class StringName
	{
		public static implicit operator StringName(string s) { return new StringName(); }
	}

	public class Node : GodotObject
	{
		public void RpcId(long peer, string method, params object[] args) { Called += method; }
		public void Rpc(in StringName method) { Called += "rpc"; }
		public void PropagateCall(StringName method) { Called += "propagate"; }
		public SceneTree GetTree() { return new SceneTree(); }
	}

	public class SceneTree : GodotObject
	{
		public static int Calls;
		public void CallGroup(string group, string method) { Calls++; }
		public int GetNodeCount() { return 5; }
	}

	// Godot 3
	public class Object
	{
		public string Called = "";
		public void Call(string method, params object[] args) { Called += method; }
		public void Connect(string signal, Object target, string method) { Called += method; }
	}
}

namespace UnityEngineering
{
	public class Component
	{
		public static int Answer() { return 42; }
		public string SendMessage(string text) { return "sent " + text; }
	}
}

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
