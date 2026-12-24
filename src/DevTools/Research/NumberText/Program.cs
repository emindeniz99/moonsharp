// numtext gen <file> <count> <seed>     doubles of eight kinds, 8 bytes each, for real.lua and for "texts"
// numtext texts <5.2|5.5> <file>        a line of fmt.lua for each double of the file, as MoonSharp writes it
// numtext shortest <file>              the text for C# and JSON of each double (DynValue.ToString)
// numtext time <5.2|5.5> [ms]           ns and bytes of the ways from a number to a text
// numtext count <5.2|5.5>               under callgrind (count.sh): one dump for 10,000 conversions of each way
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using MoonSharp.Interpreter;

static class Program
{
	[DllImport("cg")] static extern void cg_zero();
	[DllImport("cg")] static extern void cg_dump(string label);

	static double Next(double d, int steps)
	{
		long bits = BitConverter.DoubleToInt64Bits(d) + steps;
		double r = BitConverter.Int64BitsToDouble(bits);
		return double.IsNaN(r) ? d : r;
	}

	static long Long(Random random)
	{
		byte[] b = new byte[8];
		random.NextBytes(b);
		return BitConverter.ToInt64(b, 0);
	}

	static double Sign(Random random, double d)
	{
		return random.Next(4) == 0 ? -d : d;
	}

	// The kinds: random bits; ordinary sizes; few decimals; halves, binary and decimal; powers of ten, their
	// multiples and their neighbours; whole numbers around 2^53, 10^15, 10^16 and up to 2^64; results of small
	// arithmetic; the very small.
	static double Make(Random random, long i)
	{
		switch ((int)(i % 8))
		{
			case 0:
			{
				double d = BitConverter.Int64BitsToDouble(Long(random));
				return double.IsNaN(d) ? 0.0 : d;
			}
			case 1:
				return (random.NextDouble() - 0.5) * Math.Pow(10, random.Next(-20, 21));
			case 2:
			{
				long n = Long(random) % (long)Math.Pow(10, random.Next(1, 17));
				return n / Math.Pow(10, random.Next(0, 9));
			}
			case 3:
			{
				long n = Math.Abs(Long(random) % (long)Math.Pow(10, random.Next(1, 16)));
				int kind = random.Next(4);
				double d = kind == 0 ? n + 0.5 // a binary half: a tie for "%.0f", and for "%.14g" with 14 digits before it
					: kind == 1 ? n / (double)(1L << random.Next(1, 40))
					: kind == 2 ? (n * 10 + 5) / Math.Pow(10, random.Next(1, 18)) // ...5 as the last decimal: near a tie
					: Next((n * 10 + 5) / Math.Pow(10, random.Next(1, 18)), random.Next(-2, 3));
				return Sign(random, d);
			}
			case 4:
			{
				int p = random.Next(-323, 309);
				double d;

				if (random.Next(3) == 0)
				{
					// Just below a power of ten, and just above: 9.99999999999996e+41, 1.00000000000003e-7.
					int same = random.Next(9, 18);
					string text = random.Next(2) == 0 ? "9." + new string('9', same) + random.Next(0, 10) + random.Next(0, 10)
						: "1." + new string('0', same) + random.Next(0, 10) + random.Next(0, 10);
					d = double.Parse(text + "e" + p, CultureInfo.InvariantCulture);
				}
				else
				{
					int digit = random.Next(3) == 0 ? random.Next(1, 10) : random.Next(2) == 0 ? 1 : 5;
					d = double.Parse(digit + "e" + p, CultureInfo.InvariantCulture);
				}

				if (double.IsInfinity(d)) d = double.MaxValue;
				return Sign(random, Next(d, random.Next(-3, 4)));
			}
			case 5:
			{
				int kind = random.Next(5);
				double d = kind == 0 ? 9007199254740992.0 + random.Next(-40, 41)
					: kind == 1 ? 1e15 + random.Next(-40, 41) * 0.5
					: kind == 2 ? 1e16 + random.Next(-40, 41) * 2
					: kind == 3 ? Math.Floor(Math.Abs((double)Long(random)) * (random.Next(2) == 0 ? 1 : 2))
					: Math.Floor(random.NextDouble() * Math.Pow(10, random.Next(0, 22)));
				return Sign(random, d);
			}
			case 6:
			{
				int n = random.Next(-100000, 100001);
				switch (random.Next(6))
				{
					case 0: return n * 0.1;
					case 1: return n / 3.0;
					case 2: return n * 1.1;
					case 3: return n / 7.0;
					case 4: return n * 0.01 + 0.2;
					default: return n / 1000.0;
				}
			}
			default:
			{
				int kind = random.Next(4);
				double d = kind == 0 ? BitConverter.Int64BitsToDouble(Long(random) & 0xFFFFFFFFFFFFFL) // subnormal
					: kind == 1 ? Next(1e-4, random.Next(-20, 21))
					: kind == 2 ? Next(1e-5, random.Next(-20, 21))
					: random.NextDouble() * Math.Pow(10, random.Next(-12, -2));
				return Sign(random, d);
			}
		}
	}

	static Script NewScript(string version)
	{
		return new Script(CoreModules.Preset_Complete, version == "5.2" ? LuaVersion.Lua52 : LuaVersion.Lua55);
	}

	static string Here(string file)
	{
		for (string dir = AppContext.BaseDirectory; dir != null; dir = Path.GetDirectoryName(dir))
			if (File.Exists(Path.Combine(dir, file)))
				return Path.Combine(dir, file);

		string source = Environment.GetEnvironmentVariable("NUMTEXT") ?? ".";
		return Path.Combine(source, file);
	}

	static int Main(string[] args)
	{
		if (args[0] == "gen")
		{
			long count = long.Parse(args[2]);
			var random = new Random(int.Parse(args[3]));

			using (var file = new BinaryWriter(new BufferedStream(File.Create(args[1]), 1 << 16)))
				for (long i = 0; i < count; i++)
					file.Write(Make(random, i));

			return 0;
		}

		if (args[0] == "texts")
		{
			Script script = NewScript(args[1]);
			DynValue line = script.DoString(File.ReadAllText(Here("fmt.lua")), null, "fmt.lua");
			byte[] block = new byte[8 * 4096];

			using (var input = File.OpenRead(args[2]))
			using (var output = new StreamWriter(Console.OpenStandardOutput(), new System.Text.UTF8Encoding(false), 1 << 16))
			{
				output.NewLine = "\n";
				int read;

				while ((read = input.Read(block, 0, block.Length)) > 0)
				{
					while (read % 8 != 0)
					{
						int more = input.Read(block, read, block.Length - read);
						if (more <= 0) break;
						read += more;
					}

					for (int at = 0; at + 8 <= read; at += 8)
						output.WriteLine(script.Call(line, DynValue.NewNumber(BitConverter.ToDouble(block, at))).String);
				}
			}

			return 0;
		}

		if (args[0] == "shortest")
		{
			// The text for C# and JSON, the fewest digits that read back: no Lua writes it, so two runtimes and two
			// builds are compared with each other.
			byte[] all = File.ReadAllBytes(args[1]);

			using (var output = new StreamWriter(Console.OpenStandardOutput(), new System.Text.UTF8Encoding(false), 1 << 16))
			{
				output.NewLine = "\n";

				for (int at = 0; at + 8 <= all.Length; at += 8)
					output.WriteLine(DynValue.NewNumber(BitConverter.ToDouble(all, at)).ToString());
			}

			return 0;
		}

		if (args[0] == "count")
		{
			Script script = NewScript(args[1]);
			script.Options.DebugPrint = text => { };
			var functions = new DynValue[Rows.Length + 1];
			functions[0] = script.DoString("local format = string.format return function() for i = 0, 999 do local s = i end end");

			for (int r = 0; r < Rows.Length; r++)
				functions[r + 1] = script.DoString("local format = string.format return function() for i = 0, 999 do " + Rows[r][1] + " end end");

			foreach (DynValue f in functions)
				for (int i = 0; i < 3; i++) script.Call(f);

			for (int r = 0; r <= Rows.Length; r++)
			{
				cg_zero();
				for (int i = 0; i < 10; i++) script.Call(functions[r]);
				cg_dump(r == 0 ? "row empty" : "row " + Rows[r - 1][0].Replace(' ', '_'));
			}

			return 0;
		}

		if (args[0] == "time")
			return Time(args[1], args.Length > 2 ? int.Parse(args[2]) : 300);

		Console.Error.WriteLine("numtext gen|texts|time");
		return 2;
	}

	// Each row: a loop of 1,000 conversions as a Lua function; the loop without the conversion is taken off.
	static readonly string[][] Rows =
	{
		new[] { "'score ' .. i (whole, 0 to 999)", "local s = 'score ' .. i" },
		new[] { "'score ' .. big (whole, 7 digits)", "local s = 'score ' .. (i + 1234567)" },
		new[] { "'x ' .. f (i * 0.25)", "local s = 'x ' .. i * 0.25" },
		new[] { "'x ' .. f (i * 0.1)", "local s = 'x ' .. i * 0.1" },
		new[] { "'x ' .. f (i / 3)", "local s = 'x ' .. i / 3" },
		new[] { "tostring(i)", "local s = tostring(i)" },
		new[] { "tostring(i * 0.25)", "local s = tostring(i * 0.25)" },
		new[] { "tostring(i * 0.1)", "local s = tostring(i * 0.1)" },
		new[] { "tostring(i / 3)", "local s = tostring(i / 3)" },
		new[] { "format('%.2f', i * 0.1)", "local s = format('%.2f', i * 0.1)" },
		new[] { "format('%.2f', i / 3)", "local s = format('%.2f', i / 3)" },
		new[] { "format('%d', i)", "local s = format('%d', i)" },
		new[] { "format('%5.1f%%', i / 7)", "local s = format('%5.1f%%', i / 7)" },
		new[] { "format('%s: %d', 'hp', i)", "local s = format('%s: %d', 'hp', i)" },
		new[] { "format('%.14g', i / 3)", "local s = format('%.14g', i / 3)" },
		new[] { "print(i) (to nowhere)", "print(i)" },
		new[] { "print(i * 0.1) (to nowhere)", "print(i * 0.1)" },
	};

	static long Bytes()
	{
#if NET8_0_OR_GREATER
		return GC.GetAllocatedBytesForCurrentThread();
#else
		return 0;
#endif
	}

	static double Run(Script script, DynValue f, int ms, out double bytes)
	{
		for (int i = 0; i < 30; i++) script.Call(f);
		double best = double.MaxValue;
		long calls = 0, before = Bytes();
		var all = Stopwatch.StartNew();

		while (all.ElapsedMilliseconds < ms)
		{
			var one = Stopwatch.StartNew();
			for (int i = 0; i < 20; i++) script.Call(f);
			best = Math.Min(best, one.Elapsed.TotalMilliseconds * 1e6 / 20000);
			calls += 20;
		}

		bytes = (Bytes() - before) / (calls * 1000.0);
		return best;
	}

	static int Time(string version, int ms)
	{
		Script script = NewScript(version);
		script.Options.DebugPrint = text => { };
		double emptyBytes;
		double empty = Run(script, script.DoString("local format = string.format return function() for i = 0, 999 do local s = i end end"), ms, out emptyBytes);
		Console.WriteLine("Lua {0}; ns and bytes for one conversion, best of runs of 20,000 (the empty loop, {1:F1} ns, is taken off)", version, empty);

		foreach (string[] row in Rows)
		{
			double bytes;
			double ns = Run(script, script.DoString("local format = string.format return function() for i = 0, 999 do " + row[1] + " end end"), ms, out bytes);
			Console.WriteLine("{0,-36} {1,8:F1} ns {2,7:F0} bytes", row[0], ns - empty, bytes - emptyBytes);
		}

		return 0;
	}
}
