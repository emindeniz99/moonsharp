using System;
using System.Collections.Generic;
using System.Diagnostics;
using JsEngine.Generated;

namespace JsEngine
{
	/// <summary>
	/// A JavaScript engine: its own globals, library and limits. Several can live beside each other and share nothing. One thread at a time may use an
	/// engine and its values; it may be made on one thread and used on another later.
	/// </summary>
	public sealed partial class Engine : IDisposable
	{
		readonly Action<JsException> m_UnhandledError;
		Runtime m_Runtime; // null after Dispose
		int m_Thread; // that is in a call, 0: none

		/// <summary>Of the package and all its assemblies. A part that comes later says which one it needs: <c>JsPartList</c>.</summary>
		public static Version Version { get { return new Version(0, 1, 0); } }

		/// <summary>An engine with the whole standard library but what <see cref="EngineOptions.Libraries"/> adds, and without limits.</summary>
		public Engine() : this(new EngineOptions()) { }

		// For the tests, around a runtime that they made.
		internal Engine(Runtime runtime) { m_Runtime = runtime; }

		/// <summary>An engine with these options. What is changed in them later has no effect.</summary>
		public Engine(EngineOptions options)
		{
			if (options == null)
				throw new ArgumentNullException(nameof(options));

			m_UnhandledError = options.UnhandledError;
			var r = new Runtime
			{
				TimeLimitMs = options.TimeLimitMs, TimeZoneMinutes = options.TimeZoneMinutes, TimeZoneName = options.TimeZoneName ?? ""
			};
#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD
			r.HotReload = options.HotReload;
#endif

			if (options.RandomSeed != null)
				r.RandomSeed = options.RandomSeed.Value;

			if (options.ModuleLoader != null)
			{
				Func<string, string, JsSource> loader = options.ModuleLoader;
				r.ModuleLoader = (specifier, referrer) =>
				{
					r.InHost = true;
					JsSource source = loader(specifier, referrer);
					r.InHost = false;
					return source == null ? null : new ModuleSource { Name = source.Name, Text = source.Code, Bytes = source.Bytecode, Loader = source.Loader, IsTypeScript = IsTypeScript(source.Name) };
				};
			}

			if (options.Console != null)
			{
				Action<ConsoleLevel, string> console = options.Console;
				r.Console = (level, text) =>
				{
					r.InHost = true;
					console(level, text);
					r.InHost = false;
				};
			}

			r.SetupTimers();
			r.SetupAbort();

			foreach (JsLibrary library in options.Libraries)
				library.Install(r);

			// Last: what every engine has does not count.
			if (options.MemoryLimit > 0)
			{
				long held;
				new MemoryMeter().Measure(r, long.MaxValue, out held);
				r.MemoryLimit = options.MemoryLimit + held;
			}

			r.Cache = options.Cache?.Code;
			m_Runtime = r;
		}

		/// <summary>
		/// globalThis: functions and <c>var</c> of scripts are its properties, and what C# puts there every script sees. <c>let</c>, <c>const</c> and
		/// <c>class</c> at the top of a script are not in it; <c>Run("name")</c> gives them.
		/// </summary>
		public JsValue Global { get { return new JsValue(this, Value.Of(Used.Global)); } }

		/// <summary>Runs a script and gives the value of its last expression. A name that ends in .ts, .tsx, .mts or .cts makes it TypeScript, whose types are left out.</summary>
		/// <param name="code">The text of the script.</param>
		/// <param name="fileName">The name that errors show.</param>
		public JsValue Run(string code, string fileName = "script.js") { return Compile(code, fileName).Run(); }

		/// <summary>Reads a script without running it. A mistake in its syntax is an exception here.</summary>
		public CompiledScript Compile(string code, string fileName = "script.js")
		{
			if (code == null || fileName == null)
				throw new ArgumentNullException(code == null ? nameof(code) : nameof(fileName));

			return Compile(code, null, fileName, null);
		}

		// Of the text or of bytes; module: into this one, which is only to be saved.
		CompiledScript Compile(string code, byte[] bytes, string fileName, Module module, BytecodeLoader loader = null)
		{
			Hold();
			Runtime r = Used;
			Entry entry = r.Open();
			JsError refused = null;
			JsException limit = null;
			int thread = m_Thread;
			m_Thread = Environment.CurrentManagedThreadId;

			try
			{
				if (module != null)
				{
					if (r.MayCompile(code))
					{
						Compiler.CompileModule(r, module, code, IsTypeScript(fileName));
						return new CompiledScript(this, null, module);
					}
				}
				else if (bytes == null)
				{
					JsFunction f = r.CodeOf(code, IsTypeScript(fileName), fileName, null);

					if (f != null)
						return new CompiledScript(this, f, null);
				}
				else
				{
					bool isTypeScript;
					JsFunction loaded = loader(r, bytes, null, null, out code, out isTypeScript, out fileName);

					if (code != null && r.MayCompile(code))
						loaded = Compiler.CompileScript(r, code, isTypeScript, false, fileName);

					if (loaded != null)
						return new CompiledScript(this, loaded, null);

					if (!r.IsStopped)
						limit = r.ExceptionFor(this, r.Error, false);
				}
			}
			catch (JsError e)
			{
				refused = e;
			}
			catch (NotSupportedException e)
			{
				refused = new JsError(e.Message + " (" + fileName + ")") { Text = e.Message, File = fileName, ScriptStack = "" };
			}
			finally
			{
				if (r.IsStopped)
					limit = r.ExceptionFor(this, r.Error, true);

				r.Close(ref entry);
				m_Thread = thread;
				LetGo();
			}

			throw limit ?? new JsException(refused, default(JsValue), false, null);
		}

		/// <summary>
		/// Loads a module with all that it imports, through <see cref="EngineOptions.ModuleLoader"/>, and runs it. Gives the object with its exports, or, if it
		/// waits for something at its top, a promise of that: <see cref="JsValue.TryGetResult"/> serves both. The same module is not run twice.
		/// </summary>
		public JsValue Import(string specifier)
		{
			if (specifier == null)
				throw new ArgumentNullException(nameof(specifier));

#if UNITY_EDITOR || DEVELOPMENT_BUILD || JS_THREADS
			Hold();

			try
			{
#endif
			Runtime r = Used;
			Value promise = Outside(Doing.Import, Value.Undefined, Value.Undefined, 0, specifier);
			JsValue result = new JsValue(this, promise);
			// A module that fails at once fails here and is nobody's unhandled error.
			r.SetHandled(promise, true);
			RunJobs();

			if (!ResultOf(promise, ref result))
				r.SetHandled(promise, false); // from now on it is as any other

			return result;
#if UNITY_EDITOR || DEVELOPMENT_BUILD || JS_THREADS
			}
			finally
			{
				LetGo();
			}
#endif
		}

		/// <summary>
		/// Gives a module that was imported the text that <see cref="EngineOptions.ModuleLoader"/> has for it now, while its objects live. Functions and
		/// methods get their new code, wherever they are held, also by C#. What did not change at the top of the module does not run again, so its variables keep their
		/// values. False: it is as before. An exception: nothing changed, unless code at its top threw it. It needs <see cref="EngineOptions.HotReload"/>, and in
		/// Unity the editor or a development build: a finished game does not contain it.
		/// </summary>
		/// <param name="name">The name of the module, <see cref="JsSource.Name"/>.</param>
		public bool Reload(string name)
		{
			if (name == null)
				throw new ArgumentNullException(nameof(name));

#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD
#if UNITY_EDITOR || DEVELOPMENT_BUILD || JS_THREADS
			Hold();

			try
			{
#endif
			Runtime r = Used;

			if (!r.HotReload)
				throw new InvalidOperationException("Reload needs EngineOptions.HotReload");

			if (r.IsRunning)
				throw new InvalidOperationException("A script is running: call Reload between two frames");

			if (!r.HasModule(name))
				return false;

			Value promise = Outside(Doing.Reload, Value.Undefined, Value.Undefined, 0, name);

			if (promise.IsUndefined)
				return false;

			JsValue result = new JsValue(this, promise);
			r.SetHandled(promise, true);
			RunJobs();

			if (!ResultOf(promise, ref result))
				r.SetHandled(promise, false);

			return true;
#if UNITY_EDITOR || DEVELOPMENT_BUILD || JS_THREADS
			}
			finally
			{
				LetGo();
			}
#endif
#else
			throw new NotSupportedException("Engine.Reload is only in the editor and in development builds");
#endif
		}

		/// <summary>
		/// Once per frame: runs what promises have waiting, and the callbacks of setTimeout and setInterval whose time has come. Nothing of this happens
		/// outside of it. An error in one of them goes to <see cref="EngineOptions.UnhandledError"/>; without that the first one is thrown when the rest is done.
		/// After the time of <see cref="EngineOptions.TimeLimitMs"/> no other timer begins: they come in the next Tick, and this one takes twice that time at most.
		/// </summary>
		/// <param name="deltaSeconds">How far the clock of setTimeout and setInterval goes on. A paused game gives 0.</param>
		public void Tick(double deltaSeconds = 0)
		{
			LookAtTools();
			Hold();
			Runtime r = Used;
			JsException first = null;
			r.Advance(deltaSeconds);
			long deadline = r.NewDeadline;

			try
			{
				// One that ends after the limit waits for the next Tick, as a timer does.
				for (JsTask task; m_Registry != null && m_Runtime != null && (deadline == long.MaxValue || Stopwatch.GetTimestamp() <= deadline) && (task = m_Registry.TakeEnded()) != null;)
					SettleTask(task, ref first);

				Try(null, ref first);

				for (TimerData timer; m_Runtime != null && (timer = r.NextTimer(deadline)) != null;)
					Try(timer, ref first);
			}
			finally
			{
				r.TaskDeadline = long.MaxValue; // also after an exception of the host's own code
				LetGo();

				if (r.Cache != null)
					r.Cache.Begin();
			}

			if (first != null)
				throw first;
		}

		// The result can be an object of a script whose `then` is a getter.
		void SettleTask(JsTask task, ref JsException first)
		{
			try
			{
				Outside(Doing.Task, Value.Undefined, Value.Undefined, 0, task);
			}
			catch (JsException e)
			{
				Tell(e, ref first);
			}
		}

		// Calls a timer and then what promises have waiting. Errors go to the host, or the first of them to `first`.
		void Try(TimerData timer, ref JsException first)
		{
			for (int step = timer == null ? 1 : 0; step < 2 && m_Runtime != null; step++)
			{
				if (step == 0)
					m_Runtime.TaskDeadline = m_Runtime.NewDeadline;

				try
				{
					if (step == 0)
						Outside(Doing.Timer, Value.Of(timer.Function), Value.Undefined, timer.Arguments.Length, timer);
					else
						RunJobs();
				}
				catch (JsException e)
				{
					Tell(e, ref first);
				}
			}
		}

		// An error that no script catches. What the host does with the engine then has a time of its own.
		void Tell(JsException e, ref JsException first)
		{
			if (m_UnhandledError == null)
			{
				first = first ?? e;
				return;
			}

			Runtime r = m_Runtime;
			long deadline = r.TaskDeadline;
			r.TaskDeadline = long.MaxValue;
			m_UnhandledError(e);
			r.TaskDeadline = deadline;
		}

		void RunJobs()
		{
			Runtime r = m_Runtime;
			JsException first = null;

			if (r.HasWork)
				Outside(Doing.Call, Value.Of(r.JobRunner), Value.Undefined, 0, null);

			// UnhandledError can dispose of the engine.
			for (Value reason; m_Runtime != null && r.TakeUnhandled(out reason);)
				Tell(r.ExceptionFor(this, reason, false), ref first);

			if (first != null)
				throw first;
		}

		/// <summary>A function of C# that scripts can call. Give it to them with <c>engine.Global.Set("name", f)</c>.</summary>
		/// <param name="name">Its name in the stack of an error.</param>
		/// <param name="callback">What it does. An exception in it is an error that the script can catch.</param>
		public JsValue NewFunction(string name, JsCallback callback)
		{
			if (name == null || callback == null)
				throw new ArgumentNullException(name == null ? nameof(name) : nameof(callback));

			Hold();
			var f = new JsValue(this, Used.MakeFunction(name, (r, at, n, to) => CallBack(callback, at, n, to)));
			LetGo();
			return f;
		}

		/// <summary>An empty object: {}.</summary>
		public JsValue NewObject()
		{
			Hold();
			var o = new JsValue(this, Used.EmptyObject());
			LetGo();
			return o;
		}

		/// <summary>An empty array: []. <see cref="JsValue.Set(int, JsValue)"/> fills it.</summary>
		public JsValue NewArray()
		{
			Hold();
			var a = new JsValue(this, Used.EmptyArray());
			LetGo();
			return a;
		}

		/// <summary>
		/// A Uint8Array over these bytes, such as a packet from the network: no copy, so scripts and C# see what the other writes. A byte[] can stand here, or a part of one:
		/// <c>new ArraySegment&lt;byte&gt;(buffer, 0, length)</c>. Its <c>buffer</c> is the whole array. Needs <see cref="JsLibrary.TypedArrays"/>. <see cref="JsValue.AsBytes"/> is the way back.
		/// </summary>
		public JsValue NewBytes(ArraySegment<byte> bytes)
		{
			Value view;

			if (bytes.Array == null)
				throw new ArgumentNullException(nameof(bytes));

			Hold();
			bool isMade = Used.ViewBytes(bytes.Array, bytes.Offset, bytes.Count, out view);
			LetGo();
			return isMade ? new JsValue(this, view) : throw new InvalidOperationException("the engine has no typed arrays: JsLibrary.TypedArrays in EngineOptions.Libraries");
		}

		/// <summary>A promise that C# settles later, for a function of C# that takes its time.</summary>
		public JsPromise NewPromise()
		{
			Hold();
			var p = new JsPromise(this, Used.NewPromise());
			LetGo();
			return p;
		}

		/// <summary>Lets go of everything. The engine and its objects cannot be used any more; numbers and texts can.</summary>
		public void Dispose()
		{
			if (m_Thread != 0)
				throw new InvalidOperationException("the engine is running a script");

			Hold();

			if (m_Registry != null)
				m_Registry.Dispose();

			if (m_Runtime != null && m_Runtime.Watcher != null)
				m_Runtime.Watcher.End();

			CloseDebugger();
			m_Runtime = null;
			LetGo();
		}

		// ---- for the other types ----

		internal static bool IsTypeScript(string file)
		{
			return file.EndsWith(".ts", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".tsx", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".mts", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".cts", StringComparison.OrdinalIgnoreCase);
		}

		internal bool IsDisposed { get { return m_Runtime == null; } }

		// The runtime, for a thread that may use it.
		internal Runtime Used
		{
			get
			{
				if (m_Runtime == null)
					throw new ObjectDisposedException(nameof(Engine));

				if (m_Thread != 0 && m_Thread != Environment.CurrentManagedThreadId)
					throw new InvalidOperationException("another thread is using this engine");

				return m_Runtime;
			}
		}

		internal string Show(Value v) { return m_Runtime == null ? "an object of an engine that is gone" : Used.Show(v); }

		internal JsValue Read(Value o, Value key) { return new JsValue(this, Outside(Doing.Read, o, key, 0, null)); }

		internal void Write(Value o, Value key, JsValue value) { Outside(Doing.Write, o, key, 1, null, value); }

		internal JsValue Call(Value f, int count, JsValue[] all, JsValue a = default(JsValue), JsValue b = default(JsValue), JsValue c = default(JsValue))
		{
			return new JsValue(this, Outside(Doing.Call, f, Value.Undefined, count, all, a, b, c));
		}

		internal JsValue RunScript(JsFunction script) { return new JsValue(this, Outside(Doing.Script, Value.Of(script), Value.Undefined, 0, null)); }

		internal JsValue Invoke(Value o, string name, int count, JsValue[] all, JsValue a = default(JsValue), JsValue b = default(JsValue), JsValue c = default(JsValue))
		{
			return new JsValue(this, Outside(Doing.Invoke, o, Value.Of(name), count, all, a, b, c));
		}

		internal void Settle(JsObject promise, bool ok, JsValue value) { Outside(ok ? Doing.Resolve : Doing.Reject, Value.Of(promise), Value.Undefined, 1, null, value); }

		internal void RejectWith(JsObject promise, JsValue reason) { Outside(Doing.Throw, Value.Of(promise), Value.Undefined, 1, null, reason); }

		internal string[] KeysOf(Value o)
		{
			var names = new Rows<Value>();
			Outside(Doing.Keys, o, Value.Undefined, 0, names);
			var texts = new string[names.Count];

			for (int k = 0; k < texts.Length; k++)
				texts[k] = Rope.TextOf(names.Items[k].Object);

			return texts;
		}

		// Whether v, if it is a promise, is settled, and with what.
		internal bool ResultOf(Value v, ref JsValue result)
		{
			Value given;
			Hold();
			PromiseState state = Used.Ask(v, out given);
			LetGo();

			if (state == PromiseState.Rejected)
				throw m_Runtime.ExceptionFor(this, given, false);

			if (state == PromiseState.Fulfilled)
				result = new JsValue(this, given);

			return state != PromiseState.Pending;
		}

		enum Doing { Read, Write, Keys, Call, Script, Invoke, Timer, Import, Resolve, Reject, Throw, Attach, Reload, Task }

		// The one way into the runtime for whatever can run code of a script. o is what it is done to: the object, the function, the promise. With more than three
		// arguments they are in `more`.
		Value Outside(Doing doing, Value o, Value key, int count, object more, JsValue a = default(JsValue), JsValue b = default(JsValue), JsValue c = default(JsValue))
		{
			JsException error;
			Exception damage = null;
			Value result;

			// Bytecode.md: a file can have registers whose types are wrong, and nobody looks at those before. The first file can come while this runs, by a loader or a function of the host.
			try
			{
				result = Inside(doing, o, key, count, more, a, b, c, out error);
			}
			catch (Exception e)
			{
				damage = e;
				error = null;
				result = default(Value);
			}

			if (damage != null)
				error = DamageIn(damage);

			return error == null ? result : throw error;
		}

		Value Inside(Doing doing, Value o, Value key, int count, object more, JsValue a, JsValue b, JsValue c, out JsException error)
		{
			Hold();
			Runtime r = Used;
			Entry entry = r.Open();
			int thread = m_Thread, at = entry.At;
			bool ok = false, returned = false;
			m_Thread = Environment.CurrentManagedThreadId;
			r.InHost = true; // a wrong argument is the host's mistake

			try
			{
				if (r.HasRoom(at + count + 2))
				{
					var many = more as JsValue[];

					// Behind this; a function of C# that is called reads them there.
					for (int k = 0; k < count && doing != Doing.Timer; k++)
						r.Stack[at + 1 + k] = (many != null ? many[k] : k == 0 ? a : k == 1 ? b : c).For(this);

					r.InHost = false;

					switch (doing)
					{
						case Doing.Read:
							ok = r.ReadElement(ref o, ref key, at);
							break;
						case Doing.Write:
							ok = r.WriteElement(ref o, ref key, ref r.Stack[at + 1]);
							break;
						case Doing.Keys:
							JsObject from;
							ok = r.ToObject(o, out from) && r.OwnKeys(from, (Rows<Value>)more, null);
							break;
						case Doing.Import:
							ok = r.Import((string)more, null, "", at);
							break;
#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD
						case Doing.Reload:
							ModuleSource source = r.ModuleLoader((string)more, "");
							ok = source != null && source.Name == (string)more ? r.Reload(source, at) : r.Fail("Error", "Cannot find module '" + (string)more + "'");
							break;
#endif
						case Doing.Resolve:
							ok = r.ResolvePromise((JsObject)o.Object, r.Stack[at + 1]);
							break;
						case Doing.Reject:
							r.RejectPromise((JsObject)o.Object, r.NewError(r.TextOf(r.Stack[at + 1])));
							ok = true;
							break;
						case Doing.Throw:
							r.RejectPromise((JsObject)o.Object, r.Stack[at + 1]);
							ok = true;
							break;
						case Doing.Attach:
							ok = m_Registry.Attach((JsFunction)o.Object, more, at);
							break;
						case Doing.Task:
							ok = ((JsTask)more).Settle();
							break;
						case Doing.Invoke:
							ok = r.CallMethod(o, key, at, count);
							break;
						case Doing.Script:
							r.Stack[at] = Value.Of(r.Global);
							ok = r.Call((JsFunction)o.Object, at, 0, at);
							break;
						default:
							if (doing == Doing.Timer)
								((TimerData)more).Arguments.CopyTo(r.Stack, at + 1);

							ok = r.CallValue(o, at, count);
							break;
					}
				}

				returned = true;
			}
			finally
			{
				m_Thread = thread;

				// An exception of the host's console or loader: what was running is gone.
				if (!returned)
				{
					r.Abandon(ref entry);
					LetGo();
				}
			}

			error = ok ? null : r.ExceptionFor(this, r.Error, r.IsStopped);
			Value result = ok ? r.Stack[at] : Value.Undefined;
			r.Close(ref entry);
			LetGo();
			return result;
		}

		// An exception of C# in a call from a script becomes an error; what another script threw goes on as it was.
		internal bool Failed(Runtime r, Exception e)
		{
			// No filter: with the il2cpp before Unity 6 an exception that passes one loses its stack trace.
			var ours = e as JsException;
			return ours != null && ours.Value.Type != JsType.Undefined && ours.Value.IsFree(this) ? r.Rethrow(ours.Value.For(this), ours.IsLimit) : r.FailFor(e);
		}

		// A function of C# that a script calls.
		bool CallBack(JsCallback callback, int at, int count, int to)
		{
			Runtime r = m_Runtime;

			try
			{
				Value result = callback(new JsArguments(this, at, count)).For(this); // Stack can be another one after it
				r.Stack[to].Set(ref result);
				return true;
			}
			catch (Exception e)
			{
				return Failed(r, e);
			}
		}
	}
}
