// The original MoonSharp, 2.0.0 or its master: as its tutorials show, UserData.RegisterType and Script.Call. It has no generated
// bindings; its access mode stays the default. ACCESS=Reflection (or another InteropAccessMode) changes it.
using System;
using MoonSharp.Interpreter;

namespace Game
{
	public struct Vec
	{
		public float x, y, z;
		public Vec(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
	}

	public class Unit
	{
		public int Hp { get; set; }
		public int Add(int a, int b) { return a + b; }
		public string Say(string text) { return text; }
		public Vec Move(Vec by) { return new Vec(by.x + 1, by.y, by.z); }
	}
}

sealed class Host
{
	readonly Script m_Script;
	readonly Game.Unit m_Unit = new Game.Unit();
	DynValue m_Add, m_Hp, m_Text;
	Table m_Table;
	static bool s_Started;

	public Host(string lua)
	{
		if (lua != null && lua != "52") throw new InvalidOperationException("the original MoonSharp has only Lua 5.2");
		if (!s_Started)
		{
			s_Started = true;
			if (Environment.GetEnvironmentVariable("ACCESS") is string mode)
				UserData.DefaultAccessMode = (InteropAccessMode)Enum.Parse(typeof(InteropAccessMode), mode);
			UserData.RegisterType<Game.Unit>();
			UserData.RegisterType<Game.Vec>();
			Script.DefaultOptions.DebugPrint = Console.WriteLine;
		}
		m_Script = new Script(CoreModules.Preset_Complete);
	}

	public void Function(string name, Func<double, double> f)
	{
		m_Script.Globals[name] = DynValue.NewCallback((context, args) => DynValue.NewNumber(f(args.Count > 0 ? args[0].Number : 0)), name);
	}

	public void Run(string code, string chunk) { m_Script.DoString(code, null, chunk); }

	public void SetupObjects()
	{
		m_Script.Globals["u"] = m_Unit;
		m_Script.Globals["v"] = new Game.Vec(1, 2, 3);
	}

	public void FindFunctions()
	{
		m_Add = m_Script.Globals.Get("add");
		m_Hp = m_Script.Globals.Get("hp");
		m_Text = m_Script.Globals.Get("text");
		m_Table = m_Script.Globals.Get("t").Table;
	}

	public Action<int> Loop(string name)
	{
		DynValue f = m_Script.Globals.Get(name);
		return n => m_Script.Call(f, n);
	}

	public void CallNumbers(int n) { for (int i = 0; i < n; i++) if ((int)m_Script.Call(m_Add, i, 2).Number != i + 2) throw new Exception(); }
	public void CallObject(int n) { for (int i = 0; i < n; i++) if ((int)m_Script.Call(m_Hp, m_Unit).Number != 5) throw new Exception(); }
	public void CallString(int n) { for (int i = 0; i < n; i++) if (m_Script.Call(m_Text, "hello world").String.Length != 11) throw new Exception(); }
	public void ReadField(int n) { for (int i = 0; i < n; i++) if ((int)m_Table.Get("x").Number != 7) throw new Exception(); }
	public void MoreCalls(Action<string, Action<int>> time) { }
}
