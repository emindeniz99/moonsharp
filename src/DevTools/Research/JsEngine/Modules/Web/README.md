# Web: what libraries of npm ask for

`URL`, `fetch`, `WebSocket`, `TextEncoder`, `AbortController` and more are no part of JavaScript: a browser brings them, and Node. A library of npm that names one of them stops here with a ReferenceError. This
[module](../README.md) has them, each part apart, so that a game takes what it needs.

They are written in **JavaScript**, one file each, and [Package](../Package/README.md) makes them parts of the engine. So a part costs a game its text and next to nothing in machine code, runs when a script names it the
first time, and can come later over the network. C# does only what JavaScript cannot, or not fast enough.

```cs
Libraries =
{
	JsLibrary.TypedArrays,
	JsWeb.Events(() => events.text),                 // events.js, a TextAsset or a download
	JsWeb.Url(() => url.text),
	JsWeb.Fetch(() => fetch.text, MyNetwork.Send),   // MyNetwork: below
}
```

**In Unity** import the sample *Web* and tick *Web* in *Project Settings > JavaScript Engine*: its component has a field for each file and gives them to the engine, with a network of `UnityWebRequest` and `ClientWebSocket`.

| Line | Globals | In C# | Text, with gzip | Needs |
|---|---|---|---:|---|
| `JsWeb.Events` | `Event` `CustomEvent` `EventTarget` `AbortController` `AbortSignal` | nothing | 13.2 KB, 4.0 | the clock of `Engine.Tick` for `AbortSignal.timeout` |
| `JsWeb.Url` | `URL` `URLSearchParams` | nothing | 23.7, 7.4 | |
| `JsWeb.Encoding` | `TextEncoder` `TextDecoder` | UTF-8 | 8.2, 3.0 | typed arrays |
| `JsWeb.Base64` | `atob` `btoa` | nothing | 1.4, 0.8 | typed arrays |
| `JsWeb.StructuredClone` | `structuredClone` | what an object is | 5.6, 2.1 | typed arrays |
| `JsWeb.Performance` | `performance` | the clock | 0.7, 0.4 | |
| `JsWeb.Crypto` | `crypto` | random bytes | 1.6, 0.8 | typed arrays |
| `JsWeb.Fetch` | `fetch` `Headers` `Request` `Response` `Blob` `File` `FormData` | UTF-8, the way to your network | 23.8, 7.1 | `Events`, `Url`, typed arrays |
| `JsWeb.WebSocket` | `WebSocket` `MessageEvent` `CloseEvent` | UTF-8, the way to your network | 7.1, 2.6 | `Events`, `Url`, typed arrays |
| `JsWeb.DOMException` | `DOMException` | the title of its stack | 3.1, 1.4 | |

All together 88.5 KB, 30.7 with gzip; made smaller by a minifier 51.5 and 21.0. The errors are of the class `DOMException` when that part is there, else an `Error` with the same `name`. `setTimeout` is in the engine.
`AbortController` and `AbortSignal` are in the engine too, in a few lines without events. With `JsWeb.Events` those of the web stand in their place, and `this.wait(2, signal)` of a Unity component takes both.
In a Unity game that leaves parts of JavaScript out (*Small* on the settings' page) the tick *Web* keeps the typed arrays and `WeakRef`. `Url`, `Encoding`, `Crypto`, `Fetch` and `WebSocket` have
regular expressions in their texts, which *Small* keeps too: a game without them gets an error that names their tick.

## Your network

The engine opens no connection. `fetch` gives your code a [`JsRequest`](JsRequest.cs), which answers it when it wants to, on the thread of the engine:

```cs
static void Send(JsRequest request)
{
	if (new Uri(request.Url).Host != "api.example.com") { request.Fail("not allowed"); return; } // scripts choose the address

	var web = new UnityWebRequest(request.Url, request.Method) { downloadHandler = new DownloadHandlerBuffer() };
	// .. Headers and Body
	request.Aborted = web.Abort;
	web.SendWebRequest().completed += done => request.Answer((int)web.responseCode, body: web.downloadHandler.data);
}
```

`WebSocket` gives it a [`JsSocket`](JsSocket.cs): set `SendText`, `SendBytes` and `Close`, and call `Opened`, `Received` and `Closed`. Whole ones: [UnityNetwork.cs](../../Unity/Samples/Web/UnityNetwork.cs) for Unity,
[HttpNetwork.cs](Tests/HttpNetwork.cs) for .NET with `HttpClient`. A browser (WebGL) has no `ClientWebSocket`; there a `.jslib` of the game has to fill it. An exception in your code is a request that failed, for the script.
What the script gets arrives in the next `Engine.Tick`.

## What is not there

- **Streams**: no `response.body`, no `blob.stream()`, no `TextDecoderStream`. A body comes whole. A polyfill such as `web-streams-polyfill` can be a package of its own, but nothing here gives it data.
- **`crypto.subtle`**, and `performance.mark`, `measure` and their entries.
- **Encodings** other than UTF-8, UTF-16 and windows-1252, which `latin1` and `ascii` mean on the web too.
- **`URL.createObjectURL`**, `URLPattern`, `MessageChannel`, `BroadcastChannel`, `XMLHttpRequest`, `navigator`, `window`.
- **`fetch` leaves the rules of a page away**: no CORS, no cookies, no cache. What a browser forbids, such as the header `Cookie`, reaches your code. `credentials`, `mode` and `cache` can be read again and do nothing.
- **`WebSocket.binaryType` starts as `"arraybuffer"`**, not `"blob"`, which works when `Fetch` is there. `bufferedAmount` counts only what was sent after the end.

**For TypeScript** put [web.d.ts](web.d.ts) beside `engine.d.ts` in place of `abort.d.ts`, not `"DOM"` into `lib`, which says that all of this exists. In Unity *Assets > Create > JavaScript Types for Code Editors* adds it with the tick.

## Which one: C# or JavaScript?

Each part was JavaScript first. µs for a call, NativeAOT and IL2CPP (Unity 6000.0.85f1, `-O3`), both x64, at 7aea241a on a cloud machine with 4 cores: the best of six runs in one start, and the middle one of three starts. They differ
by up to 10%, `encode` and the events by up to a half. A phone takes longer, not measured. **Bold** is what the module does.

| | in C# | in JavaScript |
|---|---:|---:|
| `encode`, 3,000 letters | **28, 50** | 312, 297 |
| `encode`, 9 letters | **0.28, 0.57** | 1.5, 2.3 |
| `decode`, 3,000 bytes of ASCII | **7, 14** | 266, 242 |
| `decode`, 9,000 bytes of Japanese | **24, 38** | 1,250, 1,250 |
| `btoa`, 3,000 letters | by the engine's `toBase64` **230, 230** | 430, 617 |
| `atob`, 4,000 letters | by the engine's `fromBase64` **77, 180** | 336, 516 |
| `structuredClone`, 150 objects with 1,000 numbers | `JSON` there and back 148, 258 | **297, 391** |
| `new URL(address)` | | **17, 22** |
| `searchParams.get(name)` | | **0.7, 1.0** |
| `new Event`, `dispatchEvent` | | **2.4, 2.4** and **1.2, 1.3** |
| `new AbortController` with `abort` | | **5, 11** |
| `crypto.randomUUID()` | | **3.3, 5.4** |
| `performance.now()` | | **0.15, 0.20** |

So UTF-8 is C#, 4 to 50 times as fast. `DOMException` and the encoding can do without their C#, which `WEB_IN_JAVASCRIPT=1` tests. `structuredClone` asks C# only what an object is, which no script can find out: whether
`{}` is a `Proxy`, or a thing with a prototype of its own is a `Map`. URL and events stay JavaScript: nobody makes 1,000 addresses in a frame.

## What it costs

ARM64 code of IL2CPP (Unity 6000.0.85f1, `-Os`), bytes, measured by `../size.sh`; the texts are assets and come on top: the table above.

| | machine code, High | download | machine code, Minimal | download |
|---|---:|---:|---:|---:|
| Package, which all need | 13,272 | 8,735 | 17,540 | 11,548 |
| all ten parts | 24,136 | 17,340 | 21,464 | 18,069 |
| **together** | **37,408** | **26,075** | **39,004** | **29,617** |

At High a game pays for the parts that it names. On top of Package: `Events`, `Url` and `Base64` nothing, `DOMException` 1.7 KB of code, `Performance` 1.8, `StructuredClone` 3.5, `Encoding` 4.3, `Crypto` 5.2, `Fetch` 8.6 and
`WebSocket` 9.9, both with the encoding in it. The first 1.7 are the same in all of them. `UnityWebRequest` and its handlers are the game's own and not in the numbers.

A game without the tick has nothing of it: at High the same bytes as before.

## Tests

`Tests/check.sh` runs them all; `check.sh PROGRAM` takes a finished program, such as one of IL2CPP.

- **[Web Platform Tests](https://github.com/web-platform-tests/wpt)**, those of the browsers, at the commit in `Tests/wpt-commit.txt`: 236 files with their variants, 10,412 tests. 9,986 pass; `Tests/expected.txt` has the others with
  what they said. They ask for the encodings, streams and `crypto.subtle` that are not there, for the rules of a page, or for names of hosts that browsers refuse and `toASCII` of the standard takes (245). IL2CPP has 26
  more: Unity's `Normalize` leaves letters above U+FFFF as they are, `expected-unity.txt`.
- **Node 24**, line by line: 40,000 random addresses, 3,000 random values for `structuredClone`, 666 lines of encodings, and `parts.js`, which also compares which members each class has.
- **Packages of npm** (`Tests/npm.sh`): `ky`, `axios`, `uuid`, `nanoid`, `jwt-decode`, `openapi-fetch`, `wretch`, `reconnecting-websocket`, `partysocket` and `js-base64` against a server, 21 of 21.
- **Scripts that do harm** (`web-tests hostile SEED COUNT`): random calls with values that throw, are huge or lie, after the script has replaced parts of the library, and a network that answers twice, late, with nonsense or never.
  The host gets a `JsException` and nothing else, and the limits for time and memory hold: 600 scripts in IL2CPP, the longest call 156 ms with a limit of 150.
- What only C# can ask (`Host.cs`), `HttpClient` and `ClientWebSocket` against a server (`network.js`), and the types (`Tests/types.sh`, with `tsc`).
