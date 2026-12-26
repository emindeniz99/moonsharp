using System;
using System.Collections.Generic;
using System.IO;

namespace JsEngine
{
	/// <summary>
	/// Installs parts of a game after the app has been opened, and newer versions of them. A part is downloaded once and kept. The game brings the network and the disk as three functions. What was there works on
	/// until something new is whole, so a download that breaks and a game that ends in the middle do no harm. All calls and what comes back from fetch belong on the thread of the engines.
	/// </summary>
	public sealed class JsParts
	{
		// A file on the device for what is installed. There are two, written in turn: one that was cut off while it was written leaves the other.
		const string StateName = "parts.state";

		readonly string m_App;
		readonly int m_NewerThan;
		readonly Func<byte[], byte[], bool> m_IsSigned;
		readonly Action<string, Action<byte[]>> m_Fetch;
		readonly Func<string, byte[]> m_Read;
		readonly Action<string, byte[]> m_Write;

		readonly List<Job> m_Jobs = new List<Job>(); // the first one is on its way
		readonly List<string> m_Damaged = new List<string>(); // files that were on the disk and are not any more what they should be
		PartsState m_State;
		int m_Sequence, m_Slot; // of the state on the disk that counts
		int m_Ticket; // of the step whose answer counts
		string m_Ask; // the file that the step needs, or null: the job is at its end
		bool m_IsBusy;
		Exception m_CannotRead; // the disk did not say what is there, so nothing must be written over it

		// An Install or an Update.
		sealed class Job
		{
			public string Name; // null: Update
			public Action<Exception> Done;
			public PartSet Set; // what it installs
			public List<JsPart> Missing; // to download, the next one last
		}

		/// <param name="app">The text that your <see cref="JsPartList"/> has: "tower-game 1".</param>
		/// <param name="isSigned">Gets the bytes that you signed and the signature, and says whether it is yours. Without a right one nothing is installed.</param>
		/// <param name="fetch">Gets the name of a file on your server and gives its bytes to the function, once, now or later. null: it did not come.</param>
		/// <param name="read">The bytes of a file on the device, or null if there is none.</param>
		/// <param name="write">Keeps a file on the device, or deletes it when the bytes are null.</param>
		/// <param name="newerThan">The number of the list whose parts are in the app itself. What the device has from this list or an older one is not used.</param>
		public JsParts(string app, Func<byte[], byte[], bool> isSigned, Action<string, Action<byte[]>> fetch, Func<string, byte[]> read, Action<string, byte[]> write, int newerThan = 0)
		{
			m_App = app ?? throw new ArgumentNullException(nameof(app));
			m_IsSigned = isSigned ?? throw new ArgumentNullException(nameof(isSigned));
			m_Fetch = fetch ?? throw new ArgumentNullException(nameof(fetch));
			m_Read = read ?? throw new ArgumentNullException(nameof(read));
			m_Write = write ?? throw new ArgumentNullException(nameof(write));
			m_NewerThan = newerThan;
			Open();
		}

		/// <summary>
		/// Kinds of parts that the engine does not know. The function gets the name of an installed part and one that reads its bytes, and gives what makes it a part of an engine. Add them before the first
		/// <see cref="Install"/>: a part of an unknown kind is not installed.
		/// </summary>
		public Dictionary<string, Func<string, Func<byte[]>, JsLibrary>> Kinds { get; } = new Dictionary<string, Func<string, Func<byte[]>, JsLibrary>>();

		/// <summary>The number of the list that counts, 0 before the first one.</summary>
		public int Number { get { return Now != null ? Now.List.Number : 0; } }

		/// <summary>The parts that are on the device.</summary>
		public IReadOnlyCollection<JsPart> Installed { get { return Now != null ? Now.Parts.Values : (IReadOnlyCollection<JsPart>)new JsPart[0]; } }

		/// <summary>The parts of the list that this version of the engine can run, installed or not, with their size.</summary>
		public IReadOnlyCollection<JsPart> Available { get { return Now != null ? Now.List.ForThisEngine() : (IReadOnlyCollection<JsPart>)new JsPart[0]; } }

		/// <summary>The part with this name if it is installed, or null.</summary>
		public JsPart Find(string name)
		{
			JsPart part = null;
			return Now != null && Now.Parts.TryGetValue(name, out part) ? part : null;
		}

		/// <summary>The bytes of an installed part. An InvalidDataException if the disk has lost them: <see cref="Install"/> gets them again.</summary>
		public byte[] Read(string name)
		{
			JsPart part = Find(name) ?? throw new InvalidOperationException("The part " + name + " is not installed");
			return Load(part) ?? throw new InvalidDataException("The part " + name + " is damaged on this device. Install gets it again");
		}

		/// <summary>The files of an installed part, for <c>JsGame.Start</c> for example.</summary>
		public JsScripts Scripts(string name) { return JsScripts.Read(Read(name)); }

		/// <summary>
		/// For <see cref="EngineOptions.Libraries"/>: scripts import the parts by their names. <c>await import("level-2")</c> installs a part that is not there yet; an <c>import .. from</c>, which cannot wait, is an
		/// error then. An engine keeps the version of a part that it has begun with.
		/// </summary>
		public JsLibrary Library { get { return new JsLibrary(r => PartsOfEngine.Add(r, this)); } }

		/// <summary>The same for an engine that lives already. Call it again for parts of the kind global, and of kinds of yours, that were installed since then. The others need no call.</summary>
		public void AddTo(Engine engine)
		{
			if (engine == null)
				throw new ArgumentNullException(nameof(engine));

			PartsOfEngine.Add(engine.Used, this);
		}

		/// <summary>Gets a part and all that it needs, if they are not there yet. done gets null when they are, or what went wrong; then all is as it was before.</summary>
		public void Install(string name, Action<Exception> done = null)
		{
			if (name == null)
				throw new ArgumentNullException(nameof(name));

			if (IsThere(name))
				done?.Invoke(null);
			else
				Begin(name, done);
		}

		/// <summary>
		/// Asks the server for a newer list, and gets the parts of it that are installed and have changed. They count together, when the last one is there: for engines that begin after that. done gets null then,
		/// and also when there was nothing new. Call it at the start of the game; without a network the parts that are there work on.
		/// </summary>
		public void Update(Action<Exception> done = null) { Begin(null, done); }

		/// <summary>
		/// Goes back to the list that was there before the last <see cref="Update"/>, for engines that begin after that. The newer one is not taken again, only one with a higher number. False if there is none.
		/// </summary>
		public bool Back()
		{
			PartSet before = m_State.Before;

			if (before == null)
				return false;

			Save(new PartsState(m_State) { Now = before, Before = null }.WithOld());

			// What is on its way was for the parts that are gone now.
			if (m_IsBusy)
				Start();

			return true;
		}

		// ---- what is on the device ----

		internal PartSet Now { get { return m_State.Now; } }

		static string SlotName(int slot) { return StateName + "." + (slot + 1); }

		void Open()
		{
			m_State = new PartsState();
			JsScripts newest = null;

			try
			{
				for (int slot = 0; slot < 2; slot++)
				{
					byte[] bytes = m_Read(SlotName(slot));
					JsScripts state = bytes != null ? PartsState.Envelope(bytes) : null;
					int sequence;

					if (state == null || !int.TryParse(state.Version, out sequence) || sequence <= m_Sequence)
						continue;

					newest = state;
					m_Sequence = sequence;
					m_Slot = slot;
				}
			}
			catch (Exception e)
			{
				m_CannotRead = e;
				return;
			}

			if (newest == null)
				return;

			m_State = PartsState.Read(newest, m_App, m_IsSigned, m_NewerThan);

			// Only now, since no engine runs that could still read them.
			try
			{
				foreach (string file in m_State.Old)
					m_Write(file, null);

				m_State.Known.RemoveAll(m_State.Old.Contains);
				m_State.Old.Clear();
			}
			catch (Exception) { } // the next start tries it again
		}

		void Save(PartsState state)
		{
			int slot = 1 - m_Slot;
			byte[] bytes = state.ToBytes(m_Sequence + 1);
			Keep(SlotName(slot), bytes);
			m_Slot = slot;
			m_Sequence++;
			m_State = state;
		}

		// A disk that is full does not always say so.
		void Keep(string file, byte[] bytes)
		{
			m_Write(file, bytes);
			byte[] kept = m_Read(file);

			if (kept == null || !JsScripts.Same(kept, bytes))
				throw new IOException("The device did not keep the file " + file);
		}

		// The bytes of a part, or null if the disk does not have them any more.
		internal byte[] Load(JsPart part)
		{
			byte[] bytes = m_Read(part.File);

			if (IsRight(part, bytes))
				return bytes;

			if (!m_Damaged.Contains(part.File))
				m_Damaged.Add(part.File);

			return null;
		}

		static bool IsRight(JsPart part, byte[] bytes) { return bytes != null && bytes.Length == part.Size && JsPartList.NameOf(bytes) == part.File; }

		internal bool IsThere(string name)
		{
			if (Find(name) == null || !m_State.Now.Wanted.Contains(name))
				return false;

			foreach (JsPart part in Now.List.With(new[] { name }).Values)
				if (m_Damaged.Contains(part.File))
					return false;

			return true;
		}

		// ---- what is on its way ----

		void Begin(string name, Action<Exception> done)
		{
			Job job = m_Jobs.Find(j => j.Name == name);

			if (job == null)
				m_Jobs.Add(job = new Job { Name = name });

			job.Done += done;

			if (!m_IsBusy)
				Start();
		}

		// The first job, from its beginning.
		void Start()
		{
			m_IsBusy = true;
			m_Jobs[0].Set = null;
			Step(false, null);
		}

		// Goes on with the first job until the network has to answer, or to its end. Only what is inside of the try is a fault of the job: what a function of the game throws goes to the game.
		void Step(bool isAnswer, byte[] bytes)
		{
			Job job = m_Jobs[0];
			Exception error = null;
			int ticket = ++m_Ticket;
			m_Ask = null;

			try
			{
				if (m_CannotRead != null)
					throw new IOException("The device could not read which parts it has: " + m_CannotRead.Message, m_CannotRead);

				if (isAnswer && bytes == null)
					throw new IOException("The file " + (job.Set == null ? JsPartList.FileName : "of the part " + job.Missing[job.Missing.Count - 1].Name) + " did not come");

				if (isAnswer && job.Set == null)
					GotList(job, bytes);
				else if (isAnswer)
					GotPart(job, bytes);
				else if (job.Name != null && Now != null && Now.List.Has(job.Name))
					Want(job, Now.And(job.Name));
				else
					m_Ask = JsPartList.FileName;
			}
			catch (Exception e)
			{
				m_Ask = null;
				error = e;
			}

			if (m_Ask != null)
				error = Fetch(m_Ask, ticket);

			// The answer can be here already, and then another step has done the rest.
			if (ticket == m_Ticket && (error != null || m_Ask == null))
				End(error);
		}

		Exception Fetch(string file, int ticket)
		{
			try
			{
				// Who answers twice, or after something else was asked, is not heard.
				m_Fetch(file, bytes => { if (ticket == m_Ticket) Step(true, bytes); });
				return null;
			}
			catch (Exception e) when (ticket == m_Ticket)
			{
				return e;
			}
		}

		void GotList(Job job, byte[] bytes)
		{
			JsPartList list = JsPartList.Read(bytes, m_IsSigned);

			if (list.App != m_App)
				throw new InvalidDataException("The list of parts is for " + list.App + " and not for " + m_App);

			if (list.Number > Math.Max(m_State.Highest, m_NewerThan))
				Want(job, new PartSet(bytes, list, Now, job.Name));
			else if (job.Name != null)
				throw new InvalidDataException("There is no part " + job.Name + " in list " + list.Number);
			else if (Now != null)
				Want(job, Now.And(null)); // for what is damaged, and for parts that a newer app can run
		}

		void Want(Job job, PartSet set)
		{
			var missing = new Dictionary<string, JsPart>();
			var known = new List<string>(m_State.Known);
			var old = new List<string>(m_State.Old);

			foreach (JsPart part in set.Parts.Values)
			{
				if (!PartsOfEngine.IsKnown(part.Kind) && !Kinds.ContainsKey(part.Kind))
					throw new InvalidDataException("The part " + part.Name + " is of the kind " + part.Kind + ", which this app does not know");

				old.Remove(part.File);

				// One that is not in use can be left of a download that did not come to its end.
				if (m_Damaged.Contains(part.File) || !m_State.Uses(part.File) && (!known.Contains(part.File) || Load(part) == null))
					missing[part.File] = part;
			}

			foreach (string file in missing.Keys)
				if (!known.Contains(file))
					known.Add(file);

			// The state names a file before it is there, so none is ever forgotten on the device.
			if (known.Count > m_State.Known.Count || old.Count < m_State.Old.Count)
				Save(new PartsState(m_State) { Known = known, Old = old });

			job.Set = set;
			job.Missing = new List<JsPart>(missing.Values);
			Next(job);
		}

		void Next(Job job)
		{
			if (job.Missing.Count > 0)
				m_Ask = job.Missing[job.Missing.Count - 1].File;
			else if (!job.Set.IsSame(Now))
				Save(new PartsState(m_State) { Now = job.Set, Before = Now != null && Now.List.Number != job.Set.List.Number ? Now : m_State.Before, Highest = Math.Max(m_State.Highest, job.Set.List.Number) }.WithOld());
		}

		void GotPart(Job job, byte[] bytes)
		{
			JsPart part = job.Missing[job.Missing.Count - 1];

			if (!IsRight(part, bytes))
				throw new InvalidDataException("The part " + part.Name + " came damaged: " + bytes.Length + " bytes of " + part.Size + (bytes.Length == part.Size ? ", and others" : ""));

			if (PartsOfEngine.IsKnown(part.Kind))
				JsScripts.Read(bytes);

			Keep(part.File, bytes);
			m_Damaged.Remove(part.File);
			job.Missing.RemoveAt(job.Missing.Count - 1);
			Next(job);
		}

		void End(Exception error)
		{
			Job job = m_Jobs[0];
			m_Jobs.RemoveAt(0);
			m_IsBusy = false;
			m_Ticket++;

			try
			{
				job.Done?.Invoke(error);
			}
			finally
			{
				if (!m_IsBusy && m_Jobs.Count > 0)
					Start();
			}
		}
	}
}
