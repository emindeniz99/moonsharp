using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using MoonSharp.Interpreter;

[assembly: MoonSharpUserDataTypes(typeof(TickFunction), typeof(HitFunction), typeof(MoveFunction))]

// framegarbage <folder of the scripts> <normal|careful|routines> bytes|types|times|idioms <parts> [frames] [ballast.lua]
// bytes: what each part and all of them allocate in a frame. types: the same by type, .NET only.
// idioms: what one line of a script allocates, from idioms.lua.
// times: the longest frame, with the collector on.

public delegate void TickFunction(float dt);
public delegate void HitFunction(Thing thing, int amount);
public delegate void MoveFunction(DynValue self, float dt);

// Vector3
[MoonSharpUserData]
public struct Vec3
{
	public float X, Y, Z;
	public Vec3(float x, float y, float z) { X = x; Y = y; Z = z; }
	public float Length { get { return (float)Math.Sqrt(X * X + Y * Y + Z * Z); } }
	public static Vec3 operator -(Vec3 a, Vec3 b) { return new Vec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z); }
}

// Transform
[MoonSharpUserData]
public class Thing
{
	public Vec3 Position { get; set; }
	public void Translate(float x, float y, float z) { Vec3 p = Position; Position = new Vec3(p.X + x, p.Y + y, p.Z + z); }
	public float X { get { return Position.X; } }
	public void SetPosition(float x, float y, float z) { Position = new Vec3(x, y, z); }
	public void GetPosition(out float x, out float y, out float z) { Vec3 p = Position; x = p.X; y = p.Y; z = p.Z; }
	public float DistanceTo(Thing other) { return (Position - other.Position).Length; }
}

[MoonSharpUserData]
public class Label
{
	public string Text { get; set; }
}

[MoonSharpUserData]
public class HitArgs : EventArgs
{
	public int Amount { get; set; }
}

[MoonSharpUserData]
public class World
{
	public Thing Player { get; } = new Thing();
	public Label Label { get; } = new Label();
	public event EventHandler<HitArgs> Hit;
	public HitFunction OnHit { get; set; }
	readonly List<Thing> m_Things = new List<Thing>();
	readonly HitArgs m_Args = new HitArgs();

	public Thing Spawn(int i)
	{
		var thing = new Thing { Position = new Vec3(i, i % 7, 0) };
		m_Things.Add(thing);
		return thing;
	}

	public void HitSome(int n)
	{
		for (int i = 0; i < n; i++)
		{
			m_Args.Amount = i;
			if (Hit != null) Hit(m_Things[i], m_Args);
			if (OnHit != null) OnHit(m_Things[i], i);
		}
	}
}

static partial class FrameGarbage
{
	static readonly string[] s_Parts = { "calls", "move", "near", "events", "text", "coroutines", "timers", "bullets", "conditions" };
	static string s_Dir;

#if ENABLE_IL2CPP
	[DllImport("__Internal")] static extern void il2cpp_gc_disable();
	[DllImport("__Internal")] static extern void il2cpp_gc_enable();
	[DllImport("__Internal")] static extern long il2cpp_gc_get_heap_size();
	[DllImport("__Internal")] static extern bool il2cpp_gc_is_incremental();
#endif

	static long Allocated()
	{
#if NET8_0_OR_GREATER
		return GC.GetAllocatedBytesForCurrentThread();
#else
		return GC.GetTotalMemory(false);
#endif
	}

	sealed class Game
	{
		public Script Script;
		Closure m_Frame, m_Empty;
		TickFunction m_Tick;
		readonly List<DynValue> m_Objects = new List<DynValue>();
		readonly bool m_CallsEach;

		public Game(string script, string parts)
		{
			Script = new Script(CoreModules.Preset_SoftSandbox);
			Script.Globals["world"] = new World();
			Script.Globals["Vec3"] = UserData.CreateStatic(typeof(Vec3));
			// The scheduler of the Unity sample, for routines.lua.
			if (script == "routines")
				Script.DoString(File.ReadAllText(s_Dir + "/../../../Unity/Samples/Routines/routines.lua"), null, "routines.lua");

			Script.DoString(File.ReadAllText(s_Dir + "/" + script + ".lua"), null, script + ".lua");
			Script.Call(Script.Globals["use"], parts);
			m_Frame = Script.Globals.Get("frame").Function;
			m_Tick = m_Frame.ToDelegate<TickFunction>();
			m_Empty = Script.Globals.Get("empty").Function;
			foreach (DynValue v in Script.Globals.Get("objects").Table.Values) m_Objects.Add(v);
			// The careful game has one call from C# in a frame.
			m_CallsEach = script == "normal" && parts.Contains("calls");
		}

		public void Frame()
		{
			const float dt = 1 / 60f;

			if (m_CallsEach)
				foreach (DynValue o in m_Objects)
					Script.Call(m_Empty, o, dt);

			m_Tick(dt);
		}
	}

	static double Bytes(int times, Action run)
	{
		GC.Collect();
#if ENABLE_IL2CPP
		il2cpp_gc_disable();
#endif
		long start = Allocated();
		run();
		long bytes = Allocated() - start;
#if ENABLE_IL2CPP
		il2cpp_gc_enable();
#endif
		return bytes / (double)times;
	}

	static void Idioms()
	{
		const int N = 20000;
		var script = new Script(CoreModules.Preset_SoftSandbox);
		script.Globals["world"] = new World();
		script.Globals["Vec3"] = UserData.CreateStatic(typeof(Vec3));
		script.DoString(File.ReadAllText(s_Dir + "/idioms.lua"), null, "idioms.lua");

		foreach (DynValue v in script.Globals.Get("idioms").Table.Values)
		{
			Closure loop = v.Table.Get(2).Function;
			loop.Call<int, DynValue>(100);
			Console.WriteLine("{0}\t{1:F0}", v.Table.Get(1).String, Bytes(N, () => loop.Call<int, DynValue>(N)));
		}

		// From C#
		DynValue update = script.DoString("return function(self, dt) end"), self = DynValue.NewTable(script);
		var typed = update.Function.ToDelegate<MoveFunction>();
		script.Globals["update"] = update;
		var calls = new KeyValuePair<string, Action>[]
		{
			new KeyValuePair<string, Action>("script.Call(script.Globals[\"update\"], self, dt)", () => script.Call(script.Globals["update"], self, 0.1f)),
			new KeyValuePair<string, Action>("script.Call(update, self, dt)", () => script.Call(update, self, 0.1f)),
			new KeyValuePair<string, Action>("update.Function.Call<DynValue, float, DynValue>(self, dt)", () => update.Function.Call<DynValue, float, DynValue>(self, 0.1f)),
			new KeyValuePair<string, Action>("typed(self, dt)", () => typed(self, 0.1f)),
		};

		foreach (var call in calls)
		{
			call.Value();
			Console.WriteLine("{0}\t{1:F0}", call.Key, Bytes(N, () => { for (int i = 0; i < N; i++) call.Value(); }));
		}
	}

	static double BytesPerFrame(string script, string parts, int frames)
	{
		var game = new Game(script, parts);
		for (int i = 0; i < 300; i++) game.Frame(); // until every list has its size
		return Bytes(frames, () => { for (int i = 0; i < frames; i++) game.Frame(); });
	}

	static void Times(string script, string parts, int frames, string ballast)
	{
		// What the rest of the game keeps: tables, as code and data of scripts.
		var game = new Game(script, parts);
		DynValue held = ballast == null ? null : game.Script.DoString(ballast);
		for (int i = 0; i < 300; i++) game.Frame();
		GC.Collect();
		var times = new double[frames];
		int before = GC.CollectionCount(0);

		for (int i = 0; i < frames; i++)
		{
			long start = Stopwatch.GetTimestamp();
			game.Frame();
			times[i] = (Stopwatch.GetTimestamp() - start) * 1e6 / Stopwatch.Frequency;
		}

		int collections = GC.CollectionCount(0) - before;
		var sorted = (double[])times.Clone();
		Array.Sort(sorted);
		double median = sorted[frames / 2];
		int slow = 0;
		foreach (double t in times) if (t > median + 1000) slow++;
#if ENABLE_IL2CPP
		string gc = il2cpp_gc_is_incremental() ? "incremental" : "whole", heap = (il2cpp_gc_get_heap_size() / 1024).ToString();
#else
		string gc = "runtime", heap = (GC.GetTotalMemory(false) / 1024).ToString();
#endif
		Console.WriteLine("{0}\t{1}\t{2}\t{3:F0}\t{4:F0}\t{5:F0}\t{6}\t{7}\t{8}", script, gc, ballast == null ? "small" : "large", median, sorted[frames * 999 / 1000], sorted[frames - 1], slow, collections, heap);
		GC.KeepAlive(held);
	}

	static int Main(string[] args)
	{
		s_Dir = args[0];
		string script = args[1], mode = args[2], all = string.Join(" ", s_Parts);
		MoonSharp.Generated.GeneratedUserData.RegisterAll();

		if (mode == "idioms")
			Idioms();
		else if (mode == "bytes")
		{
			int frames = args.Length > 3 ? int.Parse(args[3]) : 1200;
			double nothing = BytesPerFrame(script, "", frames);
			Console.WriteLine("{0}\tnothing\t{1:F1}", script, nothing);
			foreach (string part in s_Parts) Console.WriteLine("{0}\t{1}\t{2:F1}", script, part, BytesPerFrame(script, part, frames) - nothing);
			Console.WriteLine("{0}\tall\t{1:F1}", script, BytesPerFrame(script, all, frames));
		}
		else if (mode == "times")
			Times(script, all, args.Length > 3 ? int.Parse(args[3]) : 10000, args.Length > 4 ? File.ReadAllText(args[4]) : null);
#if NET8_0_OR_GREATER
		else if (mode == "types")
			Types(script, args.Length > 3 ? args[3] : all, 60000);
#endif
		else
			return 64;

		return 0;
	}
}
