using System;
using System.Collections.Generic;

namespace JsEngine
{
	/// <summary>
	/// Libraries that are written in JavaScript, such as those of npm, as a part of the engine: they load when a script needs them, and a script that puts something else in place of
	/// <c>Array.prototype.map</c> does not break them. Name them after the other <see cref="EngineOptions.Libraries"/>.
	/// </summary>
	public static class JsPackage
	{
		/// <summary>A global that loads at the first touch: <c>JsPackage.Global("Temporal", () => asset.text)</c>.</summary>
		/// <param name="name">
		/// The global, which is also the name of its lines in the stack of an error. Several with spaces between them if one text makes them all: "URL URLSearchParams". What a script puts
		/// in the place of one before the text is there stays.
		/// </param>
		/// <param name="text">Gives the text: a script that makes the global, as npm packages have one for browsers, or a module that exports it.</param>
		public static JsLibrary Global(string name, Func<string> text)
		{
			if (name == null || text == null)
				throw new ArgumentNullException(name == null ? nameof(name) : nameof(text));

			return new JsLibrary(r => new PackageGlobal(r, name, text).Offer());
		}

		/// <summary>A module that scripts import by its name: <c>import { Temporal } from "temporal"</c>. The names of packages come before <see cref="EngineOptions.ModuleLoader"/>.</summary>
		public static JsLibrary Module(string name, Func<string> text)
		{
			if (name == null || text == null)
				throw new ArgumentNullException(name == null ? nameof(name) : nameof(text));

			return new JsLibrary(r => AddTo(r, name, text));
		}

		/// <summary>
		/// The same for a text that the game gets later: <c>await import("temporal")</c> calls start, once, and goes on when its argument has the text. After a failure the next import asks again.
		/// An <c>import .. from</c>, which cannot wait, works from then on.
		/// </summary>
		public static JsLibrary Download(string name, Action<JsDownload> start)
		{
			if (name == null || start == null)
				throw new ArgumentNullException(name == null ? nameof(name) : nameof(start));

			return new JsLibrary(r =>
			{
				var download = new JsDownload(r, name, start);
				AddTo(r, name, () => download.Text);
				Func<string, int, bool> before = r.ImportLater;
				r.ImportLater = (specifier, to) => specifier == name ? download.Import(to) : before != null && before(specifier, to);
			});
		}

		// A function of C# that the texts of packages see as a global of this name, and scripts do not.
		internal static void Give(Runtime r, string name, Native native) { Originals.Of(r).Give(name, native); }

		static void AddTo(Runtime r, string name, Func<string> text)
		{
			Originals originals = Originals.Of(r);
			Func<string, string, ModuleSource> before = r.ModuleLoader;
			r.ModuleLoader = (specifier, referrer) =>
			{
				if (specifier != name)
					return before != null ? before(specifier, referrer) : null;

				string code = text();
				return code != null ? new ModuleSource { Name = name, Text = code, Compiled = originals.PutInto } : null;
			};
		}
	}

	/// <summary>The text of a package on its way: <see cref="JsPackage.Download"/>. Use it on the thread of the engine.</summary>
	public sealed class JsDownload
	{
		readonly Runtime R;
		readonly Action<JsDownload> m_Start;
		readonly List<JsObject> m_Waiting = new List<JsObject>(); // a promise for each import
		bool m_IsOnTheWay;

		internal string Text { get; private set; }

		internal JsDownload(Runtime runtime, string name, Action<JsDownload> start)
		{
			R = runtime;
			Name = name;
			m_Start = start;
		}

		/// <summary>The name in the import.</summary>
		public string Name { get; }

		/// <summary>Here is the text. Who waits goes on in the next <see cref="Engine.Tick"/>. Check first that it is yours: JsScripts.Read of the Unity package compares its hash and signature.</summary>
		public void Done(string text) { End(text ?? throw new ArgumentNullException(nameof(text)), null); }

		/// <summary>There is no text now. Each import that waits is an Error with this message, which a script can catch.</summary>
		public void Fail(string message) { End(null, message ?? ""); }

		// Stack[to] = the promise of an import that waits. False: the text is there.
		internal bool Import(int to)
		{
			int c;

			if (Text != null)
				return false;

			JsObject arrived = R.NewPromise();
			m_Waiting.Add(arrived);

			if (!m_IsOnTheWay)
			{
				m_IsOnTheWay = true;

				try
				{
					m_Start(this);
				}
				catch (Exception e)
				{
					Fail(e.Message);
				}
			}

			// arrived.then(() => import(name))
			if (!R.Reserve(2, out c))
				return true;

			R.Stack[c] = Value.Of(arrived);
			R.Stack[c + 1] = Value.Of(new JsFunction { Name = "", Native = (r, at, n, result) => r.Import(Name, null, "", result) });
			R.Then(c, 1, to);
			return true;
		}

		void End(string text, string message)
		{
			if (!m_IsOnTheWay)
				throw new InvalidOperationException("nobody waits for " + Name);

			Text = text;
			m_IsOnTheWay = false;
			JsObject[] waiting = m_Waiting.ToArray();
			m_Waiting.Clear();
			Entry entry = R.Open();

			foreach (JsObject promise in waiting)
				if (text != null)
					R.ResolvePromise(promise, Value.Undefined);
				else
					R.RejectPromise(promise, R.NewError(message));

			R.Close(ref entry);
		}
	}
}
