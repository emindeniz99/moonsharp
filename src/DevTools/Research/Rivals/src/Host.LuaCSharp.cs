// Lua-CSharp, as its README shows: [LuaObject] with its source generator, the stack API for calls without an array.
// Its ValueTasks complete at once here; Done says so if one does not.
using System;
using System.Threading.Tasks;
using Lua;
using Lua.Standard;

namespace Game
{
	// A class around the struct's fields, as the README's LuaVector3: [LuaObject] is only for classes.
	[LuaObject]
	public partial class Vec
	{
		[LuaMember("x")] public float x { get; set; }
		[LuaMember("y")] public float y { get; set; }
		[LuaMember("z")] public float z { get; set; }
	}

	[LuaObject]
	public partial class Unit
	{
		[LuaMember("Hp")] public int Hp { get; set; }
		[LuaMember("Add")] public int Add(int a, int b) { return a + b; }
		[LuaMember("Say")] public string Say(string text) { return text; }
		[LuaMember("Move")] public Vec Move(Vec by) { return new Vec { x = by.x + 1, y = by.y, z = by.z }; }
	}
}

sealed class Host
{
	readonly LuaState m_State;
	readonly Game.Unit m_Unit = new Game.Unit();
	LuaValue m_Add, m_Hp, m_Text;
	LuaTable m_Table;

	public Host(string lua)
	{
		if (lua != null && lua != "52") throw new InvalidOperationException("Lua-CSharp has only Lua 5.2");
		m_State = LuaState.Create();
		m_State.OpenStandardLibraries();
	}

	static T Done<T>(ValueTask<T> task)
	{
		if (!task.IsCompleted) throw new InvalidOperationException("the task did not complete at once");
		return task.GetAwaiter().GetResult();
	}

	public void Function(string name, Func<double, double> f)
	{
		m_State.Environment[name] = new LuaFunction(name, (context, ct) =>
			new ValueTask<int>(context.Return(f(context.ArgumentCount > 0 ? context.GetArgument<double>(0) : 0))));
	}

	public void Run(string code, string chunk) { Done(m_State.DoStringAsync(code, chunk)); }

	public void SetupObjects()
	{
		m_State.Environment["u"] = m_Unit;
		m_State.Environment["v"] = new Game.Vec { x = 1, y = 2, z = 3 };
	}

	public void FindFunctions()
	{
		m_Add = m_State.Environment["add"];
		m_Hp = m_State.Environment["hp"];
		m_Text = m_State.Environment["text"];
		m_Table = m_State.Environment["t"].Read<LuaTable>();
	}

	public Action<int> Loop(string name)
	{
		LuaValue f = m_State.Environment[name];
		return n =>
		{
			int start = m_State.Stack.Count;
			m_State.Push(f);
			m_State.Push(n);
			int count = Done(m_State.CallAsync(start, start));
			using (m_State.ReadStack(count)) { }
		};
	}

	public void CallNumbers(int n)
	{
		for (int i = 0; i < n; i++)
		{
			int start = m_State.Stack.Count;
			m_State.Push(m_Add);
			m_State.Push(i);
			m_State.Push(2);
			int count = Done(m_State.CallAsync(start, start));
			using (var results = m_State.ReadStack(count))
				if (results[0].Read<int>() != i + 2) throw new Exception();
		}
	}

	public void CallObject(int n)
	{
		for (int i = 0; i < n; i++)
		{
			int start = m_State.Stack.Count;
			m_State.Push(m_Hp);
			m_State.Push(m_Unit);
			int count = Done(m_State.CallAsync(start, start));
			using (var results = m_State.ReadStack(count))
				if (results[0].Read<int>() != 5) throw new Exception();
		}
	}

	public void CallString(int n)
	{
		for (int i = 0; i < n; i++)
		{
			int start = m_State.Stack.Count;
			m_State.Push(m_Text);
			m_State.Push("hello world");
			int count = Done(m_State.CallAsync(start, start));
			using (var results = m_State.ReadStack(count))
				if (results[0].Read<string>().Length != 11) throw new Exception();
		}
	}

	public void ReadField(int n) { for (int i = 0; i < n; i++) if (m_Table["x"].Read<int>() != 7) throw new Exception(); }

	// The README's first form: an array of arguments and one of results.
	public void MoreCalls(Action<string, Action<int>> time)
	{
		time("csharp_calls_numbers(array)", n =>
		{
			for (int i = 0; i < n; i++)
				if (Done(m_State.CallAsync(m_Add, new LuaValue[] { i, 2 }))[0].Read<int>() != i + 2) throw new Exception();
		});
	}
}
