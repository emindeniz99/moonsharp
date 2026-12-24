// Lunil, as its docs show: LuaHost, generated CLR bindings with a registry and exact allowlists, delegates made by the
// bridge for calls from C#. .NET 10: its JIT (Auto) or, with JIT=0, its interpreter; elsewhere the interpreter.
// UNCHECKED=1: LuaPerformanceProfile.Unchecked instead of the default Balanced.
using System;
using System.Collections.Immutable;
using System.Text;
using Lunil.Core;
using Lunil.Hosting;
using Lunil.Runtime.Execution;
using Lunil.Runtime.Values;

[assembly: LuaClrGenerateBinding(typeof(Game.Unit), "Add", "Hp", "Say", "Move")]
[assembly: LuaClrGenerateBinding(typeof(Game.Vec), "x", "y", "z")]
[assembly: LuaClrGenerateBinding(typeof(Game.AddFunction))]
[assembly: LuaClrGenerateBinding(typeof(Game.UnitFunction))]
[assembly: LuaClrGenerateBinding(typeof(Game.TextFunction))]

namespace Game
{
	public struct Vec
	{
		// Properties: for fields of a struct Lunil 0.22.2's generator writes code that does not compile (CS0445, or [] in C# 9).
		public float x { get; }
		public float y { get; }
		public float z { get; }
		public Vec(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
	}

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
}

sealed class Host
{
	readonly LuaHost m_Host;
	readonly Game.Unit m_Unit = new Game.Unit();
	Game.AddFunction m_Add;
	Game.UnitFunction m_Hp;
	Game.TextFunction m_Text;
	LuaTable m_Table;
	LuaValue m_Key;
	static LuaClrBindingRegistry s_Registry;
	static bool s_Told;

	public Host(string lua)
	{
		if (s_Registry == null)
		{
			s_Registry = new LuaClrBindingRegistry();
			new Lunil.Generated.LuaClrGeneratedBindings().RegisterBindings(s_Registry);
		}
		string assembly = typeof(Game.Unit).Assembly.GetName().Name;
		var options = LuaHostOptions.Trusted with
		{
			ExecutionBackend = Environment.GetEnvironmentVariable("JIT") == "0" ? LuaHostExecutionBackend.Interpreter : LuaHostExecutionBackend.Auto,
			Execution = LuaInterpreterOptions.Default with
			{
				MaximumInstructionCount = long.MaxValue,
				PerformanceProfile = Environment.GetEnvironmentVariable("UNCHECKED") == "1" ? LuaPerformanceProfile.Unchecked : LuaPerformanceProfile.Balanced,
			},
			Clr = new LuaClrOptions
			{
				Capabilities = LuaClrCapabilities.TypeDiscovery | LuaClrCapabilities.Construction | LuaClrCapabilities.MemberAccess | LuaClrCapabilities.DelegateConversion,
				AllowedAssemblyNames = ImmutableArray.Create(assembly),
				AllowedTypeNames = ImmutableArray.Create("Game.Unit", "Game.Vec", "Game.AddFunction", "Game.UnitFunction", "Game.TextFunction"),
				AllowedMemberNames = ImmutableArray.Create("Game.Unit.Add", "Game.Unit.Hp", "Game.Unit.Say", "Game.Unit.Move", "Game.Vec.x", "Game.Vec.y", "Game.Vec.z"),
				AllowedDelegateTypeNames = ImmutableArray.Create("Game.AddFunction", "Game.UnitFunction", "Game.TextFunction"),
				BindingRegistry = s_Registry,
				InstallGlobalModule = true,
			},
		};
		if (lua != null) options = options with { LanguageVersion = (LuaLanguageVersion)Enum.Parse(typeof(LuaLanguageVersion), "Lua" + lua) };
		m_Host = new LuaHost(options);
		if (!s_Told && Environment.GetEnvironmentVariable("TELL") == "1") { s_Told = true; Console.WriteLine("# " + m_Host.Options.LanguageVersion + " " + m_Host.SelectedExecutionBackend); }
	}

	public void Function(string name, Func<double, double> f)
	{
		m_Host.State.SetGlobal(name, LuaValue.FromFunction(new LuaNativeFunction(name, (state, args) =>
			new[] { LuaValue.FromFloat(f(args.Length > 0 ? args[0].AsFloat() : 0)) })));
	}

	public void Run(string code, string chunk)
	{
		var run = m_Host.RunUtf8(code, "@" + chunk);
		if (!run.CompilationSucceeded) throw new InvalidOperationException(string.Join("\n", run.Compilation.Diagnostics));
		if (run.Execution == null || run.Execution.Signal != LuaVmSignal.Completed) throw new InvalidOperationException("not completed: " + (run.Execution == null ? "" : run.Execution.Signal + " " + (run.Execution.Values.Length > 0 ? run.Execution.Values[0].ToString() : "")));
	}

	public void SetupObjects()
	{
		Run("u = clr.new('Game.Unit') v = clr.new('Game.Vec', 1, 2, 3)", "objects");
	}

	T Delegate<T>(string name) where T : Delegate { return (T)m_Host.ClrBridge.CreateDelegate(m_Host.State.GetGlobal(name), typeof(T).FullName); }

	public void FindFunctions()
	{
		m_Add = Delegate<Game.AddFunction>("add");
		m_Hp = Delegate<Game.UnitFunction>("hp");
		m_Text = Delegate<Game.TextFunction>("text");
		m_Table = m_Host.State.GetGlobal("t").AsTable();
		m_Key = LuaValue.FromString(m_Host.State.Strings.GetOrCreate(Encoding.UTF8.GetBytes("x")));
	}

	// LuaHost.Execute of a small chunk that calls the function: a delegate of the bridge runs in the interpreter on .NET too.
	public Action<int> Loop(string name)
	{
		var chunk = m_Host.CompileUtf8(name + "(...)", "@loop");
		if (!chunk.Succeeded) throw new InvalidOperationException(string.Join("\n", chunk.Diagnostics));
		var args = new LuaValue[1];
		return n =>
		{
			args[0] = LuaValue.FromInteger(n);
			var result = m_Host.Execute(chunk, args);
			if (result.Signal != LuaVmSignal.Completed) throw new InvalidOperationException("not completed: " + result.Signal + " " + (result.Values.Length > 0 ? result.Values[0].ToString() : ""));
		};
	}

	public void CallNumbers(int n) { for (int i = 0; i < n; i++) if (m_Add(i, 2) != i + 2) throw new Exception(); }
	public void CallObject(int n) { for (int i = 0; i < n; i++) if (m_Hp(m_Unit) != 5) throw new Exception(); }
	public void CallString(int n) { for (int i = 0; i < n; i++) if (m_Text("hello world").Length != 11) throw new Exception(); }
	public void ReadField(int n) { for (int i = 0; i < n; i++) if (m_Table.Get(m_Key).AsFloat() != 7) throw new Exception(); }

	// The executor itself, with LuaValues, without the bridge.
	public void MoreCalls(Action<string, Action<int>> time)
	{
		var executor = new LuaExecutor(new LuaExecutorOptions { Interpreter = m_Host.Options.Execution });
		var add = m_Host.State.GetGlobal("add").TryGetClosure();
		var args = new LuaValue[2];
		time("csharp_calls_numbers(executor)", n =>
		{
			for (int i = 0; i < n; i++)
			{
				args[0] = LuaValue.FromInteger(i);
				args[1] = LuaValue.FromInteger(2);
				if (executor.Execute(m_Host.State, add, args).Values[0].AsFloat() != i + 2) throw new Exception();
			}
		});
	}
}
