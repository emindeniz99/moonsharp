using System.Diagnostics;
using System.Reflection;
using Jint;
using Jint.Native;
using Jint.Native.Object;
using Jint.Runtime;
using Jint.Runtime.Interop;
using Jint.Runtime.Modules;

namespace JavaScriptConformance;

/// <summary>
/// Jint 4.18.2 from NuGet, set up as Jint's own tests of test262 do it. Its $262, its agents and its event loop are internal: they
/// are reached by reflection, so that the bench runs the DLL that people get.
/// </summary>
sealed class JintEngine : IEngine
{
	const BindingFlags ANY = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
	static readonly Assembly s_Jint = typeof(Engine).Assembly;
	static readonly MethodInfo s_Install = s_Jint.GetType("Jint.Test262Object").GetMethod("Install", ANY, new[] { typeof(Engine) });
	static readonly Type s_Agents = s_Jint.GetType("Jint.Test262AgentManager");
	static readonly MethodInfo s_InstallAgent = s_Agents.GetMethod("InstallAgent", ANY);
	static readonly MethodInfo s_Post = typeof(Engine).GetMethod("AddToEventLoop", ANY, new[] { typeof(Action) });
	static readonly PropertyInfo s_Loop = typeof(Engine).GetProperty("EventLoop", ANY);
	static readonly FieldInfo s_Waiting = s_Loop.PropertyType.GetField("_waitingThreadId", ANY);

	readonly Dictionary<string, Prepared<Acornima.Ast.Script>> m_Harness = new();

	public string Name => "Jint 4.18.2";

	public IRealm Open(TestFile test, ITestFiles files, Action<string> print) => new Realm(test, files, print, m_Harness);

	sealed class Realm : IRealm
	{
		readonly Engine m_Engine;
		readonly IDisposable m_Agents;
		readonly Dictionary<string, Prepared<Acornima.Ast.Script>> m_Harness;
		readonly List<(long Due, JsValue Callback)> m_Timers = new();

		public Realm(TestFile test, ITestFiles files, Action<string> print, Dictionary<string, Prepared<Acornima.Ast.Script>> harness)
		{
			m_Harness = harness;
			m_Engine = new Engine(options =>
			{
				options.EnableModules(new Loader(files, test.Path.Substring(0, test.Path.LastIndexOf('/') + 1)));
				options.ExperimentalFeatures = ExperimentalFeature.All;
				options.AgentCanSuspend = test.CanBlock;
				options.Intl.CldrProvider = Jint.Tests.Test262.IcuCldrProvider.Instance;
				options.Temporal.TimeZoneProvider = Jint.Tests.Test262.NodaTimeZoneProvider.Instance;
			});
			m_Engine.SetValue("print", new ClrFunction(m_Engine, "print", (_, args) => { print(TypeConverter.ToString(args.At(0))); return JsValue.Undefined; }));

			if (test.IsRaw)
				return;

			m_Engine.SetValue("setTimeout", new ClrFunction(m_Engine, "setTimeout", (_, args) =>
			{
				if (args.At(0) is Jint.Native.Function.Function callback)
				{
					double delay = TypeConverter.ToNumber(args.At(1));

					if (delay > 0)
						m_Timers.Add((Stopwatch.GetTimestamp() + (long)(delay * Stopwatch.Frequency / 1000), callback));
					else
						Post(callback);
				}

				return JsValue.Undefined;
			}));

			var host = (ObjectInstance)s_Install.Invoke(null, new object[] { m_Engine });

			if (test.Includes.Contains("atomicsHelper.js"))
			{
				m_Agents = (IDisposable)Activator.CreateInstance(s_Agents, true);
				s_InstallAgent.Invoke(m_Agents, new object[] { m_Engine, host });
			}
		}

		void Post(JsValue callback)
		{
			s_Post.Invoke(m_Engine, new object[] { (Action)(() => callback.Call()) });
		}

		public void RunHarness(string name, string source)
		{
			if (!m_Harness.TryGetValue(name, out var script))
				m_Harness[name] = script = Engine.PrepareScript(source, source: name);

			Catch(() => m_Engine.Execute(script));
		}

		public void RunScript(string source, string path)
		{
			Catch(() => m_Engine.Execute(Engine.PrepareScript(source, source: path, options: new ScriptPreparationOptions
			{
				ParsingOptions = ScriptParsingOptions.Default with { Tolerant = false, AllowReturnOutsideFunction = false, RetainFunctionSourceText = true },
			})));
		}

		public void RunModule(string source, string path)
		{
			string name = "./" + path.Substring(path.LastIndexOf('/') + 1);
			Prepared<Acornima.Ast.Module> module = default;
			Catch(() => module = Engine.PrepareModule(source, name, new ModulePreparationOptions { ParsingOptions = ModuleParsingOptions.Default with { RetainFunctionSourceText = true } }));
			Catch(() =>
			{
				m_Engine.Modules.Add(name, builder => builder.AddModule(module));
				m_Engine.Modules.Import(name);
			}, Phase.AfterParse);
		}

		// Always true: a timer of Jint, an agent or Atomics.waitAsync can post a job from another thread.
		public bool RunJobs()
		{
			for (int i = m_Timers.Count - 1; i >= 0; i--)
			{
				if (m_Timers[i].Due > Stopwatch.GetTimestamp())
					continue;

				JsValue callback = m_Timers[i].Callback;
				m_Timers.RemoveAt(i);
				Post(callback);
			}

			object loop = s_Loop.GetValue(m_Engine), before = s_Waiting.GetValue(loop);
			s_Waiting.SetValue(loop, Environment.CurrentManagedThreadId);

			try
			{
				Catch(m_Engine.Advanced.ProcessTasks);
			}
			finally
			{
				s_Waiting.SetValue(loop, before);
			}

			return true;
		}

		static void Catch(Action action, Phase phase = Phase.Runtime)
		{
			try
			{
				action();
			}
			catch (ScriptPreparationException e)
			{
				throw new ScriptError(Phase.Parse, "SyntaxError", e.Message);
			}
			catch (JavaScriptException e)
			{
				string name = null;

				if (e.Error is ObjectInstance o)
				{
					JsValue value = o.Get("name");
					name = value.IsString() ? value.AsString() : "Test262Error"; // as Jint's tests: any other object
				}

				throw new ScriptError(phase, name, e.Message);
			}
			catch (Acornima.SyntaxErrorException e)
			{
				throw new ScriptError(phase == Phase.Runtime ? Phase.Parse : phase, "SyntaxError", e.Message);
			}
			catch (JintException e) when (e.GetType().Name is "SyntaxErrorException" or "TypeErrorException" or "RangeErrorException")
			{
				throw new ScriptError(phase, e.GetType().Name.Replace("Exception", ""), e.Message);
			}
		}

		public void Dispose()
		{
			m_Agents?.Dispose();
			m_Engine.Dispose();
		}
	}

	/// <summary>As Test262ModuleLoader of Jint's tests.</summary>
	sealed class Loader : ModuleLoader
	{
		readonly ITestFiles m_Files;
		readonly string m_Folder;

		public Loader(ITestFiles files, string folder)
		{
			m_Files = files;
			m_Folder = folder;
		}

		public override ResolvedSpecifier Resolve(string referencingModuleLocation, ModuleRequest request)
		{
			return new ResolvedSpecifier(request, request.Specifier, null, SpecifierType.Bare);
		}

		protected override ObjectInstance GetModuleSource(Engine engine, ResolvedSpecifier resolved)
		{
			if (resolved.ModuleRequest.Specifier != "<module source>")
				return null;

			var type = (ObjectInstance)((ObjectInstance)engine.GetValue("$262")).Get("AbstractModuleSource");
			JsValue create = engine.Intrinsics.Object.Get("create");
			return (ObjectInstance)create.Call(create.Call(type.Get("prototype")));
		}

		protected override string LoadModuleContents(Engine engine, ResolvedSpecifier resolved)
		{
			return resolved.ModuleRequest.Specifier == "<module source>" ? "export {};" : System.Text.Encoding.UTF8.GetString(LoadModuleContentsAsBytes(engine, resolved)).TrimStart('\uFEFF');
		}

		protected override byte[] LoadModuleContentsAsBytes(Engine engine, ResolvedSpecifier resolved)
		{
			string path = Path.GetRelativePath("/", Path.GetFullPath("/" + m_Folder + resolved.Key));
			return m_Files.ReadBytes(path) ?? throw new ModuleResolutionException("Module Not Found", resolved.ModuleRequest.Specifier, null, path);
		}
	}
}
