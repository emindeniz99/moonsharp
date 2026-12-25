using System;
using System.IO;
using JsEngine;

// JS_BYTECODE=source, places or code: each script and module is compiled in an engine of its own, saved, and loaded from the bytes. What is loaded is saved once more, and must give the same bytes.
// For the tests: check.sh with it says that a script from a file does what the text does.
static class ThroughBytecode
{
	static readonly string s_Parts = Environment.GetEnvironmentVariable("JS_BYTECODE");

	public static bool IsOn { get { return !string.IsNullOrEmpty(s_Parts); } }

	static JsBytecode Parts { get { return s_Parts == "code" ? JsBytecode.Code : s_Parts == "places" ? JsBytecode.Places : JsBytecode.Source; } }

	static Runtime NewRuntime()
	{
		var r = new Runtime();
		Library.Buffers.Install(r);
		Library.BigInts.Install(r);
		return r;
	}

	// Null: a mistake in the syntax, which the text itself is to say.
	public static byte[] Compile(string text, bool typeScript, string name, bool isModule)
	{
		var engine = new Engine(NewRuntime());

		try
		{
			byte[] first = Save(isModule ? engine.CompileModule(text, name) : engine.Compile(text, name)), second;
			var other = new Engine(NewRuntime());

			if (!isModule)
				second = Save(other.Load(first));
			else
			{
				var m = new Module { Name = name };
				string source, file;
				bool ts;

				if (other.Used.LoadBytecode(first, name, m, out source, out ts, out file) == null && source == null)
					throw other.Used.ErrorFor(other.Used.Error);

				second = source != null ? first : Save(new CompiledScript(other, null, m));
			}

			if (!first.AsSpan().SequenceEqual(second))
			{
				Console.WriteLine("SAVED AGAIN IT IS ANOTHER FILE: " + name + ", " + first.Length + " and " + second.Length + " bytes");
				Environment.Exit(5);
			}

			return first;
		}
		catch (JsException e) when (e.ErrorText.StartsWith("SyntaxError") || e.ErrorText.EndsWith("not there yet"))
		{
			return null;
		}
	}

	static byte[] Save(CompiledScript script)
	{
		var stream = new MemoryStream();
		script.Save(stream, Parts);
		return stream.ToArray();
	}

	public static Value Evaluate(Runtime runtime, string text, bool typeScript = false, string file = "<anonymous>")
	{
		byte[] bytes = IsOn ? Compile(text, typeScript, file, false) : null;

		if (bytes == null)
			return runtime.Evaluate(text, typeScript, file);

		string source, name;
		JsFunction f = runtime.LoadBytecode(bytes, null, null, out source, out typeScript, out name);

		if (source != null)
			return runtime.Evaluate(source, typeScript, name);

		if (f == null)
			throw runtime.ErrorFor(runtime.Error);

		return runtime.CallFunction(f, Value.Of(runtime.Global));
	}

	// What a loader gives for a module.
	public static ModuleSource Module(ModuleSource source)
	{
		byte[] bytes = IsOn && source != null && !source.Name.EndsWith(".json") && !source.Name.EndsWith(".txt") ? Compile(source.Text, source.IsTypeScript, source.Name, true) : null;
		return bytes == null ? source : new ModuleSource { Name = source.Name, Bytes = bytes };
	}
}
