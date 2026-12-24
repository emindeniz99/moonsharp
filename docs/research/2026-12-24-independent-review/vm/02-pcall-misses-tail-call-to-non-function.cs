// Shows: pcall and xpcall do not catch "attempt to call a <type> value" when the function they call is a
// C# callback that returns a tail call request (DynValue.NewTailCallReq, ScriptExecutionContext.
// GetMetamethodTailCall) for a value that cannot be called. The error passes this pcall: an outer pcall gets
// it, a coroutine dies of it, and without either it reaches the host as a ScriptRuntimeException.
// The same callback called from a Lua function inside pcall is caught, so is a callable target.
//
// Build: a net8.0 console project that references MoonSharp.Interpreter.dll.
//
// Expected (what pcall means; Lua 5.2 has no tail call requests, a C function that calls a nil value fails
// inside pcall):
//   1: (false, attempt to call a nil value)
//   2: (false, H:attempt to call a string value)
//   3: (true, false, attempt to call a nil value)
//   4: (false, ...attempt to call a nil value)        <- caught: called from a Lua function
//   5: (false, attempt to call a number value)
// Actual (this fork):
//   1: ESCAPED ScriptRuntimeException: attempt to call a nil value
//   2: ESCAPED ScriptRuntimeException: attempt to call a string value
//   3: (false, chunk_3:(1,0-25): attempt to call a nil value)     <- the outer pcall caught it
//   4: (false, chunk_4:(1,24-42): attempt to call a nil value)
//   5: ESCAPED ScriptRuntimeException: attempt to call a number value

using System;
using System.Text;
using MoonSharp.Interpreter;

static class Program
{
	static string Show(DynValue v)
	{
		if (v.Type != DataType.Tuple) return v.ToPrintString();
		var sb = new StringBuilder("(");
		for (int i = 0; i < v.Tuple.Length; i++) sb.Append(i > 0 ? ", " : "").Append(v.Tuple[i].ToPrintString());
		return sb.Append(")").ToString();
	}

	static void Main()
	{
		var script = new Script();

		// "Call the handler the script gave me", written as a tail call.
		script.Globals["tailto"] = DynValue.NewCallback((ctx, args) => DynValue.NewTailCallReq(args[0]));

		// A metamethod of the host's own, called as a tail call.
		script.Globals["describe"] = DynValue.NewCallback((ctx, args) =>
			ctx.GetMetamethodTailCall(args[0], "__describe", args[0]) ?? DynValue.NewString("plain"));

		string[] chunks =
		{
			"return pcall(tailto, nil)",
			"return xpcall(tailto, function(m) return 'H:' .. tostring(m) end, 'str')",
			"return pcall(pcall, tailto, nil)",
			"return pcall(function() return tailto(nil) end)",
			"return pcall(describe, setmetatable({}, { __describe = 5 }))",
		};

		for (int i = 0; i < chunks.Length; i++)
		{
			try
			{
				Console.WriteLine((i + 1) + ": " + Show(script.DoString(chunks[i])));
			}
			catch (ScriptRuntimeException e)
			{
				Console.WriteLine((i + 1) + ": ESCAPED ScriptRuntimeException: " + e.Message);
			}
		}
	}
}
