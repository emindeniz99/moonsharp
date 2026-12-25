using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JsEngine;

// The network of the tests: files of the checkout, and a server of WebSockets that says what the one of the Web Platform Tests says (websockets/handlers/echo_wsh.py).
static class Network
{
	const string Host = "http://web-platform.test/";

	public static void Send(JsRequest request) { request.Fail("there is no network"); }

	public static void File(JsRequest request, Func<string, string> find)
	{
		string path = request.Url.StartsWith(Host) ? find("/" + request.Url.Substring(Host.Length).Split('?')[0]) : "";

		if (path.Length == 0)
			request.Fail("there is no network");
		else if (path.EndsWith("/inspect-headers.py"))
			request.Answer(200, "OK", Uri.UnescapeDataString(request.Url.Split('?')[1]).Split('&')[0].Substring("headers=".Length).Split('|')
				.Where(name => Array.IndexOf(request.Headers, name) >= 0).SelectMany(name => new[] { "x-request-" + name, request.Headers[Array.IndexOf(request.Headers, name) + 1] }).ToArray());
		else if (System.IO.File.Exists(path))
			request.Answer(200, "OK", new[] { "content-type", path.EndsWith(".json") ? "application/json" : "text/plain" }, System.IO.File.ReadAllBytes(path));
		else
			request.Answer(404, "Not Found");
	}

	public static void Connect(JsSocket socket)
	{
		var url = new Uri(socket.Url);

		if (url.Host != "web-platform.test" || Array.IndexOf(new[] { "/echo", "/basic_auth", "/handshake_no_extensions" }, url.AbsolutePath) < 0)
		{
			socket.Closed();
			return;
		}

		socket.SendText = text =>
		{
			if (text == "Goodbye")
				socket.Closed(1005, "", true);
			else
				socket.Received(text);
		};
		socket.SendBytes = socket.Received;
		socket.Close = (code, reason) => socket.Closed(code, reason, true);
		socket.Opened(socket.Protocols.FirstOrDefault(name => name == "echo") ?? "");
	}
}
