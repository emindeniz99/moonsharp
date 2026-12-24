using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;

namespace MoonSharp.Soak
{
	/// <summary>
	/// One kind of work that a game does in every frame. What it keeps alive has to be the same at every
	/// <see cref="Program.Period"/>th frame, so that memory which grows between two samples is lost.
	/// </summary>
	abstract class Part
	{
		public abstract void Frame(int frame);

		/// <summary>Bytes the script holds, or 0.</summary>
		public virtual long ScriptBytes() { return 0; }
	}

	static class Program
	{
		/// <summary>Everything that a part keeps for some frames comes round after this many frames.</summary>
		public const int Period = 1000;

		internal static byte[] s_Garbage;

		static readonly KeyValuePair<string, Func<Part>>[] s_Parts =
		{
			Entry("objects", () => new Objects()), Entry("coroutines", () => new Coroutines()), Entry("events", () => new Events()),
			Entry("errors", () => new Errors()), Entry("values", () => new Values()), Entry("scripts", () => new Scripts()),
			Entry("reload", () => new Reload()), Entry("heap", () => new Heap()),
		};

		static KeyValuePair<string, Func<Part>> Entry(string name, Func<Part> make)
		{
			return new KeyValuePair<string, Func<Part>>(name, make);
		}

		// soak [frames] [frames between samples] [part ...]
		static int Main(string[] args)
		{
			CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
			System.Threading.Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
			int frames = args.Length > 0 ? int.Parse(args[0]) : 1000000;
			int every = args.Length > 1 ? int.Parse(args[1]) : 50000;
			string[] names = args.Skip(2).ToArray();

			if (frames < 4 * every || every % Period != 0 || names.Any(n => s_Parts.All(p => p.Key != n)))
			{
				Console.WriteLine("soak [frames] [frames between samples, a multiple of {0}, at most a quarter] [{1}]", Period, string.Join("|", s_Parts.Select(p => p.Key)));
				return 2;
			}

			// reload grows by design (docs/ROADMAP.md), and heap is only company for the others: when they are asked for.
			var parts = s_Parts.Where(p => names.Length == 0 ? p.Key != "reload" && p.Key != "heap" : names.Contains(p.Key)).Select(p => p.Value()).ToArray();
			Console.WriteLine("{0}, {1:N0} frames of {2}", Type.GetType("Mono.Runtime") != null ? "Mono" : ".NET " + Environment.Version, frames,
				names.Length == 0 ? "every part but reload and heap" : string.Join(", ", names));
			Console.WriteLine("| Frame | Managed bytes | Script bytes | Process MB | us per frame |");
			Console.WriteLine("|---:|---:|---:|---:|---:|");

			var managed = new List<double>();
			var time = new List<double>();
			var watch = new Stopwatch();
			var random = new Random(1);

			for (int frame = 1; frame <= frames; frame++)
			{
				watch.Start();
				// The other garbage of a game. Without it the same objects land on the same few addresses in every
				// frame, and a table that hashes by address looks better than it is.
				s_Garbage = new byte[random.Next(1000)];

				foreach (Part part in parts)
					part.Frame(frame);

				watch.Stop();

				if (frame % every != 0)
					continue;

				double micros = watch.Elapsed.TotalMilliseconds * 1000 / every;
				long bytes = Settle();
				managed.Add(bytes);
				time.Add(micros);
				Console.WriteLine("| {0:N0} | {1:N0} | {2:N0} | {3} | {4:F1} |", frame, bytes, parts.Sum(p => p.ScriptBytes()), ProcessMegabytes(), micros);
				watch.Reset();
			}

			// The first quarter is for caches that fill and code that is compiled.
			int skip = managed.Count / 4;
			double slope = Slope(managed, skip) / every;
			double start = Median(time.Skip(skip).Take((time.Count - skip) / 3 + 1)), end = Median(time.Skip(time.Count - (time.Count - skip) / 3 - 1));
			// The time is for a reader: other work on the machine moves it too much to fail a run.
			bool flat = slope < 1;
			Console.WriteLine("{0}: {1:F2} bytes per frame; {2:F1} us per frame after the first quarter, {3:F1} at the end", flat ? "SOAK_FLAT" : "SOAK_GROWS", slope, start, end);
			return flat ? 0 : 1;
		}

		// Finalizers can free objects and make others garbage.
		static long Settle()
		{
			for (int i = 0; i < 3; i++)
			{
				GC.Collect();
				GC.WaitForPendingFinalizers();
			}

			return GC.GetTotalMemory(true);
		}

		static string ProcessMegabytes()
		{
			const string status = "/proc/self/status";

			if (!File.Exists(status))
				return "-";

			string line = File.ReadAllLines(status).First(l => l.StartsWith("VmRSS:", StringComparison.Ordinal));
			return (long.Parse(line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)[1]) / 1024).ToString();
		}

		// Theil-Sen: the median of the slopes between all pairs, so one odd sample does not decide.
		static double Slope(List<double> y, int skip)
		{
			var slopes = new List<double>();

			for (int i = skip; i < y.Count; i++)
				for (int j = i + 1; j < y.Count; j++)
					slopes.Add((y[j] - y[i]) / (j - i));

			return Median(slopes);
		}

		static double Median(IEnumerable<double> values)
		{
			double[] sorted = values.OrderBy(v => v).ToArray();
			return sorted[sorted.Length / 2];
		}
	}
}
