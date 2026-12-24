// NovaSharp, as its docs/HostApi.md shows: LuaEngine, [LuaObject] with its source generator, LuaFunction.Call.
using System;
using NovaSharp;

namespace Game
{
	[LuaObject("vec")]
	public partial struct Vec
	{
		[LuaMember("x")] public float x;
		[LuaMember("y")] public float y;
		[LuaMember("z")] public float z;
	}

	[LuaObject("unit")]
	public sealed partial class Unit
	{
		[LuaMember("Hp")] public int Hp { get; set; }
		[LuaMember("Add")] public int Add(int a, int b) { return a + b; }
		[LuaMember("Say")] public string Say(string text) { return text; }
		[LuaMember("Move")] public Vec Move(Vec by) { return new Vec { x = by.x + 1, y = by.y, z = by.z }; }
	}
}

sealed class Host
{
	readonly LuaEngine m_Lua;
	readonly Game.Unit m_Unit = new Game.Unit();
	LuaFunction m_Add, m_Hp, m_Text;
	LuaTable m_Table;

	public Host(string lua)
	{
		var options = new LuaEngineOptions(LuaEngineOptions.Default) { Print = Console.WriteLine };
		if (lua != null) options.Version = (LuaVersion)int.Parse(lua);
		m_Lua = LuaEngine.Create(options);
	}

	public void Function(string name, Func<double, double> f)
	{
		m_Lua.Globals.Set(name, m_Lua.CreateCallback((context, args) => LuaValue.FromNumber(f(args.Length > 0 ? args[0].AsNumber() : 0)), name));
	}

	public void Run(string code, string chunk) { m_Lua.Run(code, chunk); }

	public void SetupObjects()
	{
		m_Lua.Globals.Set("u", m_Lua.CreateObject(m_Unit));
		m_Lua.Globals.Set("v", m_Lua.CreateObject(new Game.Vec { x = 1, y = 2, z = 3 }));
	}

	public void FindFunctions()
	{
		m_Add = m_Lua.Globals.Get("add").AsFunction();
		m_Hp = m_Lua.Globals.Get("hp").AsFunction();
		m_Text = m_Lua.Globals.Get("text").AsFunction();
		m_Table = m_Lua.Globals.Get("t").AsTable();
	}

	public Action<int> Loop(string name)
	{
		LuaFunction f = m_Lua.Globals.Get(name).AsFunction();
		return n => f.Call(LuaValue.FromInteger(n));
	}

	public void CallNumbers(int n)
	{
		for (int i = 0; i < n; i++)
			if ((int)m_Add.Call(LuaValue.FromInteger(i), LuaValue.FromInteger(2)).AsInteger() != i + 2) throw new Exception();
	}

	public void CallObject(int n)
	{
		for (int i = 0; i < n; i++)
			if ((int)m_Hp.Call(m_Lua.CreateObject(m_Unit)).AsInteger() != 5) throw new Exception();
	}

	public void CallString(int n)
	{
		for (int i = 0; i < n; i++)
			if (m_Text.Call(LuaValue.FromString("hello world")).AsString().Length != 11) throw new Exception();
	}

	public void ReadField(int n) { for (int i = 0; i < n; i++) if (m_Table.Get("x").AsNumber() != 7) throw new Exception(); }

	public void MoreCalls(Action<string, Action<int>> time) { }
}
