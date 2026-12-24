// MoonSharp (this repository), with generated bindings. REGISTER_VM=1 or 0: with the register engine or without, on builds that have it.
using System;
using MoonSharp.Interpreter;

[assembly: MoonSharpUserDataTypes(typeof(Game.AddFunction), typeof(Game.UnitFunction), typeof(Game.TextFunction), typeof(Game.LoopFunction))]

namespace Game
{
	[MoonSharpUserData]
	public struct Vec
	{
		public float x, y, z;
		public Vec(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
	}

	[MoonSharpUserData]
	public class Unit
	{
		public int Hp { get; set; }
		public int Add(int a, int b) { return a + b; }
		public string Say(string text) { return text; }
		public Vec Move(Vec by) { return new Vec(by.x + 1, by.y, by.z); }
	}

	public delegate int AddFunction(int a, int b);
	public delegate int UnitFunction(Unit unit);
	public delegate string TextFunction(string text);
	public delegate void LoopFunction(int count);
}

sealed class Host
{
	readonly Script m_Script;
	readonly Game.Unit m_Unit = new Game.Unit();
	Game.AddFunction m_Add;
	Game.UnitFunction m_Hp;
	Game.TextFunction m_Text;
	Table m_Table;
	static bool s_Started;

	public Host(string lua)
	{
		if (!s_Started)
		{
			s_Started = true;
			MoonSharp.Generated.GeneratedUserData.RegisterAll();
			Script.DefaultOptions.DebugPrint = Console.WriteLine;
			if (Environment.GetEnvironmentVariable("REGISTER_VM") is string engine)
			{
				var p = typeof(ScriptOptions).GetProperty("RegisterVm");
				if (p == null) throw new InvalidOperationException("this build has no register engine");
				p.SetValue(Script.DefaultOptions, engine == "1", null);
			}
			if (lua != null)
			{
				var language = typeof(ScriptOptions).GetProperty("LanguageVersion");
				if (language != null) language.SetValue(Script.DefaultOptions, Enum.Parse(language.PropertyType, "Lua" + lua), null);
				else if (lua != "52") throw new InvalidOperationException("this build has only Lua 5.2");
			}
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
		m_Add = m_Script.Globals.Get("add").Function.ToDelegate<Game.AddFunction>();
		m_Hp = m_Script.Globals.Get("hp").Function.ToDelegate<Game.UnitFunction>();
		m_Text = m_Script.Globals.Get("text").Function.ToDelegate<Game.TextFunction>();
		m_Table = m_Script.Globals.Get("t").Table;
	}

	public Action<int> Loop(string name)
	{
		var f = m_Script.Globals.Get(name).Function.ToDelegate<Game.LoopFunction>();
		return n => f(n);
	}

	public void CallNumbers(int n) { for (int i = 0; i < n; i++) if (m_Add(i, 2) != i + 2) throw new Exception(); }
	public void CallObject(int n) { for (int i = 0; i < n; i++) if (m_Hp(m_Unit) != 5) throw new Exception(); }
	public void CallString(int n) { for (int i = 0; i < n; i++) if (m_Text("hello world").Length != 11) throw new Exception(); }
	public void ReadField(int n) { for (int i = 0; i < n; i++) if ((int)m_Table.Get("x").Number != 7) throw new Exception(); }
	public void MoreCalls(Action<string, Action<int>> time) { }
}
