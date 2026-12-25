using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using JsEngine;

// fetch and WebSocket with HttpClient and ClientWebSocket. The answers come on other threads and wait in a queue: Pump on the thread of the engine, before Tick. In Unity an await comes
// back to the main thread by itself, and Post can call the action at once.
sealed class HttpNetwork
{
	static readonly HttpClient s_Http = new HttpClient();
	readonly ConcurrentQueue<Action> m_Arrived = new ConcurrentQueue<Action>();

	void Post(Action a) { m_Arrived.Enqueue(a); }

	public void Pump()
	{
		Action a;

		while (m_Arrived.TryDequeue(out a))
			a();
	}

	public async void Send(JsRequest request)
	{
		var stop = new CancellationTokenSource();
		request.Aborted = stop.Cancel;

		try
		{
			var message = new HttpRequestMessage(new HttpMethod(request.Method), request.Url);

			if (request.Body != null)
				message.Content = new ByteArrayContent(request.Body);

			for (int k = 0; k < request.Headers.Length; k += 2)
				if (!message.Headers.TryAddWithoutValidation(request.Headers[k], request.Headers[k + 1]))
					message.Content?.Headers.TryAddWithoutValidation(request.Headers[k], request.Headers[k + 1]);

			HttpResponseMessage answer = await s_Http.SendAsync(message, stop.Token);
			byte[] body = await answer.Content.ReadAsByteArrayAsync();
			string[] headers = answer.Headers.Concat(answer.Content.Headers).SelectMany(h => h.Value.SelectMany(value => new[] { h.Key, value })).ToArray();
			Post(() => request.Answer((int)answer.StatusCode, answer.ReasonPhrase, headers, body, answer.RequestMessage.RequestUri.AbsoluteUri));
		}
		catch (Exception e)
		{
			Post(() => request.Fail(e.Message));
		}
	}

	public async void Connect(JsSocket socket)
	{
		var connection = new ClientWebSocket();
		// One after the other, also when the script does not wait.
		Task last = Task.CompletedTask;
		void Then(Func<Task> next) { last = last.ContinueWith(t => next(), TaskScheduler.Default).Unwrap(); }

		socket.SendText = text => Then(() => connection.SendAsync(new ArraySegment<byte>(System.Text.Encoding.UTF8.GetBytes(text)), WebSocketMessageType.Text, true, CancellationToken.None));
		socket.SendBytes = bytes => Then(() => connection.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Binary, true, CancellationToken.None));
		socket.Close = (code, reason) => Then(() => connection.CloseOutputAsync(code == 1005 ? WebSocketCloseStatus.Empty : (WebSocketCloseStatus)code, code == 1005 ? null : reason, CancellationToken.None));

		try
		{
			foreach (string protocol in socket.Protocols)
				connection.Options.AddSubProtocol(protocol);

			await connection.ConnectAsync(new Uri(socket.Url), CancellationToken.None);
			Post(() => socket.Opened(connection.SubProtocol));
			var buffer = new byte[65536];

			while (true)
			{
				var whole = new MemoryStream();
				WebSocketReceiveResult part;

				do
				{
					part = await connection.ReceiveAsync(new ArraySegment<byte>(buffer), CancellationToken.None);
					whole.Write(buffer, 0, part.Count);
				}
				while (!part.EndOfMessage);

				byte[] bytes = whole.ToArray();

				if (part.MessageType == WebSocketMessageType.Close)
				{
					if (connection.State == WebSocketState.CloseReceived)
						await connection.CloseOutputAsync(part.CloseStatus ?? WebSocketCloseStatus.Empty, part.CloseStatusDescription, CancellationToken.None);

					Post(() => socket.Closed((int)(part.CloseStatus ?? WebSocketCloseStatus.Empty), part.CloseStatusDescription, true));
					return;
				}

				if (part.MessageType == WebSocketMessageType.Text)
					Post(() => socket.Received(System.Text.Encoding.UTF8.GetString(bytes)));
				else
					Post(() => socket.Received(bytes));
			}
		}
		catch (Exception)
		{
			Post(() => socket.Closed());
		}
	}
}
