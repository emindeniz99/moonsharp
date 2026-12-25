using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

// What network.js talks to, on 127.0.0.1.
static class Server
{
	public static string Start()
	{
		var random = new Random();

		for (; ; )
		{
			string address = "http://127.0.0.1:" + random.Next(20000, 60000) + "/";
			var listener = new HttpListener();
			listener.Prefixes.Add(address);

			try { listener.Start(); }
			catch (HttpListenerException) { continue; } // somebody has this port

			Task.Run(async () =>
			{
				while (true)
				{
					HttpListenerContext c = await listener.GetContextAsync();
					_ = Task.Run(() => c.Request.IsWebSocketRequest ? Echo(c) : Answer(c));
				}
			});
			return address;
		}
	}

	static async Task Answer(HttpListenerContext c)
	{
		string path = c.Request.Url.AbsolutePath, text = "";
		byte[] body;

		using (var all = new MemoryStream())
		{
			await c.Request.InputStream.CopyToAsync(all);
			body = all.ToArray();
		}

		if (path == "/slow")
			await Task.Delay(3000);
		else if (path == "/redirect")
			c.Response.Redirect("/hello");
		else if (path == "/hello")
			text = "hello çok güzel";
		else if (path == "/bytes" || path == "/echo")
		{
			if (path == "/echo")
				c.Response.ContentType = c.Request.ContentType;

			c.Response.OutputStream.Write(body, 0, body.Length);
			c.Response.Close();
			return;
		}
		else if (path == "/request")
			text = c.Request.HttpMethod + " " + c.Request.Headers["x-mine"] + " " + c.Request.ContentType + " " + Encoding.UTF8.GetString(body);
		else if (path == "/json")
		{
			c.Response.ContentType = "application/json";
			text = "{\"a\": [1, 2, {\"b\": null}]}";
		}
		else
			c.Response.StatusCode = 404;

		try
		{
			byte[] bytes = Encoding.UTF8.GetBytes(text);
			c.Response.OutputStream.Write(bytes, 0, bytes.Length);
			c.Response.Close();
		}
		catch (Exception) { } // who asked has gone
	}

	// Says what it hears, and closes when it hears bye.
	static async Task Echo(HttpListenerContext c)
	{
		string[] protocols = (c.Request.Headers["Sec-WebSocket-Protocol"] ?? "").Split(',').Select(p => p.Trim()).ToArray();
		WebSocket socket = (await c.AcceptWebSocketAsync(protocols.Contains("chat") ? "chat" : null)).WebSocket;
		var buffer = new byte[200000];

		while (true)
		{
			int count = 0;
			WebSocketReceiveResult part;

			do
			{
				part = await socket.ReceiveAsync(new ArraySegment<byte>(buffer, count, buffer.Length - count), CancellationToken.None);
				count += part.Count;
			}
			while (!part.EndOfMessage);

			if (part.MessageType == WebSocketMessageType.Close)
			{
				await socket.CloseOutputAsync(part.CloseStatus ?? WebSocketCloseStatus.Empty, part.CloseStatusDescription, CancellationToken.None);
				return;
			}

			if (part.MessageType == WebSocketMessageType.Text && Encoding.UTF8.GetString(buffer, 0, count) == "bye")
			{
				await socket.CloseOutputAsync((WebSocketCloseStatus)4001, "you said bye", CancellationToken.None);
				return;
			}

			await socket.SendAsync(new ArraySegment<byte>(buffer, 0, count), part.MessageType, true, CancellationToken.None);
		}
	}
}
