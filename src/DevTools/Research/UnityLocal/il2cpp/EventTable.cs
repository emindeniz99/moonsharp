// What event handlers leave behind on IL2CPP (docs/research/2026-12-24-soak.md):
//   unity-il2cpp.sh DATA OUT il2cpp/EventTable.cs {events|table|none} COUNT LIVE
// events: COUNT objects get a Lua handler, 50 of them at a time, and half of them go without a remove.
// table: the same with a plain ConditionalWeakTable. none: no table, to see how the heap moves by itself. LIVE: how many other small objects the game holds.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop.BasicDescriptors;

public class Enemy
{
	public event EventHandler Died;

	public void Die()
	{
		if (Died != null)
			Died(this, EventArgs.Empty);
	}
}

static class Program
{
	static byte[] s_Garbage;
	static readonly ConditionalWeakTable<object, object> s_Table = new ConditionalWeakTable<object, object>();

	static void Main(string[] args)
	{
		int count = int.Parse(args[1]), every = count / 20;
		var random = new Random(1);
		var live = new object[int.Parse(args[2])];
		var recent = new Queue<object>();
		Action<object> add, forget = null;

		for (int i = 0; i < live.Length; i++)
			live[i] = new byte[random.Next(200)];

		if (args[0] == "events")
		{
			UserData.RegisterType<Enemy>();
			UserData.RegisterType<EventArgs>();
			var lua = new Script();
			lua.DoString(@"local died = 0
				function h() died = died + 1 end
				function watch(e) e.Died.add(h) e:Die() end
				function forget(e) e.Died.remove(h) end");
			add = o => lua.Call(lua.Globals.Get("watch"), o);
			forget = o => lua.Call(lua.Globals.Get("forget"), o);
		}
		else if (args[0] == "table")
		{
			add = o => s_Table.Add(o, o);
		}
		else
		{
			add = o => { };
		}

		Console.WriteLine("| Objects | Managed bytes | us per object | Full collection, ms | Slots or entries |");

		for (int done = 0; done < count; done += every)
		{
			Stopwatch watch = Stopwatch.StartNew();

			for (int i = 0; i < every; i++)
			{
				s_Garbage = new byte[random.Next(1000)];
				live[random.Next(live.Length)] = new byte[random.Next(200)];
				var o = new Enemy();
				add(o);
				recent.Enqueue(o);

				if (recent.Count > 50)
				{
					object old = recent.Dequeue();

					if (forget != null && i % 2 == 0)
						forget(old);
				}
			}

			watch.Stop();
			GC.Collect();
			GC.WaitForPendingFinalizers();
			Stopwatch collect = Stopwatch.StartNew();

			for (int i = 0; i < 10; i++)
				GC.Collect();

			Console.WriteLine("| {0:N0} | {1:N0} | {2:F1} | {3:F2} | {4:N0} |", done + every, GC.GetTotalMemory(true), watch.Elapsed.TotalMilliseconds * 1000 / every,
				collect.Elapsed.TotalMilliseconds / 10, forget == null ? Size(s_Table, "data") : Size(Handlers(), "m_Subscriptions"));
		}
	}

	static object Handlers()
	{
		var descriptor = (DispatchingUserDataDescriptor)UserData.GetDescriptorForType(typeof(Enemy), true);

		foreach (var member in descriptor.Members)
		{
			if (member.Key == "Died")
				return member.Value;
		}

		return null;
	}

	// The length of a private table; a build from before the fix has a table in the table.
	static int Size(object owner, string field)
	{
		object table = owner.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(owner);
		var collection = table as System.Collections.ICollection;
		return collection != null ? collection.Count : Size(table, "data");
	}
}
