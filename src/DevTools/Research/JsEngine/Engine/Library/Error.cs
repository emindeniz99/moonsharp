using System.Collections.Generic;

namespace JsEngine
{
	sealed partial class Runtime
	{
		void SetupError()
		{
			foreach (string kind in new[] { "Error", "TypeError", "RangeError", "ReferenceError", "SyntaxError", "EvalError", "URIError" })
			{
				string name = kind;
				JsObject proto = name == "Error" ? NewProto() : new PlainObject(NewRoot(m_ErrorProtos["Error"])) { IsProto = true };
				m_ErrorProtos[name] = proto;
				Constructor(name, 1, proto, (r, at, n, to) =>
				{
					string message = "";
					return (n == 0 || r.Stack[at + 1].IsUndefined || r.ToText(ref r.Stack[at + 1], out message)) && r.Return(to, Value.Of(r.MakeError(r.m_ErrorProtos[name], message)));
				});
				Define(proto, NameName, Flags.Writable | Flags.Configurable, Value.Of(name));
				Define(proto, NameMessage, Flags.Writable | Flags.Configurable, Value.Of(""));
			}

			var aggregate = new PlainObject(NewRoot(m_ErrorProtos["Error"])) { IsProto = true };
			m_ErrorProtos["AggregateError"] = aggregate;
			Constructor("AggregateError", 2, aggregate, (r, at, n, to) =>
			{
				string message = "";
				int list;

				if (n > 1 && !r.Stack[at + 2].IsUndefined && !r.ToText(ref r.Stack[at + 2], out message) || !r.Reserve(1, out list) || !r.Return(list, r.Argument(at, n, 0)) || !r.ToList(list))
					return false;

				JsObject error = r.MakeError(r.m_ErrorProtos["AggregateError"], message);
				var items = (JsArray)r.Stack[list].Object;

				if (!r.Room(JsArray.Bytes + 16L * items.Length))
					return false;

				var copy = new Value[items.Length];
				System.Array.Copy(items.Items, copy, copy.Length);
				r.Define(error, r.NameOf("errors", true), Flags.Writable | Flags.Configurable, Value.Of(r.MakeArray(copy, copy.Length)));
				return r.Return(to, Value.Of(error));
			});
			Define(aggregate, NameName, Flags.Writable | Flags.Configurable, Value.Of("AggregateError"));
			Define(aggregate, NameMessage, Flags.Writable | Flags.Configurable, Value.Of(""));

			Method(m_ErrorProtos["Error"], "toString", 0, (r, at, n, to) =>
			{
				string name, message;
				int end = r.Top();

				if (end + 2 > r.Stack.Length && !r.Grow(end + 2) || !r.Get(ref r.Stack[at], r.NameName, end) || !r.ToText(ref r.Stack[end], out name) || !r.Get(ref r.Stack[at], r.NameMessage, end)
					|| !r.ToText(ref r.Stack[end], out message))
					return false;

				return r.Return(to, Value.Of(message.Length == 0 ? name : name.Length == 0 ? message : name + ": " + message));
			});
		}

		JsObject ErrorProto(string kind) { return m_ErrorProtos[kind]; }

		JsObject MakeError(JsObject proto, string message)
		{
			Charge(PlainObject.Bytes + 100);
			Shape shape;

			if (!m_ErrorShapes.TryGetValue(proto, out shape))
				m_ErrorShapes[proto] = shape = new Shape(proto).With(NameMessage, Flags.Writable | Flags.Configurable);

			var o = new PlainObject(shape, ObjectKind.Error);
			o.Make(1);
			o.Slot(0).SetObject(Tag.String, message);
			return o;
		}

		readonly Dictionary<JsObject, Shape> m_ErrorShapes = new Dictionary<JsObject, Shape>();
	}
}
