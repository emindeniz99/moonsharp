using System;
using MoonSharp.Interpreter;

// The C# side of typescript/sample, as docs/typescript.md shows it.
namespace Game
{
	public enum Mood { Calm, Happy }

	public class Player
	{
		public string Name = "Ann";
		public int Gold { get; private set; }
		public Mood Mood { get; set; }
		public event Action<Player> Paid;

		public void Pay(int amount) { Gold += amount; Paid?.Invoke(this); }
		public void Say(string text) { Console.WriteLine(text); }
	}

	public static class ScriptApi
	{
		public static Script CreateScript()
		{
			UserData.RegisterType<Player>();
			UserData.RegisterType<Mood>();

			var script = new Script(CoreModules.Preset_SoftSandbox);
			script.Globals["Mood"] = typeof(Mood);
			script.Globals["player"] = new Player();
			return script;
		}
	}
}
