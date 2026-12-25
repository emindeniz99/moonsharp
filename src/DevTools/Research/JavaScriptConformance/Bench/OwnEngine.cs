using System.Text;
using System.Text.RegularExpressions;
using JsEngine;
using JsEngine.Parsing;

namespace JavaScriptConformance;

/// <summary>
/// The engine of ../../JsEngine, whose sources are compiled in. What it says is "not there yet" is a <see cref="NotSupportedException"/> here, which the
/// runner counts apart from failures. So is the name of a part of the library that has not been written.
/// </summary>
sealed class OwnEngine : IEngine
{
	/// <summary>Limits of the engine itself; the worker processes have larger ones around it.</summary>
	const int TIME = 5000, MEMORY = 512 << 20;

	// What the standard defines on the global object: without it a test cannot say anything about the language.
	static readonly HashSet<string> s_Globals = new(("AggregateError Array ArrayBuffer AsyncDisposableStack Atomics BigInt BigInt64Array BigUint64Array Boolean DataView Date DisposableStack Error EvalError "
		+ "FinalizationRegistry Float16Array Float32Array Float64Array Function Infinity Int16Array Int32Array Int8Array Iterator JSON Map Math NaN Number Object Promise Proxy RangeError ReferenceError Reflect "
		+ "RegExp Set SharedArrayBuffer String SuppressedError Symbol SyntaxError TypeError URIError Uint16Array Uint32Array Uint8Array Uint8ClampedArray WeakMap WeakRef WeakSet decodeURI decodeURIComponent "
		+ "encodeURI encodeURIComponent escape eval globalThis isFinite isNaN parseFloat parseInt undefined unescape").Split(' '));

	static readonly Regex s_Name = new(@"^([A-Z]\w*)(?=: | \(|$)"), s_Missing = new(@"^ReferenceError: (\w+) is not defined");

	/// <summary>
	/// Whether a script sees what an earlier one declared, as the standard wants. While it does not, the harness and the test are one program, and
	/// a strict test makes the harness strict too, which is no trouble to it.
	/// </summary>
	static readonly bool s_Shares = Shares();

	static bool Shares()
	{
		var runtime = new Runtime();
		runtime.Evaluate("var a = 1; function b() { }");
		return runtime.TextOf(runtime.Evaluate("typeof a + typeof b")) == "numberfunction";
	}

	public string Name => "our engine";

	public IRealm Open(TestFile test, ITestFiles files, Action<string> print) => new Realm(test, files, print);

	sealed class Realm : IRealm
	{
		const string STRICT = "\"use strict\";\n";

		readonly Runtime m_Runtime = new() { TimeLimitMs = TIME, MemoryLimit = MEMORY };
		readonly StringBuilder m_Harness = new();

		// The test itself comes from here and not from the files, as it may be changed.
		string m_Main, m_MainText;

		public Realm(TestFile test, ITestFiles files, Action<string> print)
		{
			m_Runtime.ModuleLoader = (specifier, referrer) =>
			{
				string path = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(referrer.Length > 0 ? referrer : "/" + test.Path), specifier));
				string text = path == m_Main ? m_MainText : files.ReadText(path.TrimStart('/'));
				return text == null ? null : new ModuleSource { Name = path, Text = text };
			};
			Library.Buffers.Install(m_Runtime);
			Library.BigInts.Install(m_Runtime);
			m_Runtime.Define("print", (r, at, n, to) =>
			{
				print(n > 0 ? r.TextOf(r.Stack[at + 1]) : "undefined");
				return Undefined(r, to);
			});

			if (test.IsRaw)
				return;

			m_Runtime.Define("__evalScript", (r, at, n, to) =>
			{
				string source = r.TextOf(r.Stack[at + 1]);

				if (!CanRead(source, false, out ParseError error))
					return r.Fail("SyntaxError", error.Message);

				try
				{
					r.Error = Value.Undefined; // it still has the last one that a script caught
					Value result = r.Evaluate(source);
					r.Stack[to].Set(ref result);
					return true;
				}
				catch (JsError e)
				{
					return e.Message.StartsWith("SyntaxError: ") && r.Error.IsUndefined ? r.Fail("SyntaxError", e.Message.Substring(13)) : false; // else Error still has it
				}
			});
			m_Runtime.Define("__global", (r, at, n, to) =>
			{
				r.Stack[to].SetObject(Tag.Object, r.Global);
				return true;
			});
			m_Runtime.Define("__missing", (r, at, n, to) => throw new NotSupportedException("$262." + r.TextOf(r.Stack[at + 1]) + " is not there yet"));
			Load("""
				(function (transfer) { globalThis.$262 = {
					global: __global(),
					evalScript: __evalScript,
					gc: function () { },
					createRealm: function () { __missing("createRealm"); },
					detachArrayBuffer: function (b) { if (!b.detached) transfer.call(b); return null; },
					get agent() { __missing("agent"); },
					get AbstractModuleSource() { __missing("AbstractModuleSource"); }
				}; })(ArrayBuffer.prototype.transfer);
				""");
		}

		static bool Undefined(Runtime r, int to)
		{
			r.Stack[to].SetEmpty(Tag.Undefined);
			return true;
		}

		static bool CanRead(string source, bool module, out ParseError error) => Parser.Parse(source, new ParserOptions { Module = module }, out error) != null;

		public void RunHarness(string name, string source)
		{
			Load(source);

			if (!s_Shares && name == "doneprintHandle.js")
				m_Harness.Append("globalThis.$DONE = $DONE;\n"); // asyncHelpers.js looks for it there
		}

		void Load(string source)
		{
			if (s_Shares)
				Evaluate(source);
			else
				m_Harness.Append(source).Append("\n;");
		}

		public void RunScript(string source, string path)
		{
			if (!CanRead(source, false, out ParseError error))
				throw new ScriptError(Phase.Parse, "SyntaxError", error.Message);

			string text = (source.StartsWith(STRICT) ? STRICT : "") + m_Harness + source;
			JsFunction script = null;

			// What the compiler refuses, such as a wrong regular expression, is found before anything runs. A name that is taken belongs to the start of the script.
			try
			{
				script = Compiler.CompileScript(m_Runtime, text, false, false);
			}
			catch (JsError e) when (e.File != null)
			{
				throw new ScriptError(Phase.Parse, "SyntaxError", e.Message);
			}
			catch (JsError e)
			{
				throw new ScriptError(Phase.Runtime, "SyntaxError", e.Message);
			}

			Catch(Phase.Runtime, () => m_Runtime.CallFunction(script, Value.Of(m_Runtime.Global)));
		}

		public void RunModule(string source, string path)
		{
			if (!CanRead(source, true, out ParseError error))
				throw new ScriptError(Phase.Parse, "SyntaxError", error.Message);

			if (!s_Shares)
				ShareHarness();

			m_Main = "/" + path;
			m_MainText = source;
			Catch(Phase.AfterParse, () =>
			{
				JsObject promise = m_Runtime.ImportModule(m_Main);
				m_Runtime.RunJobs();

				if (m_Runtime.StateOf(promise, out Value error) == PromiseState.Rejected)
					throw new JsError(m_Runtime.TextOf(error));
			});
		}

		// A module cannot be joined with the harness: what the harness declares becomes properties of the global object.
		void ShareHarness()
		{
			string names = string.Join(" ", Regex.Matches(m_Harness.ToString(), @"^(?:async )?(?:function\*? |var |let |const |class )([\w$]+)", RegexOptions.Multiline).Select(x => x.Groups[1].Value).Distinct()
				.Select(x => "globalThis." + x + " = " + x + ";"));
			Evaluate(m_Harness + names);
		}

		void Evaluate(string source) => Catch(Phase.Runtime, () => m_Runtime.Evaluate(source));

		static void Catch(Phase phase, Action action)
		{
			try
			{
				action();
			}
			catch (JsError e)
			{
				Match missing = s_Missing.Match(e.Message), name = s_Name.Match(e.Message);

				if (missing.Success && s_Globals.Contains(missing.Groups[1].Value))
					throw new NotSupportedException(missing.Groups[1].Value + " is not there yet");

				if (e.Message.Contains("there yet") || e.Message.Contains("this trial has no") || e.Message.Contains("are there for arrays only"))
					throw new NotSupportedException(e.Message);

				throw new ScriptError(phase, name.Success ? name.Value : null, e.Message);
			}
		}

		public bool RunJobs()
		{
			Catch(Phase.Runtime, () => m_Runtime.RunJobs());
			return false; // nothing comes from outside
		}

		public void Dispose() { }
	}
}
