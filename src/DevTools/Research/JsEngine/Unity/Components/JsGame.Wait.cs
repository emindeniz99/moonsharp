using System;
using System.Collections.Generic;
using UnityEngine;

namespace JsEngine
{
	// Waiting in a script: await this.wait(2), this.waitUnscaled(2), this.waitFrame() and this.waitUntil(() => door.open), which end with the component, and the same functions
	// of the class, JsBehaviour.wait(2), which do not. Methods, since a global function `seconds` is hidden in each update(seconds), and since a wait has to know whose it is.
	public static partial class JsGame
	{
		enum WaitFor { Time, Unscaled, Frame, Test }

		sealed class Waiting
		{
			public WaitFor For;
			public double Due;
			public int Frame;
			public JsValue Test, Signal;
			public JsBehaviour Owner; // null: nobody's
			public JsPromise Promise; // null: it is over
		}

		static readonly List<Waiting> s_Waits = new List<Waiting>();
		static readonly Predicate<Waiting> s_IsOver = w => w.Promise == null;
		static JsValue s_Gone, s_NewController; // s_Gone: the error of a wait whose component is destroyed

		static void AddWaits(Engine engine)
		{
			JsValue type = engine.Global.Get("JsBehaviour"), proto = type.Get("prototype");

			foreach (KeyValuePair<string, WaitFor> one in new Dictionary<string, WaitFor> { { "wait", WaitFor.Time }, { "waitUnscaled", WaitFor.Unscaled }, { "waitFrame", WaitFor.Frame }, { "waitUntil", WaitFor.Test } })
			{
				string name = one.Key;
				WaitFor what = one.Value;
				JsValue f = engine.NewFunction(name, a => Wait(name, what, a));
				proto.Set(name, f);
				type.Set(name, f);
			}

			JsValue how = engine.NewObject();
			how.Set("get", engine.NewFunction("get destroyed", a => SignalOf(a.This.To<JsBehaviour>())));
			how.Set("configurable", true);
			engine.Global.Get("Object").Invoke("defineProperty", proto, "destroyed", how);
		}

		static JsValue Wait(string name, WaitFor what, JsArguments a)
		{
			if (a.This.IsNullish)
				throw new ArgumentException(name + " is a method: this." + name + "(..) in a component, or JsBehaviour." + name + "(..)");

			var w = new Waiting { For = what, Signal = a[what == WaitFor.Frame ? 0 : 1], Owner = a.This.Type == JsType.Function ? null : a.This.To<JsBehaviour>(), Promise = a.Engine.NewPromise() };
			JsValue promise = w.Promise.Value;

			if (what == WaitFor.Test)
			{
				if (a[0].Type != JsType.Function)
					throw new ArgumentException(name + " needs a function: " + name + "(() => door.open)");

				w.Test = a[0];
			}
			else if (what == WaitFor.Frame)
				w.Frame = Time.frameCount;
			else
			{
				double seconds = a[0].Type == JsType.Number ? a[0].AsNumber() : double.NaN;

				if (double.IsNaN(seconds))
					throw new ArgumentException(name + " needs the seconds, a number");

				w.Due = Now(what) + seconds;
			}

			if (!w.Signal.IsNullish && w.Signal.Get("aborted").Type != JsType.Boolean)
				throw new ArgumentException(name + ": the last argument is an AbortSignal, or nothing");

			if (!ReferenceEquals(w.Owner, null) && w.Owner.IsGone)
				w.Promise.RejectWith(Gone(a.Engine));
			else if (!IsAborted(w) && (what != WaitFor.Test || !Passes(w)))
				s_Waits.Add(w);

			return promise;
		}

		static double Now(WaitFor what) { return what == WaitFor.Time ? Time.timeAsDouble : Time.unscaledTimeAsDouble; }

		// Once per frame, after update() and before what goes on then. One that is made here has its turn in the next frame.
		static void LookAtWaits()
		{
			int count = s_Waits.Count;

			if (count == 0)
				return;

			double scaled = Now(WaitFor.Time), unscaled = Now(WaitFor.Unscaled);
			int frame = Time.frameCount;
			bool isOneOver = false;

			// A test can do anything, also end the engine with all its waits.
			for (int k = 0; k < count && k < s_Waits.Count; k++)
			{
				Waiting w = s_Waits[k];

				if (w.Promise != null && !IsAborted(w))
				{
					if (w.For == WaitFor.Test)
						Passes(w);
					else if (w.For == WaitFor.Frame ? frame != w.Frame : (w.For == WaitFor.Time ? scaled : unscaled) >= w.Due)
						End(w).Resolve();
				}

				isOneOver |= w.Promise == null;
			}

			if (isOneOver)
				s_Waits.RemoveAll(s_IsOver);
		}

		static JsPromise End(Waiting w)
		{
			JsPromise p = w.Promise;
			w.Promise = null;
			return p;
		}

		static bool IsAborted(Waiting w)
		{
			if (w.Signal.IsNullish || !w.Signal.Get("aborted").IsTruthy)
				return false;

			End(w).RejectWith(w.Signal.Get("reason"));
			return true;
		}

		// Whether it is over: the test says yes, or fails.
		static bool Passes(Waiting w)
		{
			try
			{
				if (!w.Test.Call().IsTruthy || w.Promise == null)
					return w.Promise == null;

				End(w).Resolve();
			}
			catch (JsException e) when (!e.IsLimit && w.Promise != null)
			{
				End(w).RejectWith(e.Value);
			}
			catch (JsException e) when (w.Promise != null)
			{
				End(w); // no script can catch a limit
				Report(e, w.Owner);
			}

			return true;
		}

		// ---- the end of a component ----

		static JsValue Gone(Engine engine)
		{
			if (s_Gone.IsNullish)
				s_Gone = engine.Run("(e => { e.name = 'AbortError'; return e; })(new Error('the component was destroyed'))", "destroyed");

			return s_Gone;
		}

		static bool IsGone(JsException e) { return !s_Gone.IsNullish && e.Value.Equals(s_Gone); }

		static JsValue SignalOf(JsBehaviour b)
		{
			if (b.Controller.IsNullish)
			{
				if (s_NewController.IsNullish)
					s_NewController = Engine.Run("const C = AbortController; () => new C()", "destroyed");

				b.Controller = s_NewController.Call();

				if (b.IsGone)
					b.Controller.Invoke("abort", Gone(Engine));
			}

			return b.Controller.Get("signal");
		}

		// Its waits fail, so that each `finally` runs. The error is not shown if nobody catches it.
		internal static void EndWaits(JsBehaviour b)
		{
			for (int k = 0; k < s_Waits.Count; k++)
				if (ReferenceEquals(s_Waits[k].Owner, b) && s_Waits[k].Promise != null)
					End(s_Waits[k]).RejectWith(Gone(s_Engine));

			if (b.Controller.IsNullish)
				return;

			JsValue controller = b.Controller;
			b.Controller = default(JsValue);
			controller.Invoke("abort", Gone(s_Engine));
		}
	}
}
