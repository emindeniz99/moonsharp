using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;
using MoonSharp.VsCodeDebugger;

namespace MoonSharp.CoreClrReloadCheck.Game
{
	public enum Element { Fire = 1, Water = 2 }

	public struct Point
	{
		public double X, Y;
		public double Length() { return Math.Sqrt(X * X + Y * Y); }
	}

	public class Player
	{
		public string Name { get; set; } = "ada";
		public int Level;
		public Element Element = Element.Water;
		public Point Position = new Point { X = 3, Y = 4 };
		public event EventHandler<EventArgs> Hit;

		public int Add(int a, int b) { return a + b; }
		public string Add(string a, string b) { return a + b; }
		public double Sum(params double[] values) { return values.Sum(); }
		public int Apply(Func<int, int> f, int x) { return f(x); }
		public List<int> Numbers() { return new List<int> { 1, 2, 3 }; }
		public int[] Reversed(int[] values) { return Enumerable.Reverse(values).ToArray(); }
		public bool Has(int[] values, int x) { return values.Contains(x); }
		public void RaiseHit() { Hit?.Invoke(this, EventArgs.Empty); }
		public Money Price() { return new Money { Cents = 250 }; }
	}

	public class Money { public long Cents; }

	public static class PlayerExtensions
	{
		public static string Shout(this Player p) { return p.Name.ToUpperInvariant() + "!"; }
	}

	/// <summary>Called by the check through reflection, in whatever context loaded this assembly.</summary>
	public static class Entry
	{
		// A game keeps such things in static fields; play mode entered twice sees them again.
		static MoonSharpVsCodeDebugServer s_Server;
		static Script s_Script;

		/// <summary>Writes a file and closes it, or leaves it open in a script that is dropped or held in a static field.</summary>
		public static string WriteFile(string how, string path)
		{
			var script = new Script(CoreModules.Preset_Complete);
			script.Globals["path"] = path;
			script.DoString("f = io.open(path, 'w') f:write('text')" + (how == "closed" ? " f:close()" : ""));

			if (how == "held")
				s_Script = script;

			return how;
		}

		public static string Play(string options)
		{
			var log = new StringBuilder();

			UserData.RegisterType<Player>();
			UserData.RegisterType<Point>(InteropAccessMode.Reflection);
			UserData.RegisterType<Element>();
			UserData.RegisterType<EventArgs>(InteropAccessMode.BackgroundOptimized);
			UserData.RegisterExtensionType(typeof(PlayerExtensions));
			Script.GlobalOptions.CustomConverters.SetClrToScriptCustomConversion<Money>((s, m) => DynValue.NewString((m.Cents / 100.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)));

			var script = new Script(CoreModules.Preset_Complete);
			script.Options.BinaryChunks = BinaryChunks.Allowed; // the script below loads its own dump
			script.Options.DebugPrint = s => log.Append(s).Append('\n');
			script.Globals["player"] = new Player();
			script.Globals["Element"] = UserData.CreateStatic<Element>();
			script.Globals["twice"] = (Func<int, int>)(x => x * 2);

			// The descriptor of a .NET type outlives the game. It keeps the choice between its overloads that these converters led to.
			UserData.RegisterType(typeof(Math));
			Script.GlobalOptions.CustomConverters.SetScriptToClrCustomConversion(DataType.Table, typeof(Money), v => new Money());
			script.Globals["Math"] = typeof(Math);
			script.DoString("print(Math.Max(3, 4))");

			script.DoString(@"
				print(player.Name, player.Level, player:Add(1, 2), player:Add('a', 'b'), player:Sum(1, 2, 3.5))
				print(player:Apply(function(x) return x * x end, 7), twice(21), player:Shout())
				print(player.Element == Element.Water, player.Position.X, player.Position:Length(), player:Price())
				local n = player:Numbers() print(#n, n[1], n[3])
				local r = player:Reversed({1, 2, 3}) print(r[1], r[2], r[3], player:Has({4, 5}, 5), player:Has({4, 5}, 6))
				local hits = 0
				local function onHit() hits = hits + 1 end
				player.Hit.add(onHit) player:RaiseHit() player:RaiseHit() player.Hit.remove(onHit) player:RaiseHit()
				print('hits', hits)
				print(string.format('%5.2f|%d|%s|%q', 3.14159, 42, 'x', 'a\nb'), ('k=v, a=b'):gsub('(%w+)=(%w+)', '%2=%1'))
				print(1e15, 2^53, 0.1 + 0.2, -0.0, 1/0, select(-1, 1, 2, 3), pcall(select, 2^31, 1))
				local co = coroutine.wrap(function(a) local b = coroutine.yield(a + 1) return a + b end)
				print(co(1), co(10))
				print(pcall(error, {code = 7}), pcall(function() local t = nil; return t.x end))
				print(json.serialize({a = {1, 2, 3}}), table.concat({1, 2, 3}, '-'), os.time({year = 2020, month = 1, day = 1, hour = 12}))
				local f = load(string.dump(function(a, b) return a .. b end)) print(f('du', 'mp'))
				function total(t) local s = 0 for i = 1, #t do s = s + t[i] end return s end
			");

			log.Append(script.Call(script.Globals.Get("total"), new[] { 1, 2, 3, 4 }).Number).Append('\n');

			Coroutine routine = script.CreateCoroutine(script.DoString("return function() for i = 1, 3 do coroutine.yield(i * i) end end")).Coroutine;
			log.Append(string.Join(",", routine.AsTypedEnumerable().Select(v => v.Number))).Append('\n');

			try { script.DoString("local p = player; p:Nothing()"); }
			catch (ScriptRuntimeException e) { log.Append(e.DecoratedMessage).Append('\n'); }

			if (options.Contains("debugger"))
			{
				// A game that never disposes the server: the next Play finds the old one in the field.
				s_Server?.Dispose();
				s_Server = new MoonSharpVsCodeDebugServer(0).Start();
				s_Server.AttachToScript(script, "main");
				int port = s_Server.Port;

				using (var client = new TcpClient("127.0.0.1", port))
				{
					byte[] request = Encoding.UTF8.GetBytes("Content-Length: 58\r\n\r\n{\"seq\":1,\"type\":\"request\",\"command\":\"initialize\",\"x\":\"..\"}");
					client.GetStream().Write(request, 0, request.Length);
					client.ReceiveTimeout = 5000;
					var buffer = new byte[64];
					int read = client.GetStream().Read(buffer, 0, buffer.Length);
					log.Append("debugger: ").Append(Encoding.UTF8.GetString(buffer, 0, Math.Min(read, 15))).Append('\n');
				}

				log.Append(script.DoString("return 6 * 7").Number).Append('\n');

				if (!options.Contains("leave-server"))
				{
					s_Server.Dispose();
					s_Server = null;
				}
			}

			return log.ToString();
		}
	}
}
