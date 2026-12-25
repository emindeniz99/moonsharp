namespace JsEngine
{
	// AbortController and AbortSignal of the web, without its DOM: a listener is a function, and gets { type, target }. Written as a script, which is read when somebody says one of the names.
	sealed partial class Runtime
	{
		public void SetupAbort()
		{
			foreach (string name in new[] { "AbortController", "AbortSignal" })
			{
				Name key = NameOf(name, true);

				Getter(Global, name, (r, at, n, to) => r.ReadAbort(to) && r.GetFrom(r.Global, Value.Of(r.Global), key, to),
					(r, at, n, to) => { r.Define(r.Global, key, Flags.Writable | Flags.Configurable, r.Stack[at + 1]); return r.Return(to, Value.Undefined); });
			}
		}

		bool ReadAbort(int to)
		{
			int c;
			JsFunction script = Compiler.CompileScript(this, Abort, false, true, "AbortController");

			if (!Reserve(3, out c) || !Call(script, c, 0, c) || !CallWith((JsFunction)Stack[c].Object, Value.Undefined, 0, Value.Undefined, c))
				return false;

			var both = (JsArray)Stack[c].Object;
			// One that the game has made of its own stays.
			Define(Global, NameOf("AbortController", true), Flags.Writable | Flags.Configurable, both.Items[0]);
			Define(Global, NameOf("AbortSignal", true), Flags.Writable | Flags.Configurable, both.Items[1]);
			return true;
		}

		const string Abort = @"(function () {
	'use strict';
	const mine = {};
	let stop;
	const errorOf = (name, message) => { const e = new Error(message); Object.defineProperty(e, 'name', { value: name, writable: true, configurable: true }); return e; };
	class AbortSignal {
		#aborted = false; #reason; #listeners = []; #on = null; #call = e => { if (this.#on) this.#on.call(this, e); };
		constructor(by) { if (by !== mine) throw new TypeError('Illegal constructor'); }
		static { stop = (signal, reason) => signal.#stop(reason); }
		get aborted() { return this.#aborted; }
		get reason() { return this.#reason; }
		get onabort() { return this.#on; }
		set onabort(f) { this.#on = typeof f === 'function' ? f : null; if (this.#on) this.addEventListener('abort', this.#call); else this.removeEventListener('abort', this.#call); }
		throwIfAborted() { if (this.#aborted) throw this.#reason; }
		addEventListener(type, listener) { if (type === 'abort' && typeof listener === 'function' && !this.#aborted && !this.#listeners.includes(listener)) this.#listeners.push(listener); }
		removeEventListener(type, listener) { if (type === 'abort') this.#listeners = this.#listeners.filter(l => l !== listener); }
		#stop(reason) {
			if (this.#aborted) return;
			this.#aborted = true;
			this.#reason = reason === undefined ? errorOf('AbortError', 'This operation was aborted') : reason;
			const all = this.#listeners;
			this.#listeners = [];
			for (const listener of all)
				try { listener.call(this, { type: 'abort', target: this }); } catch (e) { Promise.reject(e); }
		}
		static abort(reason) { const signal = new AbortSignal(mine); signal.#stop(reason); return signal; }
		static timeout(ms) { const signal = new AbortSignal(mine); setTimeout(() => signal.#stop(errorOf('TimeoutError', 'The operation was aborted due to timeout')), ms); return signal; }
		static any(signals) {
			const all = [...signals], signal = new AbortSignal(mine), done = all.find(s => s.aborted);
			if (done) signal.#stop(done.reason);
			else for (const one of all) one.addEventListener('abort', () => signal.#stop(one.reason));
			return signal;
		}
	}
	class AbortController {
		#signal = new AbortSignal(mine);
		get signal() { return this.#signal; }
		abort(reason) { stop(this.#signal, reason); }
	}
	return [AbortController, AbortSignal];
})";
	}
}
