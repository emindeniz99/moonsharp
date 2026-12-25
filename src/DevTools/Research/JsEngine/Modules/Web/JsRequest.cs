using System;

namespace JsEngine
{
	/// <summary>A call of <c>fetch</c> on its way to the network of the game: <see cref="JsWeb.Fetch"/>. Use it on the thread of the engine. The first end counts, and what comes later is ignored.</summary>
	public sealed class JsRequest
	{
		readonly Runtime R;
		readonly JsObject m_Promise;
		bool m_IsDone;

		internal JsRequest(Runtime runtime, JsObject promise)
		{
			R = runtime;
			m_Promise = promise;
		}

		/// <summary>GET, POST ..</summary>
		public string Method { get; internal set; }

		/// <summary>The whole address. The scripts choose it: look at the host if they are not yours.</summary>
		public string Url { get; internal set; }

		/// <summary>A name in small letters, its value, the next name ..</summary>
		public string[] Headers { get; internal set; }

		/// <summary>Null without a body. Do not change the bytes: they can be those of a Blob that the script still has.</summary>
		public byte[] Body { get; internal set; }

		/// <summary>What the script wants with a redirect: follow, error or manual.</summary>
		public string Redirect { get; internal set; }

		/// <summary>Called when the script stops waiting, by its AbortController or a timeout.</summary>
		public Action Aborted { get; set; }

		/// <summary>The answer, also one with an error such as 404. The script goes on in the next <see cref="Engine.Tick"/>.</summary>
		/// <param name="headers">A name, its value, the next name .. Leave content-encoding away when the body is unpacked already.</param>
		/// <param name="body">Not copied.</param>
		/// <param name="url">Where it came from after redirects, if that is not <see cref="Url"/>.</param>
		public void Answer(int status, string statusText = "", string[] headers = null, byte[] body = null, string url = null)
		{
			if (m_IsDone)
				return;

			m_IsDone = true;
			Entry entry = R.Open();
			Value view;
			body = body ?? new byte[0];
			R.ViewBytes(body, 0, body.Length, out view);
			R.ResolvePromise(m_Promise, JsWeb.ListOf(R, Value.Of((double)status), Value.Of(statusText ?? ""), url != null ? Value.Of(url) : Value.Undefined, JsWeb.ListOf(R, headers ?? new string[0]), view));
			R.Close(ref entry);
		}

		/// <summary>There is no answer: no network, no such host. The script gets a TypeError with this message.</summary>
		public void Fail(string message)
		{
			if (m_IsDone)
				return;

			m_IsDone = true;
			Entry entry = R.Open();
			R.RejectPromise(m_Promise, R.NewTypeError(message ?? "fetch failed"));
			R.Close(ref entry);
		}

		internal void Abort()
		{
			if (m_IsDone)
				return;

			m_IsDone = true;
			Aborted?.Invoke();
		}
	}
}
