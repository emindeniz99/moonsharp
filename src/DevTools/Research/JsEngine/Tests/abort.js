// AbortController and AbortSignal, as Node has them.
const log = [], say = (...a) => log.push(a.map(String).join(' '));
const c = new AbortController(), s = c.signal;
say(s.aborted, s.reason, c.signal === s, s instanceof AbortSignal, typeof AbortController, Object.keys(globalThis).includes('AbortSignal'));
s.throwIfAborted();
let calls = 0;
const f = e => { calls++; say('heard', e.type, e.target === s, s.aborted, s.reason.name); };
s.addEventListener('abort', f); s.addEventListener('abort', f); s.addEventListener('other', () => say('never'));
const g = () => say('taken away'); s.addEventListener('abort', g); s.removeEventListener('abort', g);
s.onabort = () => say('onabort');
const t = new AbortController(); t.signal.onabort = () => say('first'); t.signal.addEventListener('abort', () => say('second')); t.signal.onabort = () => say('another first'); t.abort(); t.signal.onabort = null; say(t.signal.onabort);
const both = AbortSignal.any([new AbortController().signal, s]);
c.abort(); c.abort('again');
say(calls, s.aborted, s.reason.name, s.reason.message, both.aborted, both.reason === s.reason, s.reason instanceof Error);
try { s.throwIfAborted(); } catch (e) { say(e === s.reason); }
s.addEventListener('abort', () => say('too late'));
say(AbortSignal.abort().reason.name, AbortSignal.abort(0).reason, AbortSignal.abort(null).reason, AbortSignal.any([]).aborted, AbortSignal.any([AbortSignal.abort('x'), s]).reason);
try { new AbortSignal(); } catch (e) { say(e.name, e.message); }
try { AbortController(); } catch (e) { say(e.name); }
const own = Object.getOwnPropertyDescriptor(globalThis, 'AbortController'); say(own.configurable, own.enumerable);
AbortController = 5; say(AbortController);
log.join('\n');
