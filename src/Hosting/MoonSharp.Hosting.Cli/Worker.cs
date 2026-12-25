using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace MoonSharp.Hosting.Cli
{
	/// <summary>
	/// A long-running worker that a JVM (or any other process) drives over stdin/stdout.
	///
	/// Each request is one line of JSON:
	///   { "id": 1, "op": "load", "context": "c1", "module": "offers", "source": "..." }
	///   { "id": 2, "op": "invoke", "context": "c1", "module": "offers", "function": "select", "args": [ ... ] }
	///   { "id": 3, "op": "create", "context": "c2", "int64": true, "luau": true, "lua": "5.2", "allowBytecode": true, "instructionLimit": 1000000,
	///     "timeLimitMs": 100, "memoryLimit": 67108864 }
	///   ops: create, load, invoke, run, validate, unload, dispose, version
	/// "create" makes a context (replacing any context of that name), optionally with the int64 and uint64
	/// modules, with the version of the language ("5.5", the default, or "5.2") and with limits
	/// (ScriptHost.InstructionLimit, TimeLimitMs and MemoryLimit). A request that names a
	/// context that was not created, or was disposed, is an error. A request without "context" goes to the
	/// default context, which is there from its first use and has no limits unless "create" without a name
	/// made it.
	/// Each response is one line: { "id": 1, "result": { ...ScriptHost envelope... } }
	/// The worker answers requests in order. Run several workers for parallelism.
	/// It ends when its input ends, also when a script runs on after that (Watch).
	/// </summary>
	public sealed class Worker
	{
		readonly TextReader m_In;
		readonly TextWriter m_Out;
		readonly Dictionary<string, ScriptHost> m_Contexts = new Dictionary<string, ScriptHost>();
		ScriptHost m_Default; // of the requests that name no context
		readonly Queue<string> m_Ahead = new Queue<string>(); // what Watch has read; under the lock of m_In, as every read
		volatile int m_Step; // odd while a request is handled

		public Worker(TextReader input, TextWriter output)
		{
			m_In = input;
			m_Out = output;
		}

		public int Serve()
		{
			new Thread(Watch) { IsBackground = true }.Start();
			string line;

			while ((line = NextLine()) != null)
			{
				if (line.Length == 0)
					continue;

				m_Step++;
				string reply = Handle(line);
				m_Step++;
				m_Out.Write(reply);
				m_Out.Write('\n');
				m_Out.Flush();
			}

			return 0;
		}

		string NextLine()
		{
			lock (m_In)
				return m_Ahead.Count > 0 ? m_Ahead.Dequeue() : m_In.ReadLine();
		}

		// A killed JVM closes the input, which Serve sees after the call that runs; an endless script used a processor
		// for ever. So while one call runs, this thread reads on. A call that goes on for 5 s after the end of the input
		// ends the process. Serve reads for itself otherwise: handing every line to another thread costs time.
		void Watch()
		{
			bool ended = false;
			int last = 0;

			while (true)
			{
				Thread.Sleep(5000);
				int step = m_Step;

				if (step % 2 == 0)
					continue;

				if (ended && step == last)
				{
					Console.Error.WriteLine("the input ended, and a call did not end in the 5 seconds after that");
					Environment.Exit(1);
				}

				last = step;

				lock (m_In)
				{
					while (!ended && m_Step == step)
					{
						string line = m_In.ReadLine();
						ended = line == null;
						m_Ahead.Enqueue(line);
					}
				}
			}
		}

		public string Handle(string line)
		{
			string id = "null";
			string result;

			try
			{
				Dictionary<string, string> request = ReadRequest(line);
				id = request.GetValueOrDefault("id") ?? "null";
				result = Dispatch(request);
			}
			catch (Exception ex)
			{
				var sb = new StringBuilder("{\"ok\":false,\"error\":{\"kind\":\"host\",\"message\":");
				LuaJson.WriteString(ex.GetType().Name + ": " + ex.Message, sb);
				sb.Append(",\"chunk\":null,\"line\":null,\"column\":null,\"endLine\":null,\"endColumn\":null,\"variable\":null,\"stack\":[],\"frames\":[]},\"output\":\"\"}");
				result = sb.ToString();
			}

			return "{\"id\":" + id + ",\"result\":" + result + "}";
		}

		/// <summary>
		/// The fields of a request as JSON text, in one pass. A JsonNode of the line takes time that grows with
		/// its length times its depth: a line of 2 MB of brackets kept the worker busy for a quarter of an hour.
		/// The values of args and input are read by LuaJson, which has the depth limit of the contract.
		/// </summary>
		static Dictionary<string, string> ReadRequest(string line)
		{
			byte[] utf8 = Encoding.UTF8.GetBytes(line);
			var reader = new Utf8JsonReader(utf8, new JsonReaderOptions { MaxDepth = int.MaxValue });
			var fields = new Dictionary<string, string>();
			reader.Read();

			if (reader.TokenType != JsonTokenType.StartObject)
				throw new InvalidDataException("a request is a JSON object");

			while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
			{
				string name = reader.GetString();
				reader.Read();
				int start = (int)reader.TokenStartIndex;
				bool isNull = reader.TokenType == JsonTokenType.Null;
				reader.Skip();

				// Two programs that read the same line must not see two requests in it.
				if (fields.ContainsKey(name))
					throw new InvalidDataException("the field '" + name + "' is there twice");

				fields[name] = isNull ? null : Encoding.UTF8.GetString(utf8, start, (int)reader.BytesConsumed - start);
			}

			reader.Read(); // nothing may follow the object
			return fields;
		}

		static string Text(Dictionary<string, string> r, string name)
		{
			string json = r.GetValueOrDefault(name);

			if (json == null)
				return null;

			var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(json));
			reader.Read();
			return reader.TokenType == JsonTokenType.String ? reader.GetString() : throw new InvalidDataException("'" + name + "' must be a string");
		}

		static bool Flag(Dictionary<string, string> r, string name)
		{
			return bool.Parse(r.GetValueOrDefault(name) ?? "false");
		}

		static long Integer(Dictionary<string, string> r, string name)
		{
			return long.Parse(r.GetValueOrDefault(name) ?? "0", NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
		}

		// What each operation reads, besides id, op and context.
		static readonly Dictionary<string, string[]> s_Fields = new Dictionary<string, string[]>
		{
			["version"] = Array.Empty<string>(),
			["create"] = new[] { "int64", "luau", "lua", "allowBytecode", "instructionLimit", "timeLimitMs", "memoryLimit" },
			["dispose"] = Array.Empty<string>(),
			["unload"] = new[] { "module" },
			["load"] = new[] { "module", "source" },
			["invoke"] = new[] { "module", "function", "args", "argsJson" },
			["run"] = new[] { "chunk", "source", "input", "inputJson" },
			["validate"] = new[] { "chunk", "source" },
		};

		// A field that nothing reads is an error: a context without the limit that "memorylimit" was meant to
		// set looks the same as one with it.
		static void CheckFields(string op, Dictionary<string, string> r)
		{
			if (op == null || !s_Fields.TryGetValue(op, out string[] known))
				throw new InvalidDataException("unknown op '" + op + "'");

			foreach (string name in r.Keys)
				if (name != "id" && name != "op" && name != "context" && Array.IndexOf(known, name) < 0)
					throw new InvalidDataException("'" + op + "' has no field '" + name + "'"
						+ (known.Length > 0 ? ", its fields are " + string.Join(", ", known) : ""));

			foreach (string name in new[] { "module", "source", "function" })
				if (Array.IndexOf(known, name) >= 0 && r.GetValueOrDefault(name) == null)
					throw new InvalidDataException("'" + op + "' needs the field '" + name + "'");
		}

		string Dispatch(Dictionary<string, string> r)
		{
			string op = Text(r, "op");
			CheckFields(op, r);
			string contextId = Text(r, "context");

			switch (op)
			{
				case "version":
					return Ok("\"" + ScriptHost.EngineVersion + "\"");
				case "create":
					var host = new ScriptHost(new ScriptHostOptions
					{
						Int64 = Flag(r, "int64"),
						Luau = Flag(r, "luau"),
						LanguageVersion = ScriptHost.ParseLuaVersion(Text(r, "lua")),
						AllowBytecode = Flag(r, "allowBytecode"),
					});
					host.InstructionLimit = Integer(r, "instructionLimit");
					host.TimeLimitMs = checked((int)Integer(r, "timeLimitMs"));
					host.MemoryLimit = Integer(r, "memoryLimit");

					if (contextId != null)
						m_Contexts[contextId] = host;
					else
						m_Default = host;

					return Ok("true");
				case "dispose":
					bool was = contextId != null ? m_Contexts.Remove(contextId) : m_Default != null;

					if (contextId == null)
						m_Default = null;

					return Ok(was ? "true" : "false");
				case "unload":
					return Ok(Context(contextId).Unload(Text(r, "module")) ? "true" : "false");
				case "load":
					return Context(contextId).Load(Text(r, "module"), Text(r, "source"));
				case "invoke":
					return Context(contextId).Invoke(Text(r, "module"), Text(r, "function"), Raw(r, "args") ?? "[]");
				case "run":
					return Context(contextId).Run(Text(r, "chunk") ?? "chunk", Text(r, "source"), Raw(r, "input"));
				case "validate":
					return Context(contextId).Validate(Text(r, "chunk") ?? "chunk", Text(r, "source"));
				default:
					throw new InvalidDataException("unknown op '" + op + "'");
			}
		}

		// Accepts either embedded JSON ("args": [...]) or JSON text ("argsJson": "[...]"). Embedded values
		// keep their original number text, so integers beyond 2^53 still reach the host's range check.
		static string Raw(Dictionary<string, string> r, string name)
		{
			return Text(r, name + "Json") ?? r.GetValueOrDefault(name);
		}

		// The context of a request. A name that no create made is a mistake or a request that came after dispose:
		// a context made for it here would have none of the limits that the host gave the one it meant.
		ScriptHost Context(string id)
		{
			if (id == null)
				return m_Default ?? (m_Default = new ScriptHost());

			ScriptHost host;

			if (!m_Contexts.TryGetValue(id, out host))
				throw new InvalidDataException("script context '" + id + "' does not exist: 'create' makes it");

			return host;
		}

		static string Ok(string valueJson)
		{
			return "{\"ok\":true,\"value\":" + valueJson + ",\"output\":\"\",\"timing\":{}}";
		}
	}
}
