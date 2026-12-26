// UnityWebRequest over HttpClient, and Unity's way to come back to the main thread after an await: for the sample Web.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace UnityEngine
{
	public class AsyncOperation { public event Action<AsyncOperation> completed; internal void End() { completed?.Invoke(this); } }

	/// <summary>What awaits have left goes on in a frame.</summary>
	public sealed class MainThread : SynchronizationContext
	{
		readonly ConcurrentQueue<Action> m_Waiting = new ConcurrentQueue<Action>();
		public override void Post(SendOrPostCallback d, object state) { m_Waiting.Enqueue(() => d(state)); }

		public void Run()
		{
			for (int k = m_Waiting.Count; k > 0 && m_Waiting.TryDequeue(out Action a); k--)
				a();
		}
	}
}

namespace UnityEngine.Networking
{
	public class DownloadHandler { public byte[] data { get; internal set; } = new byte[0]; }
	public class DownloadHandlerBuffer : DownloadHandler { }
	public class UploadHandler { internal byte[] Data; }
	public class UploadHandlerRaw : UploadHandler { public UploadHandlerRaw(byte[] data) { Data = data; } }
	public class UnityWebRequestAsyncOperation : AsyncOperation { }

	public class UnityWebRequest : IDisposable
	{
		public enum Result { InProgress, Success, ConnectionError, ProtocolError, DataProcessingError }

		static readonly HttpClient s_Http = new HttpClient();
		readonly HttpRequestMessage m_Message;
		readonly CancellationTokenSource m_Stop = new CancellationTokenSource();
		Dictionary<string, string> m_Headers;

		public UnityWebRequest(string url, string method) { m_Message = new HttpRequestMessage(new HttpMethod(method), url); this.url = url; }
		public string url { get; private set; }
		public DownloadHandler downloadHandler { get; set; }
		public UploadHandler uploadHandler { get; set; }
		public int redirectLimit { get; set; }
		public long responseCode { get; private set; }
		public string error { get; private set; }
		public Result result { get; private set; }
		readonly List<KeyValuePair<string, string>> m_Sent = new List<KeyValuePair<string, string>>();
		public void SetRequestHeader(string name, string value) { m_Sent.Add(new KeyValuePair<string, string>(name, value)); }
		public Dictionary<string, string> GetResponseHeaders() { return m_Headers; }
		public void Abort() { m_Stop.Cancel(); }
		public void Dispose() { }

		// For the sample Parts, whose coroutine the stub runs at once: what Server has for the address is there at once too.
		public static Func<string, byte[]> Server; // null: no network
		public int timeout;
		bool m_IsGet;
		public static UnityWebRequest Get(string url) { return new UnityWebRequest(url, "GET") { downloadHandler = new DownloadHandlerBuffer(), m_IsGet = true }; }

		public UnityWebRequestAsyncOperation SendWebRequest()
		{
			var operation = new UnityWebRequestAsyncOperation();

			if (m_IsGet)
			{
				byte[] data = Server?.Invoke(url);
				result = data != null ? Result.Success : Result.ConnectionError;
				downloadHandler.data = data;
				operation.End();
				return operation;
			}

			Send(operation);
			return operation;
		}

		async void Send(UnityWebRequestAsyncOperation operation)
		{
			await Task.Yield(); // never at once

			if (uploadHandler != null)
				m_Message.Content = new ByteArrayContent(uploadHandler.Data);

			foreach (KeyValuePair<string, string> header in m_Sent)
				if (!m_Message.Headers.TryAddWithoutValidation(header.Key, header.Value))
					m_Message.Content?.Headers.TryAddWithoutValidation(header.Key, header.Value);

			try
			{
				HttpResponseMessage answer = await s_Http.SendAsync(m_Message, m_Stop.Token);
				downloadHandler.data = await answer.Content.ReadAsByteArrayAsync();
				m_Headers = answer.Headers.Concat(answer.Content.Headers).ToDictionary(h => h.Key, h => string.Join(", ", h.Value));
				responseCode = (long)answer.StatusCode;
				url = answer.RequestMessage.RequestUri.AbsoluteUri;
				result = responseCode >= 400 ? Result.ProtocolError : Result.Success;
				error = responseCode >= 400 ? "HTTP/1.1 " + responseCode : null;
			}
			catch (Exception e)
			{
				result = Result.ConnectionError;
				error = m_Stop.IsCancellationRequested ? "Request aborted" : e.Message;
			}

			operation.End();
		}
	}
}
