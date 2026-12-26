using System;
using System.IO;

namespace JsEngine
{
	/// <summary>A script that <see cref="Engine.Compile"/> has read, for the engine that read it.</summary>
	public sealed class CompiledScript
	{
		readonly Engine m_Engine;
		readonly JsFunction m_Function;
		readonly Module m_Module; // from CompileModule, else null

		internal CompiledScript(Engine engine, JsFunction function, Module module)
		{
			m_Engine = engine;
			m_Function = function;
			m_Module = module;
		}

		/// <summary>Runs it, and gives the value of its last expression. It can run many times.</summary>
		public JsValue Run() { return m_Module == null ? m_Engine.RunScript(m_Function) : throw new InvalidOperationException("a module is run by Engine.Import"); }

		/// <summary>
		/// Writes the compiled code, for <see cref="Engine.Load"/> or <see cref="JsSource"/> in an engine of the same version: that one needs no parser, no compiler and less time. The same script gives the
		/// same bytes.
		/// </summary>
		public void Save(Stream stream, JsBytecode parts = JsBytecode.Places)
		{
			if (stream == null)
				throw new ArgumentNullException(nameof(stream));

			byte[] bytes = m_Engine.Write(m_Function, m_Module, parts);
			stream.Write(bytes, 0, bytes.Length);
		}
	}

	/// <summary>A function of C# that scripts call: <see cref="Engine.NewFunction"/>.</summary>
	public delegate JsValue JsCallback(JsArguments arguments);

	/// <summary>What a script gave a function of C#. Only for the time of the call.</summary>
	public readonly ref struct JsArguments
	{
		readonly int m_At;

		internal JsArguments(Engine engine, int at, int count)
		{
			Engine = engine;
			m_At = at;
			Count = count;
		}

		/// <summary>The engine that calls.</summary>
		public Engine Engine { get; }

		/// <summary>How many arguments there are.</summary>
		public int Count { get; }

		/// <summary>An argument, undefined if the script gave fewer.</summary>
		public JsValue this[int index]
		{
			get { return index < 0 ? throw new ArgumentOutOfRangeException(nameof(index)) : index < Count ? new JsValue(Engine, Engine.Used.Stack[m_At + 1 + index]) : default(JsValue); }
		}

		/// <summary>The object before the point in <c>object.name()</c>.</summary>
		public JsValue This { get { return new JsValue(Engine, Engine.Used.Stack[m_At]); } }
	}

	/// <summary>A promise that C# settles: <see cref="Engine.NewPromise"/>. What waits for it goes on in the next <see cref="Engine.Tick"/>.</summary>
	public sealed class JsPromise
	{
		readonly Engine m_Engine;
		readonly JsObject m_Promise;

		internal JsPromise(Engine engine, JsObject promise)
		{
			m_Engine = engine;
			m_Promise = promise;
		}

		/// <summary>The promise, to give to a script.</summary>
		public JsValue Value { get { return new JsValue(m_Engine, JsEngine.Value.Of(m_Promise)); } }

		/// <summary>It has succeeded. Only the first call of this or <see cref="Reject"/> counts.</summary>
		public void Resolve(JsValue result = default(JsValue)) { m_Engine.Settle(m_Promise, true, result); }

		/// <summary>It has failed: the script gets an Error with this message.</summary>
		public void Reject(string message) { m_Engine.Settle(m_Promise, false, message ?? ""); }

		// With what a script threw.
		internal void RejectWith(JsValue reason) { m_Engine.RejectWith(m_Promise, reason); }
	}

	/// <summary>An error that no script caught, or a mistake in the syntax of one. <see cref="Exception.Message"/> has the place in it.</summary>
	public sealed class JsException : Exception
	{
		internal JsException(JsError error, JsValue value, bool isLimit, Exception inner) : base(error.Message, inner)
		{
			ErrorText = error.Text ?? error.Message;
			FileName = error.File ?? "";
			Line = error.Line;
			Column = error.Column;
			ScriptStack = error.ScriptStack ?? "";
			Value = value;
			IsLimit = isLimit;
		}

		/// <summary>What the error says without the place, such as "TypeError: x is not a function".</summary>
		public string ErrorText { get; }

		/// <summary>The file with the mistake, "" if nobody knows.</summary>
		public string FileName { get; }

		/// <summary>The line, from 1; 0 if nobody knows.</summary>
		public int Line { get; }

		/// <summary>The column, from 1; 0 if nobody knows.</summary>
		public int Column { get; }

		/// <summary>The functions of the script that were running, one in a line.</summary>
		public string ScriptStack { get; }

		/// <summary>The functions of the script, before those of C#. Debug.LogException of Unity shows them, with links if the names of the files are paths in the project.</summary>
		public override string StackTrace { get { return JsError.LinesFor(ScriptStack) + base.StackTrace; } }

		/// <summary>What the script threw, mostly an Error object. Undefined for a mistake in the syntax.</summary>
		public JsValue Value { get; }

		/// <summary>The time or the memory limit has ended the call.</summary>
		public bool IsLimit { get; }
	}
}
