using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace JsEngine
{
	// Parts of one list that are installed together. It never changes.
	sealed class PartSet
	{
		public readonly JsPartList List;
		public readonly List<string> Wanted; // the names that somebody asked for
		public readonly Dictionary<string, JsPart> Parts; // these and what they need
		readonly byte[] m_Bytes; // of the list with its signature, which is looked at again at each start

		// Of the set before: what is still in this list. And one name more, or null.
		public PartSet(byte[] bytes, JsPartList list, PartSet before, string name)
		{
			m_Bytes = bytes;
			List = list;
			Wanted = new List<string>();

			if (before != null)
				foreach (string one in before.Wanted)
					if (list.Has(one))
						Wanted.Add(one);

			if (name != null && !Wanted.Contains(name))
				Wanted.Add(name);

			Parts = list.With(Wanted);
		}

		PartSet(byte[] bytes, JsPartList list, List<string> wanted, Dictionary<string, JsPart> parts)
		{
			m_Bytes = bytes;
			List = list;
			Wanted = wanted;
			Parts = parts;
		}

		public PartSet And(string name) { return new PartSet(m_Bytes, List, this, name); }

		public bool IsSame(PartSet other)
		{
			if (other == null || List.Number != other.List.Number || Wanted.Count != other.Wanted.Count || !Wanted.TrueForAll(other.Wanted.Contains) || Parts.Count != other.Parts.Count)
				return false;

			foreach (JsPart part in Parts.Values)
				if (!other.Has(part.Name, part.File))
					return false;

			return true;
		}

		public bool Has(string name, string file)
		{
			JsPart part;
			return Parts.TryGetValue(name, out part) && part.File == file;
		}

		// A line for each part: its file, + for one that is wanted, and its name. The list alone would not do, since a newer app can choose another one for its engine.
		public void WriteTo(Dictionary<string, string> files, string name)
		{
			var lines = new List<string>();

			foreach (JsPart part in Parts.Values)
				lines.Add(part.File + (Wanted.Contains(part.Name) ? "+" : " ") + part.Name);

			files.Add(name, Convert.ToBase64String(m_Bytes));
			files.Add(name + ".parts", string.Join("\n", lines));
		}

		// Null if it is not there, or if this app does not take it any more.
		public static PartSet ReadFrom(JsScripts files, string name, string app, Func<byte[], byte[], bool> isSigned, int newerThan)
		{
			string list, lines;

			if (!files.Files.TryGetValue(name, out list) || !files.Files.TryGetValue(name + ".parts", out lines))
				return null;

			try
			{
				byte[] bytes = Convert.FromBase64String(list);
				JsPartList from = JsPartList.Read(bytes, isSigned);

				if (from.App != app || from.Number <= newerThan)
					return null;

				var wanted = new List<string>();
				var parts = new Dictionary<string, JsPart>();

				foreach (string line in lines.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
				{
					string file = line.Substring(0, 64), part = line.Substring(65);
					JsPart found = null;

					foreach (JsPart p in from.Parts)
						if (p.Name == part && p.File == file && p.Engine <= Engine.Version)
							found = p;

					if (found == null)
						return null;

					parts.Add(part, found);

					if (line[64] == '+')
						wanted.Add(part);
				}

				return new PartSet(bytes, from, wanted, parts);
			}
			catch (InvalidDataException)
			{
				return null; // the key was replaced
			}
		}
	}

	// What the device knows of its parts. It never changes, but for what Open deletes.
	sealed class PartsState
	{
		public PartSet Now, Before; // or null
		public int Highest; // the number of the newest list that was ever installed
		public List<string> Known = new List<string>(); // all files that can be on the device
		public List<string> Old = new List<string>(); // those of them that nobody needs at the next start

		public PartsState() { }

		public PartsState(PartsState other)
		{
			Now = other.Now;
			Before = other.Before;
			Highest = other.Highest;
			Known = other.Known;
			Old = other.Old;
		}

		public bool Uses(string file) { return Uses(Now, file) || Uses(Before, file); }

		static bool Uses(PartSet set, string file)
		{
			if (set != null)
				foreach (JsPart part in set.Parts.Values)
					if (part.File == file)
						return true;

			return false;
		}

		public PartsState WithOld()
		{
			Old = new List<string>(Known);
			Old.RemoveAll(Uses);
			return this;
		}

		// ---- the file: scripts with other names, since JsScripts has a hash ----

		public byte[] ToBytes(int sequence)
		{
			var files = new Dictionary<string, string>
			{
				{ "highest", Highest.ToString(CultureInfo.InvariantCulture) }, { "known", string.Join("\n", Known) }, { "old", string.Join("\n", Old) }
			};

			if (Now != null)
				Now.WriteTo(files, "now");

			if (Before != null)
				Before.WriteTo(files, "before");

			return new JsScripts(sequence.ToString(CultureInfo.InvariantCulture), files).ToBytes();
		}

		// Null if it was cut off.
		public static JsScripts Envelope(byte[] bytes)
		{
			try { return JsScripts.Read(bytes); }
			catch (InvalidDataException) { return null; }
		}

		public static PartsState Read(JsScripts files, string app, Func<byte[], byte[], bool> isSigned, int newerThan)
		{
			var state = new PartsState
			{
				Now = PartSet.ReadFrom(files, "now", app, isSigned, newerThan),
				Before = PartSet.ReadFrom(files, "before", app, isSigned, newerThan),
				Known = Names(files, "known"),
				Old = Names(files, "old")
			};

			if (state.Now != null == files.Files.ContainsKey("now") && state.Before != null == files.Files.ContainsKey("before"))
			{
				state.Highest = int.Parse(files.Files["highest"], CultureInfo.InvariantCulture);
				return state;
			}

			// The app takes another key, another name or only newer lists than some of this: the numbers of those lists say nothing any more.
			if (state.Now == null)
			{
				state.Now = state.Before;
				state.Before = null;
			}

			state.Highest = state.Now != null ? state.Now.List.Number : 0;
			return state.WithOld();
		}

		static List<string> Names(JsScripts files, string name) { return new List<string>(files.Files[name].Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries)); }
	}
}
