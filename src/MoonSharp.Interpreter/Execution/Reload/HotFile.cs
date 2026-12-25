#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || MOONSHARP_HOT_RELOAD // see NoReload.cs
using System;
using System.Collections.Generic;
using MoonSharp.Interpreter.Execution.VM;

namespace MoonSharp.Interpreter.Execution.Reload
{
	/// <summary>One call of a chunk: the variables at the top of the file, which its functions share.</summary>
	internal sealed class HotRun
	{
		// By name, each an Upvalue, or a WeakReference to one when a later run of the file has come: a game that loads a
		// file for each enemy does not keep every one of them.
		public readonly Dictionary<string, object> Cells = new Dictionary<string, object>();
		public Upvalue Environment;
		public DynValue[] Arguments;
		object m_Returned = DynValue.Nil;
		bool m_Weak;

		public DynValue Returned
		{
			get
			{
				WeakReference table = m_Returned as WeakReference;

				if (table == null)
					return (DynValue)m_Returned;

				Table target = (Table)table.Target;
				return target != null ? DynValue.NewTable(target) : DynValue.Nil;
			}
			set
			{
				m_Returned = m_Weak ? Loose(value) : value;
			}
		}

		static object Loose(DynValue value)
		{
			return value.Type == DataType.Table ? new WeakReference(value.Table) : IsPlain(value) ? value : (object)DynValue.Nil;
		}

		static bool IsPlain(DynValue value)
		{
			return value.Type == DataType.Number || value.Type == DataType.String || value.Type == DataType.Boolean || value.Type == DataType.Nil;
		}

		public Upvalue Find(string cell)
		{
			object found;

			if (!Cells.TryGetValue(cell, out found))
				return null;

			return found as Upvalue ?? (Upvalue)((WeakReference)found).Target;
		}

		public void LetGo()
		{
			if (m_Weak)
				return;

			m_Weak = true;

			foreach (string name in new List<string>(Cells.Keys))
				Cells[name] = new WeakReference(Cells[name]);

			for (int k = 0; k < Arguments.Length; k++)
				if (!IsPlain(Arguments[k]))
					Arguments[k] = DynValue.Nil;

			m_Returned = Loose((DynValue)m_Returned);
		}

		public bool IsAlive
		{
			get
			{
				if (!m_Weak || (m_Returned is WeakReference && ((WeakReference)m_Returned).IsAlive))
					return true;

				foreach (string name in Cells.Keys)
					if (Find(name) != null)
						return true;

				return false;
			}
		}
	}

	/// <summary>One load of a file: its text, the functions that are alive of it and its runs.</summary>
	internal sealed class HotFile
	{
		public readonly Script Script;
		public readonly string Name;
		public readonly string FileName; // what the script loader was asked for, or null
		public readonly bool IsFile;
		public HotSource Source;
		public readonly List<HotRun> Runs = new List<HotRun>();
		/// <summary>The functions of this text and those before it, by their code.</summary>
		public readonly Dictionary<RegisterProto, HotFunction> Functions = new Dictionary<RegisterProto, HotFunction>();
		readonly List<WeakReference> m_Closures = new List<WeakReference>();
		int m_PruneAt = 64;
		// The chunk that a reload runs: with the variables that are there.
		Closure m_Exchange;

		public HotFile(Script script, string name, string fileName, bool isFile, string text)
		{
			Script = script;
			Name = name;
			FileName = fileName;
			IsFile = isFile;
			Source = new HotSource(this, text, null);
		}

		public bool IsAlive
		{
			get
			{
				Runs.RemoveAll(r => !r.IsAlive);
				Prune();
				return Runs.Count > 0 || m_Closures.Count > 0;
			}
		}

		void Prune()
		{
			m_Closures.RemoveAll(c => !c.IsAlive);
			m_PruneAt = Math.Max(64, 2 * m_Closures.Count);
		}

		/// <summary>A script has made a function of this file.</summary>
		public void Made(Closure closure)
		{
			if (m_Closures.Count >= m_PruneAt)
				Prune();

			m_Closures.Add(new WeakReference(closure));

			// By code that a coroutine still runs, from the text before.
			HotFunction f;

			if (Functions.TryGetValue(closure.Register, out f) && f.Next != null)
				Exchange(closure, f, null, null);
		}

		/// <summary>The chunk starts: it gets variables of its own.</summary>
		public Closure Begin(Closure chunk, HotSource source, DynValue[] arguments)
		{
			if (chunk == m_Exchange)
				return chunk;

			foreach (HotRun r in Runs)
				r.LetGo();

			HotRun run = new HotRun() { Environment = chunk.Upvalues[0], Arguments = arguments };
			Runs.Add(run);

			for (int k = HotSource.FirstCell; k < source.Cells.Count; k++)
				run.Cells.Add(source.Cells[k], Upvalue.CreateClosed(LuaValue.Nil));

			return ChunkOf(source, run, null);
		}

		Closure ChunkOf(HotSource source, HotRun run, HotExchange exchange)
		{
			Upvalue[] upvalues = new Upvalue[source.Cells.Count];
			SymbolRef[] symbols = new SymbolRef[upvalues.Length];
			upvalues[0] = run.Environment;
			upvalues[HotSource.Keep] = Function((c, a) =>
			{
				DynValue value = a.Count > 0 ? a[0] : DynValue.Nil;

				if (exchange != null)
					exchange.Keep(value);

				run.Returned = value;
				return a.Count == 1 ? value : DynValue.NewTuple(a.GetArray());
			});
			// Without a reload the chunk is as its text says: each statement runs.
			upvalues[HotSource.Run] = Function((c, a) => DynValue.NewBoolean(exchange == null || exchange.Run((int)a[0].Number)));
			upvalues[HotSource.Field] = Function((c, a) => DynValue.NewBoolean(exchange != null && exchange.Field((int)a[0].Number, (int)a[1].Number)));
			upvalues[HotSource.Set] = Function((c, a) =>
			{
				exchange.Set((int)a[0].Number, (int)a[1].Number, a[2], a.GetArray(3));
				return DynValue.Void;
			});

			for (int k = 0; k < symbols.Length; k++)
			{
				string name = source.Cells[k];
				int number = name.IndexOf('#');
				symbols[k] = SymbolRef.Upvalue(number < 0 ? name : name.Substring(0, number), k);

				if (k >= HotSource.FirstCell)
					upvalues[k] = run.Find(name) ?? Upvalue.CreateClosed(LuaValue.Nil);
			}

			return new Closure(source.Chunk, source.Main.Address, symbols, upvalues) { Register = source.Main.Code };
		}

		static Upvalue Function(Func<ScriptExecutionContext, CallbackArguments, DynValue> f)
		{
			return Upvalue.CreateClosed(CallbackFunction.NewInternal(f, "reload").ToLuaValue());
		}

		// ---- another text ----

		public void Exchange(string text, ScriptReload result)
		{
			if (text == Source.Text)
				return;

			HotSource before = Source, source = new HotSource(this, text, before);
			Script.LoadHot(source);

			if (source.Refused != null)
				throw new InvalidOperationException(string.Format("{0} cannot be reloaded: the new text has {1}", Name, source.Refused));

			HotUndo undo = new HotUndo();
			bool done = false;

			try
			{
				Runs.RemoveAll(r => !r.IsAlive);

				foreach (HotRun run in Runs)
				{
					undo.Save(run);

					for (int k = HotSource.FirstCell; k < source.Cells.Count; k++)
						if (run.Find(source.Cells[k]) == null)
							run.Cells[source.Cells[k]] = Upvalue.CreateClosed(LuaValue.Nil);
				}

				Script.HotFiles.KeepRunning(this);
				source.Main.Old = before.Main;
				undo.Save(before);

				foreach (HotFunction f in source.Functions)
					if (f.Old != null)
						f.Old.Next = f;

				before.Main.Next = source.Main;
				Source = source;
				Prune();

				foreach (WeakReference w in m_Closures.ToArray())
				{
					Closure closure = (Closure)w.Target;
					HotFunction f;

					if (closure != null && Functions.TryGetValue(closure.Register, out f))
						Exchange(closure, f, undo, result);
				}

				foreach (HotRun run in Runs.ToArray())
				{
					HotExchange exchange = new HotExchange(this, run, source, undo, result);
					m_Exchange = ChunkOf(source, run, exchange);
					Script.Call(DynValue.NewClosure(m_Exchange), run.Arguments);
					exchange.End();
				}

				done = true;
			}
			finally
			{
				m_Exchange = null;

				if (!done)
				{
					undo.Run();
					Source = before;
				}
			}

			int functions = 0;

			foreach (HotFunction f in source.Functions)
				if (f.Changed)
					functions++;

			// The same ones for each load of the file.
			result.Functions = Math.Max(result.Functions, functions);

			foreach (string note in source.Notes)
				result.Keep(note);

			NameLostFunctions(before, source, result);
			source.Settle();
		}

		// Functions that are alive, whose text has gone while the new text has one that nobody can say it is not.
		void NameLostFunctions(HotSource before, HotSource source, ScriptReload result)
		{
			foreach (WeakReference w in m_Closures)
			{
				Closure closure = (Closure)w.Target;
				HotFunction f;

				if (closure == null || !Functions.TryGetValue(closure.Register, out f) || f.Source != before || f.Next != null)
					continue;

				foreach (HotFunction g in source.Functions)
				{
					if (g.Old == null && g.Parent == (f.Parent != null ? f.Parent.Next : null) && (f.Name == null || g.Name == f.Name))
					{
						result.Keep(string.Format("{0}:{1}: {2} keeps its old text: it is not clear which function of the new text it is", Name, f.Line, NameOf(f)));
						break;
					}
				}
			}
		}

		public static string NameOf(HotFunction f)
		{
			return f.Name != null ? "function '" + f.Name + "'" : "a function without a name";
		}

		/// <summary>Gives a function its new code, and the variables that this names. It stays as it is when one was not kept.</summary>
		void Exchange(Closure closure, HotFunction old, HotUndo undo, ScriptReload result)
		{
			HotFunction f = old.Newest;

			if (f == old)
				return;

			Upvalue[] upvalues = closure.Upvalues;
			SymbolRef[] symbols = null;

			if (f != f.Source.Main)
			{
				HotRun run = RunOf(closure, old);
				upvalues = new Upvalue[f.Upvalues.Length];
				symbols = f.Upvalues;

				for (int k = 0; k < upvalues.Length; k++)
				{
					string cell = f.CellOf(k);

					if (cell != null)
						upvalues[k] = run != null ? run.Find(cell) : null;
					else
						for (int j = 0; j < closure.Upvalues.Length && upvalues[k] == null; j++)
							if (old.Upvalues[j].i_Name == symbols[k].i_Name && old.CellOf(j) == null)
								upvalues[k] = closure.Upvalues[j];

					if (upvalues[k] == null)
					{
						if (result != null)
							result.Keep(string.Format("{0}:{1}: {2} keeps its old text: the new one uses '{3}', {4}", Name, f.Line, NameOf(f), symbols[k].i_Name,
								cell != null ? "and it is not known of which run of the file it is" : "a variable around it that the old one did not use"));

						return;
					}
				}
			}

			if (undo != null)
				undo.Save(closure);

			closure.Exchange(f.Source.Chunk, f.Address, f.Code, symbols, upvalues);
		}

		HotRun RunOf(Closure closure, HotFunction f)
		{
			for (int k = 0; k < f.Upvalues.Length; k++)
			{
				string cell = f.CellOf(k);

				if (cell != null)
					foreach (HotRun run in Runs)
						if (run.Find(cell) == closure.Upvalues[k])
							return run;
			}

			return Runs.Count == 1 ? Runs[0] : null;
		}

		public HotFunction FunctionOf(DynValue value)
		{
			HotFunction f = null;

			if (value != null && value.Type == DataType.Function && value.Function.Register != null)
				Functions.TryGetValue(value.Function.Register, out f);

			return f;
		}
	}

	/// <summary>What a reload has changed, to take it back after an error.</summary>
	internal sealed class HotUndo
	{
		readonly List<Action> m_Steps = new List<Action>();

		public void Run()
		{
			for (int k = m_Steps.Count - 1; k >= 0; k--)
				m_Steps[k]();
		}

		public void Save(Closure closure)
		{
			ByteCode chunk = closure.Chunk;
			int address = closure.EntryPointByteCodeLocation;
			RegisterProto code = closure.Register;
			SymbolRef[] symbols = closure.UpvalueSymbols;
			Upvalue[] upvalues = closure.Upvalues;
			m_Steps.Add(() => closure.Exchange(chunk, address, code, symbols, upvalues));
		}

		public void Save(HotRun run)
		{
			var cells = new Dictionary<string, object>(run.Cells);
			DynValue returned = run.Returned;

			foreach (string name in cells.Keys)
			{
				Upvalue cell = run.Find(name);

				if (cell != null)
				{
					LuaValue value = cell.Get();
					m_Steps.Add(() => cell.Set(value));
				}
			}

			m_Steps.Add(() =>
			{
				run.Cells.Clear();

				foreach (KeyValuePair<string, object> cell in cells)
					run.Cells.Add(cell.Key, cell.Value);

				run.Returned = returned;
			});
		}

		public void Save(HotSource source)
		{
			m_Steps.Add(() =>
			{
				source.Main.Next = null;

				foreach (HotFunction f in source.Functions)
					f.Next = null;
			});
		}

		public void Save(Table table, DynValue key)
		{
			DynValue value = table.RawGet(key) ?? DynValue.Nil;
			m_Steps.Add(() => table.Set(key, value));
		}

		public void SaveMetatable(Table table)
		{
			Table metatable = table.MetaTable;
			m_Steps.Add(() => table.MetaTable = metatable);
		}
	}
}
#endif
