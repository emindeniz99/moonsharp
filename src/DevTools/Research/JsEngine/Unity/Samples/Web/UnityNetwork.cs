#if JSENGINE_WEB
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.Networking;

namespace JsEngine.Samples
{
	/// <summary>
	/// What fetch and WebSocket of the scripts do in this game: UnityWebRequest and .NET's ClientWebSocket. Change it as the game needs it. With scripts that are not your own, look at the
	/// host of the address first.
	/// </summary>
	public static class UnityNetwork
	{
		/// <summary>For JsWeb.Fetch. In a browser (WebGL) the server has to allow the page: CORS.</summary>
		public static void Send(JsRequest request)
		{
			var web = new UnityWebRequest(request.Url, request.Method) { downloadHandler = new DownloadHandlerBuffer(), redirectLimit = request.Redirect == "follow" ? 32 : 0 };

			if (request.Body != null)
				web.uploadHandler = new UploadHandlerRaw(request.Body);

			for (int k = 0; k < request.Headers.Length; k += 2)
				web.SetRequestHeader(request.Headers[k], request.Headers[k + 1]);

			request.Aborted = web.Abort;
			web.SendWebRequest().completed += done =>
			{
				if (web.result == UnityWebRequest.Result.ConnectionError || web.result == UnityWebRequest.Result.DataProcessingError)
					request.Fail(web.error);
				else
				{
					var headers = new List<string>();

					foreach (KeyValuePair<string, string> header in web.GetResponseHeaders() ?? new Dictionary<string, string>())
					{
						headers.Add(header.Key);
						headers.Add(header.Value);
					}

					request.Answer((int)web.responseCode, "", headers.ToArray(), web.downloadHandler.data, web.url);
				}

				web.Dispose();
			};
		}

		/// <summary>For JsWeb.WebSocket. Not in a browser (WebGL): there it needs a .jslib. Unity comes back to the main thread after each await.</summary>
		public static async void Connect(JsSocket socket)
		{
#if UNITY_WEBGL && !UNITY_EDITOR
			await Task.CompletedTask;
			socket.Closed();
#else
			using (var connection = new ClientWebSocket())
			{
				var waiting = new Queue<Func<Task>>();
				bool isSending = false;

				// One after the other: ClientWebSocket takes the next message when the last one has gone.
				async void Then(Func<Task> next)
				{
					waiting.Enqueue(next);

					if (isSending)
						return;

					isSending = true;

					try
					{
						while (waiting.Count > 0)
							await waiting.Dequeue()();
					}
					catch (Exception)
					{
						connection.Abort(); // and the loop below ends
					}

					isSending = false;
				}

				socket.SendText = text => Then(() => connection.SendAsync(new ArraySegment<byte>(System.Text.Encoding.UTF8.GetBytes(text)), WebSocketMessageType.Text, true, CancellationToken.None));
				socket.SendBytes = bytes => Then(() => connection.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Binary, true, CancellationToken.None));
				socket.Close = (code, reason) => Then(() => connection.CloseOutputAsync(code == 1005 ? WebSocketCloseStatus.Empty : (WebSocketCloseStatus)code, code == 1005 ? null : reason, CancellationToken.None));

				try
				{
					foreach (string protocol in socket.Protocols)
						connection.Options.AddSubProtocol(protocol);

					await connection.ConnectAsync(new Uri(socket.Url), CancellationToken.None);
					socket.Opened(connection.SubProtocol);
					var buffer = new ArraySegment<byte>(new byte[16384]);

					while (true)
					{
						var whole = new MemoryStream();
						WebSocketReceiveResult part;

						do
						{
							part = await connection.ReceiveAsync(buffer, CancellationToken.None);
							whole.Write(buffer.Array, 0, part.Count);
						}
						while (!part.EndOfMessage);

						if (part.MessageType == WebSocketMessageType.Text)
							socket.Received(System.Text.Encoding.UTF8.GetString(whole.ToArray()));
						else if (part.MessageType == WebSocketMessageType.Binary)
							socket.Received(whole.ToArray());
						else
						{
							if (connection.State == WebSocketState.CloseReceived)
								await connection.CloseOutputAsync(part.CloseStatus ?? WebSocketCloseStatus.Empty, part.CloseStatusDescription, CancellationToken.None);

							socket.Closed((int)(part.CloseStatus ?? WebSocketCloseStatus.Empty), part.CloseStatusDescription, true);
							return;
						}
					}
				}
				catch (Exception)
				{
					socket.Closed();
				}
			}
#endif
		}
	}
}
#endif
