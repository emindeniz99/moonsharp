#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || MOONSHARP_HOT_RELOAD // see NoReload.cs
using System;
using System.Collections.Generic;
using System.IO;
using MoonSharp.Interpreter.Execution.VM;
using MoonSharp.Interpreter.IO;

namespace MoonSharp.Interpreter.Execution.Reload
{
	/// <summary>The files of a script that can be loaded again while it lives. There is one once a file was loaded with ScriptOptions.HotReload.</summary>
	internal sealed class HotFiles
	{
		readonly Script m_Script;
		// Of each name the loads that are alive, the newest last.
		readonly Dictionary<string, List<HotFile>> m_Files = new Dictionary<string, List<HotFile>>();
		readonly Dictionary<string, string> m_Refused = new Dictionary<string, string>();
		readonly List<WeakReference> m_Coroutines = new List<WeakReference>();
		int m_PruneAt = 64;

		// The scripts that have such files, of all threads.
		static readonly List<WeakReference> s_Scripts = new List<WeakReference>();

		public HotFiles(Script script)
		{
			m_Script = script;

			lock (s_Scripts)
			{
				s_Scripts.RemoveAll(s => !s.IsAlive);
				s_Scripts.Add(new WeakReference(script));
			}
		}

		public static Script[] Scripts
		{
			get
			{
				var scripts = new List<Script>();

				lock (s_Scripts)
				{
					foreach (WeakReference s in s_Scripts)
						if (s.Target != null)
							scripts.Add((Script)s.Target);
				}

				return scripts.ToArray();
			}
		}

		public string[] Names
		{
			get
			{
				var names = new List<string>(m_Files.Keys);
				names.Sort(string.CompareOrdinal);
				return names.ToArray();
			}
		}

		public void Loaded(HotSource source, ByteCode chunk, Closure function)
		{
			HotFile file = source.File;

			if (chunk.Hot == null)
			{
				m_Refused[file.Name] = source.Refused;
				return;
			}

			List<HotFile> files;

			if (!m_Files.TryGetValue(file.Name, out files))
				m_Files.Add(file.Name, files = new List<HotFile>());

			if (files.Count > 0)
				foreach (HotRun run in files[files.Count - 1].Runs)
					run.LetGo();

			if (files.Count >= 16 && (files.Count & (files.Count - 1)) == 0)
				files.RemoveAll(f => !f.IsAlive);

			files.Add(file);
			m_Refused.Remove(file.Name);
			file.Made(function);
		}

		public void Add(Processor coroutine)
		{
			if (m_Coroutines.Count >= m_PruneAt)
			{
				m_Coroutines.RemoveAll(c => !c.IsAlive);
				m_PruneAt = Math.Max(64, 2 * m_Coroutines.Count);
			}

			m_Coroutines.Add(new WeakReference(coroutine));
		}

		/// <summary>The functions that wait in coroutines end with the code that they have.</summary>
		public void KeepRunning(HotFile file)
		{
			foreach (WeakReference w in m_Coroutines)
			{
				Processor coroutine = (Processor)w.Target;

				if (coroutine != null)
					coroutine.KeepCode(file);
			}
		}

		public ScriptReload Reload(string name, string text)
		{
			if (m_Script.MainProcessor.IsRunning)
				throw new InvalidOperationException("the script is running: reload a file between two calls of it, not from a function that it calls");

			ScriptReload result = new ScriptReload(name);

			foreach (HotFile file in Find(name))
				file.Exchange(text ?? Read(file), result);

			return result;
		}

		List<HotFile> Find(string name)
		{
			var found = new List<HotFile>();

			foreach (List<HotFile> files in m_Files.Values)
				for (int k = files.Count - 1; k >= 0; k--)
					if (files[k].Name == name || files[k].FileName == name || IsModule(files[k], name))
						found.Add(files[k]);

			if (found.Count > 0)
				return found;

			string refused;

			if (m_Refused.TryGetValue(name, out refused))
				throw new InvalidOperationException(string.Format("{0} cannot be reloaded: it has {1}", name, refused));

			throw NotLoaded(m_Script, name);
		}

		// What require("enemy") has loaded, from whichever file.
		static bool IsModule(HotFile file, string name)
		{
			foreach (HotRun run in file.Runs)
				if (run.Arguments.Length == 2 && run.Arguments[0].Type == DataType.String && run.Arguments[0].String == name)
					return true;

			return false;
		}

		public static InvalidOperationException NotLoaded(Script script, string name)
		{
			for (int k = script.SourceCodeCount - 1; k >= 0; k--)
			{
				if (script.GetSourceCode(k).Name != name)
					continue;

				return new InvalidOperationException(string.Format(script.GetSourceCode(k).IsDump
					? "{0} was loaded from bytecode, which cannot be reloaded: load the source"
					: "{0} was loaded without ScriptOptions.HotReload, or from a text that is no file: set the option before the file is loaded", name));
			}

			return new InvalidOperationException(string.Format("the script has loaded no file '{0}'", name));
		}

		string Read(HotFile file)
		{
			if (file.FileName == null)
				throw new InvalidOperationException(string.Format("{0} did not come from the script loader: give Reload the new text", file.Name));

			object code = m_Script.Options.ScriptLoader.LoadFile(file.FileName, m_Script.Globals);
			string text = code as string;

			if (text != null)
				return text;

			using (Stream stream = code as Stream ?? new MemoryStream((byte[])code))
			using (MemoryStream copy = new MemoryStream())
			{
				stream.CopyTo(copy);
				copy.Position = 0;

				if (Processor.IsDumpStream(new UndisposableStream(copy)))
					throw new InvalidOperationException(string.Format("{0} is bytecode now, which cannot be reloaded: load the source", file.Name));

				copy.Position = 0;
				return new StreamReader(copy).ReadToEnd();
			}
		}
	}
}
#endif
