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
		public static bool IsInstanceValid(GodotObject o) { return o != null; }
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
		public class Mob : Godot.GodotObject { public int Speed { get { return 9; } } }

		[MoonSharpUserData]
		public class Letter : UnityEngineering.Component { }

		static readonly Type[] s_Types = { typeof(Hero), typeof(Marked), typeof(HeirOfMarked), typeof(Own), typeof(NamedEvent), typeof(Mob), typeof(Letter) };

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
						UserData.RegisterType(t, mode ?? InteropAccessMode.Default);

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
					"hero.Destroy(hero)", "Hero.Destroy(hero)", "Hero.Instantiate(hero)", "return Hero.Count", "return Hero.get_Count()", "return Hero.print", "Hero.Loaded.add(print)",
					"mob:Call('Secret')", "mob:Set('Speed', 1)", "Mob.IsInstanceValid(mob)" })
					Assert.AreNotEqual("no error", ErrorOf(script, call), mode + call);

				Assert.AreEqual(0, ((Hero)script.Globals["hero"]).Secrets, mode);
				Assert.AreEqual("", ((Mob)script.Globals["mob"]).Called, mode);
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
				StringAssert.Contains(" SendMessage ", MembersOf(typeof(UnityEngine.Component)), mode);
				StringAssert.DoesNotContain("Destroy", MembersOf(typeof(UnityEngine.Component)), mode);
				StringAssert.Contains("Destroy ", MembersOf(typeof(UnityEngine.Object)), mode);
				// Its own, and not those of Component.
				StringAssert.Contains(" Invoke ", MembersOf(typeof(UnityEngine.MonoBehaviour)), mode);
				StringAssert.DoesNotContain("SendMessage", MembersOf(typeof(UnityEngine.MonoBehaviour)), mode);
				// A hero stays a hero.
				StringAssert.DoesNotContain("SendMessage", MembersOf(typeof(Hero)), mode);
			}, typeof(UnityEngine.Component), typeof(UnityEngine.Object), typeof(UnityEngine.MonoBehaviour));
		}

		[Test]
		public void EngineMembers_EveryWayToBindShowsTheSame()
		{
			var seen = new List<string>();
			InEveryMode((mode, script) => seen.Add(string.Join("\n", s_Types.Select(t => t.Name + ": " + MembersOf(t)).ToArray())));

			foreach (string members in seen)
				Assert.AreEqual(seen[0], members);
		}

		[Test]
		public void EngineMembers_TheErrorSaysWhy()
		{
			InEveryMode((mode, script) =>
			{
				StringAssert.EndsWith("cannot access field SendMessage of userdata<" + UserData.GetDescriptorForType<Hero>(false).Name + ">: SendMessage is a method of UnityEngine.Component "
					+ "that reaches C# by a name in text. [MoonSharpShowMember(\"SendMessage\")] on the class shows it to scripts", ErrorOf(script, "hero:SendMessage('Secret')"), mode);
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

			string[] harmless = { "CompareTag", "GetComponent", "CancelInvoke", "IsInvoking", "StopCoroutine", "set_name", "set_tag" };
			Assembly core = Assembly.LoadFrom(Path.Combine(folder, "UnityEngine.CoreModule.dll"));
			Type[] classes = new[] { "Object", "Component", "Behaviour", "MonoBehaviour", "ScriptableObject", "StateMachineBehaviour" }
				.Select(n => core.GetType("UnityEngine." + n)).Where(t => t != null).ToArray();
			Assert.GreaterOrEqual(classes.Length, 5);
			int hidden = 0;

			foreach (Type type in classes)
				foreach (MethodInfo method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
				{
					ParameterInfo[] parameters = method.GetParameters();

					if (parameters.Length == 0 || !parameters.Any(p => p.ParameterType == typeof(string)))
						continue;

					if (EngineMemberNames(type.FullName, method.Name, parameters[0].ParameterType.FullName))
						hidden++;
					else
						Assert.IsTrue(harmless.Contains(method.Name), type.FullName + "." + method);
				}

			Assert.GreaterOrEqual(hidden, 8);
		}

		static bool EngineMemberNames(string declaring, string method, string parameter)
		{
			return (bool)typeof(Script).Assembly.GetType("MoonSharp.Interpreter.Interop.EngineMemberNames")
				.GetMethod("ReachesByName", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { declaring, method, parameter });
		}
	}
}
#endif
