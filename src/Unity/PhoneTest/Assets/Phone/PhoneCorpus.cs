using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using MoonSharp.Hosting;

namespace MoonSharp.PhoneTest
{
	/// <summary>
	/// Runs one suite of the conformance corpus (src/Hosting/fixtures) through ScriptHost, with the comparison
	/// of FixtureRunner.cs. A phone has no known failures: every case must pass.
	/// </summary>
	public static class PhoneCorpus
	{
		/// <param name="read">The text of a file of src/Hosting/fixtures, such as "scripts/offers.lua".</param>
		/// <returns>The number of cases; a failure is an exception with the first ones.</returns>
		public static string Run(string file, Func<string, string> read)
		{
			PhoneJson suite = PhoneJson.Parse(read(file));
			PhoneJson context = suite["context"] ?? new PhoneJson();
			PhoneJson lua = context["lua"];

			// A suite that names a list of versions holds in each of them, and runs in each.
			if (lua == null || lua.Items == null)
				return Run(suite, context, lua == null ? null : lua.Text, read);

			string results = "";

			foreach (PhoneJson version in lua.Items)
				results += (results.Length > 0 ? ", " : "") + "Lua " + version.Text + ": " + Run(suite, context, version.Text, read);

			return results;
		}

		static string Run(PhoneJson suite, PhoneJson context, string lua, Func<string, string> read)
		{
			ScriptHost host = new ScriptHost(new ScriptHostOptions
			{
				Int64 = context.True("int64"),
				Luau = context.True("luau"),
				LanguageVersion = ScriptHost.ParseLuaVersion(lua),
				AllowBytecode = context.True("allowBytecode"),
			});
			host.InstructionLimit = context.Long("instructionLimit");
			host.TimeLimitMs = (int)context.Long("timeLimitMs");
			host.MemoryLimit = context.Long("memoryLimit");
			var failures = new List<string>();

			if (suite["modules"] != null)
			{
				foreach (KeyValuePair<string, PhoneJson> module in suite["modules"].Fields)
				{
					PhoneJson loaded = PhoneJson.Parse(host.Load(module.Key, read(module.Value.Text)));
					if (!loaded.True("ok"))
						failures.Add("load " + module.Key + ": " + loaded["error"].Raw);
				}
			}

			foreach (PhoneJson c in suite["cases"].Items)
			{
				string detail;
				try
				{
					string envelope = Execute(host, c);
					detail = host.MemoryLimit > 0 && envelope.Length > host.MemoryLimit + 1000
						? "the reply has " + envelope.Length + " characters, more than the memory limit allows"
						: Check(c, PhoneJson.Parse(envelope));
				}
				catch (Exception ex)
				{
					detail = ex.GetType().Name + ": " + ex.Message;
				}
				if (detail != null)
					failures.Add(c.Str("name") + ": " + detail);
			}

			int count = suite["cases"].Items.Count;
			if (failures.Count > 0)
				throw new Exception(failures.Count + " of " + count + " cases: " + string.Join(" | ", failures.ToArray()));
			return count + " cases";
		}

		static string Execute(ScriptHost host, PhoneJson c)
		{
			string op = c.Str("op") ?? "invoke", chunk = c.Str("chunk") ?? c.Str("name");
			switch (op)
			{
				case "invoke":
					return host.Invoke(c.Str("module"), c.Str("function"), c.Str("argsJson") ?? (c["args"] == null ? "[]" : c["args"].Raw));
				case "load":
					return host.Load(chunk, Source(c));
				case "validate":
					return host.Validate(chunk, Source(c));
				case "run":
					return host.Run(chunk, Source(c), c.Str("inputJson") ?? (c["input"] == null ? null : c["input"].Raw));
				default:
					throw new ArgumentException("unknown op '" + op + "'");
			}
		}

		// "repeat" makes a long source of a short one.
		static string Source(PhoneJson c)
		{
			return new StringBuilder().Insert(0, c.Str("source"), Math.Max(1, (int)c.Long("repeat"))).ToString();
		}

		static string Check(PhoneJson c, PhoneJson envelope)
		{
			PhoneJson want = c["expectError"], error = envelope["error"];
			bool ok = envelope.True("ok");
			string output = c.Str("expectOutput"), errorChunk = want == null ? null : want.Str("chunk");
			if (output != null && output != envelope.Str("output"))
				return "output: expected \"" + output + "\", got " + Show(envelope["output"]);
			if (want == null)
				return ok ? Diff(c["expect"], envelope["value"], "$") : "unexpected error: " + error.Raw;
			if (ok)
				return "expected an error, got " + Show(envelope["value"]);

			string kind = want.Str("kind"), contains = want.Str("messageContains");
			if (kind != null && kind != error.Str("kind"))
				return "error kind: expected " + kind + ", got " + error.Raw;
			if (contains != null && error.Str("message").IndexOf(contains, StringComparison.Ordinal) < 0)
				return "error message: expected to contain \"" + contains + "\", got \"" + error.Str("message") + "\"";
			if (want["line"] != null && (error["line"] == null || error["line"].Raw != want["line"].Raw))
				return "error line: expected " + want["line"].Raw + ", got " + Show(error["line"]);
			if (errorChunk != null && errorChunk != error.Str("chunk"))
				return "error chunk: expected " + errorChunk + ", got " + Show(error["chunk"]);
			return null;
		}

		static string Diff(PhoneJson expected, PhoneJson actual, string path)
		{
			PhoneJson.Type kind = expected == null ? PhoneJson.Type.Null : expected.Kind;
			bool same = kind == (actual == null ? PhoneJson.Type.Null : actual.Kind);

			if (same && kind == PhoneJson.Type.Object)
			{
				foreach (KeyValuePair<string, PhoneJson> p in expected.Fields)
				{
					if (!actual.Fields.ContainsKey(p.Key))
						return path + "." + p.Key + ": missing (expected " + Show(p.Value) + ")";
					string d = Diff(p.Value, actual[p.Key], path + "." + p.Key);
					if (d != null) return d;
				}
				foreach (KeyValuePair<string, PhoneJson> p in actual.Fields)
					if (!expected.Fields.ContainsKey(p.Key))
						return path + "." + p.Key + ": unexpected key (value " + Show(p.Value) + ")";
				return null;
			}

			if (same && kind == PhoneJson.Type.Array)
			{
				if (expected.Items.Count != actual.Items.Count)
					return path + ": expected " + expected.Items.Count + " items, got " + actual.Items.Count;
				for (int i = 0; i < expected.Items.Count; i++)
				{
					string d = Diff(expected.Items[i], actual.Items[i], path + "[" + i + "]");
					if (d != null) return d;
				}
				return null;
			}

			if (same && kind == PhoneJson.Type.Number) same = NumbersEqual(expected.Raw, actual.Raw);
			else if (same && kind == PhoneJson.Type.String) same = expected.Text == actual.Text;
			else if (same && kind == PhoneJson.Type.Bool) same = expected.Raw == actual.Raw;
			return same ? null : path + ": expected " + Show(expected) + ", got " + Show(actual);
		}

		static bool NumbersEqual(string a, string b)
		{
			// 0.3333333333333333 and Mono's 0.33333333333333331 are the same double. Without a fraction every digit
			// counts: the int64 suite has integers that no double holds.
			if (a.IndexOf('.') >= 0 && b.IndexOf('.') >= 0)
				return double.Parse(a, CultureInfo.InvariantCulture) == double.Parse(b, CultureInfo.InvariantCulture);
			decimal da, db;
			if (decimal.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out da) &&
				decimal.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out db))
				return da == db;
			return double.Parse(a, CultureInfo.InvariantCulture) == double.Parse(b, CultureInfo.InvariantCulture);
		}

		static string Show(PhoneJson v) { return v == null ? "null" : v.Raw; }
	}
}
