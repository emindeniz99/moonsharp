#if NET8_0_OR_GREATER
using System;
using System.Collections.Generic;
using System.Diagnostics.Tracing;
using System.Linq;
using System.Threading;

// What the garbage of a frame is, by type: the runtime names one allocation in about 100 KB.
static partial class FrameGarbage
{
	sealed class Ticks : EventListener
	{
		public readonly Dictionary<string, long> Bytes = new Dictionary<string, long>();
		protected override void OnEventSourceCreated(EventSource source)
		{
			if (source.Name == "Microsoft-Windows-DotNETRuntime") EnableEvents(source, EventLevel.Verbose, (EventKeywords)1);
		}
		protected override void OnEventWritten(EventWrittenEventArgs e)
		{
			if (e.EventName == null || !e.EventName.StartsWith("GCAllocationTick")) return;
			string type = (string)e.Payload[e.PayloadNames.IndexOf("TypeName")];
			long amount = Convert.ToInt64(e.Payload[e.PayloadNames.IndexOf("AllocationAmount64")]);
			lock (Bytes) { Bytes.TryGetValue(type, out long b); Bytes[type] = b + amount; }
		}
	}

	static void Types(string script, string parts, int frames)
	{
		var game = new Game(script, parts);
		for (int i = 0; i < 300; i++) game.Frame();
		using (var ticks = new Ticks())
		{
			long start = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < frames; i++) game.Frame();
			double perFrame = (GC.GetAllocatedBytesForCurrentThread() - start) / (double)frames;
			Thread.Sleep(300);
			lock (ticks.Bytes)
			{
				double total = ticks.Bytes.Values.Sum();
				Console.WriteLine("{0}, {1}: {2:F0} bytes in a frame", script, parts, perFrame);
				foreach (var p in ticks.Bytes.OrderByDescending(p => p.Value).Take(10)) Console.WriteLine("{0,8:F0}  {1}", p.Value / total * perFrame, p.Key);
			}
		}
	}
}
#endif
