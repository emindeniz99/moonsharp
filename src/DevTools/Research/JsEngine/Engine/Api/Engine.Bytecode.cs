using System;
using System.IO;
using System.Runtime.ExceptionServices;

namespace JsEngine
{
	/// <summary>What <see cref="CompiledScript.Save"/> writes besides the code itself. Each has what the one before it has.</summary>
	public enum JsBytecode
	{
		/// <summary>Only the code: an error names the file and no line.</summary>
		Code,
		/// <summary>Errors have their line and column.</summary>
		Places,
		/// <summary>The text of the script too: errors name what was called, functions show their text, and a debugger, <see cref="Engine.Reload"/> and <c>eval</c> work.</summary>
		Source,
	}

	public sealed partial class Engine
	{
		/// <summary>
		/// Reads a module without running it and without what it imports, only to <see cref="CompiledScript.Save"/> it. <see cref="EngineOptions.ModuleLoader"/> gives the bytes to an engine as
		/// <c>new JsSource(name, bytes)</c>. A mistake in its syntax is an exception here.
		/// </summary>
		public CompiledScript CompileModule(string code, string name)
		{
			if (code == null || name == null)
				throw new ArgumentNullException(code == null ? nameof(code) : nameof(name));

			return Compile(code, null, name, new Module { Name = name });
		}

		/// <summary>
		/// What <see cref="CompiledScript.Save"/> wrote, without reading any text. A JsException if it is damaged or from another version of the engine: see <see cref="CanLoad"/>. The bytes are read
		/// while the script runs, so they must not change. They can do what a text can do and are as little to be trusted: take them only from whom you would take a script.
		/// </summary>
		public CompiledScript Load(byte[] bytes)
		{
			if (bytes == null)
				throw new ArgumentNullException(nameof(bytes));

			return Compile(null, bytes, null, null, BytecodeLoader);
		}

		internal static BytecodeLoader BytecodeLoader { get { return (Runtime r, byte[] bytes, string name, Module into, out string text, out bool isTypeScript, out string fileName) => r.LoadBytecode(bytes, name, into, out text, out isTypeScript, out fileName); } }

		/// <summary>Whether these bytes are from <see cref="CompiledScript.Save"/> of a version whose files this one reads. If not, give the engine the text. Damage is found only by <see cref="Load"/>.</summary>
		public static bool CanLoad(byte[] bytes) { return bytes != null && BytecodeFile.VersionOf(bytes) == Bytecode.Version; }

		// What a function of a damaged file did, as an error; an exception of the host's own code goes on as it is.
		JsException DamageIn(Exception e)
		{
			if (m_Runtime == null || !m_Runtime.HasBytecode || m_Runtime.InHost || e is OutOfMemoryException || e is JsException)
				ExceptionDispatchInfo.Capture(e).Throw();

			string text = e is DamagedException ? e.Message : "The bytecode of a script is damaged";
			return new JsException(new JsError(text) { Text = text, ScriptStack = "" }, default(JsValue), false, e);
		}

		// What came from a file is read to its end for that, and can be wrong.
		internal byte[] Write(JsFunction script, Module module, JsBytecode parts)
		{
			Hold();
			Runtime r = Used;
			Entry entry = r.Open(); // functions that nobody has called yet are compiled here
			Exception damage;
			JsException limit = null;

			try { return AsFile(script, module, parts); }
			catch (Exception e) { damage = e; }
			finally
			{
				if (r.IsStopped)
					limit = r.ExceptionFor(this, r.Error, true);

				r.Close(ref entry);
				LetGo();
			}

			if (limit != null)
				throw limit;

			if (damage is JsError)
				throw new JsException((JsError)damage, default(JsValue), false, null);

			if (damage is InvalidOperationException) // what the host may not do
				ExceptionDispatchInfo.Capture(damage).Throw();

			throw DamageIn(damage);
		}

		byte[] AsFile(JsFunction script, Module module, JsBytecode parts)
		{
			FunctionCode code = module != null ? module.Code : script.Code;

			if (code.Debug == null)
				BytecodeFile.ReadAll(Used, code);

			FunctionCode evals = Evals(code);

			if (evals == null)
				return BytecodeWriter.Write(Used, code, module, parts);

			if (parts == JsBytecode.Source && code.Source != null)
				return BytecodeWriter.WriteText(code.Source, code.File, module != null);

			int pc = Array.FindIndex(evals.Code, i => i.Op == Op.Site), line, column;
			Places.LineOf(evals, Places.Find(evals.Places, pc), out line, out column);
			throw new JsException(Compiler.Refused(new Parsing.ParseError { Message = "eval(..) by its name reads the variables around it and needs the text of the script: save it with JsBytecode.Source", Line = line, Column = column }, code.File),
				default(JsValue), false, null);
		}

		// The first function in it that calls eval by its name.
		static FunctionCode Evals(FunctionCode code)
		{
			if (code.Sites.Length > 0)
				return code;

			foreach (FunctionCode inner in code.Functions)
			{
				FunctionCode found = Evals(inner);

				if (found != null)
					return found;
			}

			return null;
		}
	}

	sealed partial class Runtime
	{
		public bool HasBytecode; // some of its code came from a file, so that an exception of .NET can be the file's fault
		public bool InHost; // what runs now is not the engine

		// The script or the module (into) of a file. Null: Error says why. A file that has its text can give that instead.
		public JsFunction LoadBytecode(byte[] bytes, string name, Module into, out string text, out bool isTypeScript, out string fileName)
		{
			string wrong = null;
			JsFunction made = null;
			text = null;
			isTypeScript = false;
			fileName = name;

			// What is made of a file while it is read: some of it is there until its first function has run.
			if (!Room(200 + 2L * bytes.Length))
				return null;

			try
			{
				var file = new BytecodeFile(this, bytes, name);
				fileName = file.Name;

				if (file.IsModule != (into != null))
					wrong = file.Name + (into != null ? " is bytecode of a script and not of a module" : " is bytecode of a module: give it to EngineOptions.ModuleLoader");
				else if (file.IsText || (m_Debugger != null || HotReload || HeapRecorder != null) && file.Source != null)
				{
					text = file.Source;
					isTypeScript = file.IsTypeScript;
				}
				else
				{
					HasBytecode = true;
					made = into == null ? file.Script() : file.Into(into) ? s_IsThere : null;

					if (made == null)
						return null; // a limit
				}
			}
			catch (JsError e)
			{
				wrong = e.Text ?? e.Message; // a name that is declared already
			}
			catch (DamagedException e)
			{
				wrong = e.Message;
			}
			catch (Exception e) when (!(e is OutOfMemoryException))
			{
				wrong = "The bytecode" + (name != null ? " of " + name : "") + " is damaged";
			}

			return wrong == null ? made : FailLoad(wrong);
		}

		public CodeCache Cache; // or null

		// The code of a script, or of a module into this one, from the cache or by the compiler. parameters: as for Compiler.CompileScript. seen: is called with each function that is
		// read later. Null: a limit.
		public JsFunction CodeOf(string text, bool isTypeScript, string name, Module into, string[] parameters = null, Action<FunctionCode> seen = null)
		{
			JsError refused;
			JsFunction made = CodeOf(text, isTypeScript, name, into, parameters, seen, out refused);

			if (refused != null)
				throw refused;

			return made;
		}

		// refused: what is wrong with the text, for who gives the error to a script.
		public JsFunction CodeOf(string text, bool isTypeScript, string name, Module into, string[] parameters, Action<FunctionCode> seen, out JsError refused)
		{
			refused = null;
			object wanted = null;
			JsFunction made = null;

			// A debugger, Reload and a HeapRecorder need what only the compiler knows.
			if (Cache != null && text.Length >= CodeCache.Shortest && m_Debugger == null && !HotReload && HeapRecorder == null)
				made = Cache.Find(this, text, isTypeScript, name, into, parameters, parameters != null ? string.Join(",", parameters) : JsxFormOf(this, name), seen, out wanted);

			if (made != null || m_Stopped || !MayCompile(text))
				return made;

			if (into != null)
			{
				refused = Compiler.TryCompileModule(this, into, text, isTypeScript);
				made = s_IsThere;
			}
			else
				made = Compiler.CompileScript(this, text, isTypeScript, false, name, null, parameters, out refused);

			if (refused != null)
				return null;

			if (wanted != null)
				Cache.Keep(wanted);

			return made;
		}

		static readonly JsFunction s_IsThere = new JsFunction(); // what a loader gives for a module: that it is there

		// What an earlier start has kept for this text. Null: it is another one, or damaged, and nothing has happened.
		public JsFunction LoadKept(byte[] bytes, string text, bool isTypeScript, string name, Module into, bool isPackage, Action<FunctionCode> seen)
		{
			if (!Room(200 + 2L * bytes.Length))
				return null;

			try
			{
				var file = new BytecodeFile(this, bytes, name);

				if (file.IsText || file.IsModule != (into != null) || file.IsTypeScript != isTypeScript || !file.IsOf(text))
					return null;

				HasBytecode = true;
				file.IsPackage = isPackage;
				file.Seen = seen;

				if (into == null)
					return file.Script();

				var m = new Module { Name = name };

				if (!file.Into(m))
					return null;

				into.Take(m);
				return s_IsThere;
			}
			catch (Exception e) when (!(e is OutOfMemoryException))
			{
				return null; // the compiler says it better, if it is the text's fault: a name that is declared already
			}
		}

		JsFunction FailLoad(string wrong)
		{
			Fail(wrong.StartsWith("SyntaxError: ", StringComparison.Ordinal) ? "SyntaxError" : "Error", wrong.StartsWith("SyntaxError: ", StringComparison.Ordinal) ? wrong.Substring(13) : wrong);
			return null;
		}
	}
}
