using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using MoonSharp.Interpreter;
using UnityEngine.Scripting;

namespace MoonSharp.PhoneTest
{
	/// <summary>Something that is measured in steps, one in each frame, so that the screen goes on.</summary>
	public interface IPhoneMeasure
	{
		string Progress { get; }
		bool Step(); // false when there is no more
		List<string> Results();
	}

	// The C# side of the small game of src/DevTools/Research/FrameGarbage, whose two scripts phone.py copies.
	[MoonSharpUserData]
	public struct GameVec3
	{
		public float X, Y, Z;
		public GameVec3(float x, float y, float z) { X = x; Y = y; Z = z; }
		public float Length { get { return (float)Math.Sqrt(X * X + Y * Y + Z * Z); } }
		public static GameVec3 operator -(GameVec3 a, GameVec3 b) { return new GameVec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z); }
	}

	[MoonSharpUserData]
	public class GameThing
	{
		public GameVec3 Position { get; set; }
		public void Translate(float x, float y, float z) { GameVec3 p = Position; Position = new GameVec3(p.X + x, p.Y + y, p.Z + z); }
		public float X { get { return Position.X; } }
		public void SetPosition(float x, float y, float z) { Position = new GameVec3(x, y, z); }
		public void GetPosition(out float x, out float y, out float z) { GameVec3 p = Position; x = p.X; y = p.Y; z = p.Z; }
		public float DistanceTo(GameThing other) { return (Position - other.Position).Length; }
	}

	[MoonSharpUserData]
	public class GameLabel { public string Text { get; set; } }

	[MoonSharpUserData]
	public class GameHitArgs : EventArgs { public int Amount { get; set; } }

	public delegate void GameTick(float dt);
	public delegate void GameHit(GameThing thing, int amount);

	[MoonSharpUserData]
	public class GameWorld
	{
		public GameThing Player { get; private set; }
		public GameLabel Label { get; private set; }
		public event EventHandler<GameHitArgs> Hit;
		public GameHit OnHit { get; set; }
		readonly List<GameThing> m_Things = new List<GameThing>();
		readonly GameHitArgs m_Args = new GameHitArgs();

		public GameWorld() { Player = new GameThing(); Label = new GameLabel(); }

		public GameThing Spawn(int i)
		{
			var thing = new GameThing { Position = new GameVec3(i, i % 7, 0) };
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

	/// <summary>
	/// One step of the game in each frame of the app: 60 objects, events, a score, coroutines, timers and bullets, written
	/// as tutorials do ("as usual") or with the rules of docs/frame-garbage.md ("with care"), and 1,500 more Lua
	/// functions in memory. Says how much garbage a step makes, how long it takes and how long the frames are.
	/// </summary>
	public sealed class PhoneFrames : IPhoneMeasure
	{
		const float Dt = 1 / 60f;
		const int Warm = 120, Window = 50;
		readonly string m_Name;
		readonly bool m_CallsEach;
		readonly Closure m_Empty;
		readonly GameTick m_Tick;
		readonly Script m_Script;
		readonly DynValue m_Kept;
		readonly List<DynValue> m_Objects = new List<DynValue>();
		readonly double[] m_Steps, m_Frames;
		double m_Garbage;
		int m_At = -2, m_Collections;
		long m_Last;

		public PhoneFrames(PhoneEngine engine, string file, string how, int frames)
		{
			PhoneChecks.NewScript(); // registers the types
			m_Name = engine.Name + ", " + how;
			m_Steps = new double[frames];
			m_Frames = new double[frames];
			m_Script = engine.New();
			m_Script.Globals["world"] = new GameWorld();
			m_Script.Globals["Vec3"] = typeof(GameVec3);
			m_Script.DoString(PhoneChecks.Read(file + ".lua"), null, file + ".lua");
			m_Script.Call(m_Script.Globals["use"], "calls move near events text coroutines timers bullets");
			m_Tick = m_Script.Globals.Get("frame").Function.ToDelegate<GameTick>();
			m_Empty = m_Script.Globals.Get("empty").Function;
			foreach (DynValue v in m_Script.Globals.Get("objects").Table.Values) m_Objects.Add(v);
			m_CallsEach = file == "normal"; // the other one has a single call from C# in a frame

			// What the rest of a game keeps in memory, for the collector to walk through.
			var more = new StringBuilder("local t = {} ");
			for (int i = 0; i < 1500; i++)
				more.Append("t[").Append(i + 1).Append("] = function(a, b) local x = a + ").Append(i).Append(" if x > b then return x end return b end\n");
			m_Kept = m_Script.DoString(more.Append("return t").ToString(), null, "more");
		}

		public string Progress { get { return m_Name + "\n" + Math.Max(0, m_At) + " of " + m_Steps.Length + " frames"; } }

		void Frame()
		{
			if (m_CallsEach)
				foreach (DynValue o in m_Objects)
					m_Script.Call(m_Empty, o, Dt);
			m_Tick(Dt);
		}

		public bool Step()
		{
			if (m_At == -2)
			{
				for (int i = 0; i < Warm; i++) Frame(); // until every list has its size
				GarbageCollector.Mode before = GarbageCollector.GCMode;
				GarbageCollector.GCMode = GarbageCollector.Mode.Disabled;
				try { m_Garbage = Garbage(); }
				finally { GarbageCollector.GCMode = before; }
				GC.Collect();
				m_At = -1;
				return true;
			}

			long now = Stopwatch.GetTimestamp();
			if (m_At == -1) m_Collections = GC.CollectionCount(0);
			else m_Frames[m_At] = (now - m_Last) * 1000.0 / Stopwatch.Frequency;
			m_Last = now;
			if (++m_At == m_Steps.Length)
			{
				m_Collections = GC.CollectionCount(0) - m_Collections;
				GC.KeepAlive(m_Kept);
				return false;
			}
			Frame();
			m_Steps[m_At] = (Stopwatch.GetTimestamp() - now) * 1000.0 / Stopwatch.Frequency;
			return true;
		}

		/// <summary>
		/// KB in a frame, while nothing is collected. IL2CPP counts whole blocks of 4 KB, so objects that fill the holes
		/// of old blocks do not count: the game plays until it has filled them, and the last half says how much it makes.
		/// </summary>
		double Garbage()
		{
			var used = new List<long> { GC.GetTotalMemory(false) };
			var watch = Stopwatch.StartNew();
			while (used.Count < 5 || watch.ElapsedMilliseconds < 1500 && used[used.Count - 1] - used[0] < 64 << 20)
			{
				for (int i = 0; i < Window; i++) Frame();
				used.Add(GC.GetTotalMemory(false));
			}
			int half = used.Count / 2;
			return (used[used.Count - 1] - used[half]) / 1024.0 / Window / (used.Count - 1 - half);
		}

		static string Times(double[] ms)
		{
			Array.Sort(ms);
			return string.Format(CultureInfo.InvariantCulture, "median {0:F2} ms, longest {1:F2} ms", ms[ms.Length / 2], ms[ms.Length - 1]);
		}

		public List<string> Results()
		{
			return new List<string>
			{
				string.Format(CultureInfo.InvariantCulture, "FRAMES {0}: garbage {1:F1} KB in a frame; Lua step {2}; frame {3}; {4} collections in {5} frames",
					m_Name, m_Garbage, Times(m_Steps), Times(m_Frames), m_Collections, m_Steps.Length),
			};
		}
	}
}
