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
					string message = null;

					if (!r.ReadPrototype(r.m_ErrorProtos[name]))
						return false;

					if (n > 0 && !r.Stack[at + 1].IsUndefined && (message = r.ToText(ref r.Stack[at + 1])) == null)
						return false;

					// Of a class that extends this one the constructor is no part of the way to the error either.
					JsObject error = r.MakeError(proto, message, r.NewTarget != null && r.NewTarget.Native == null ? r.NewTarget : null);
					return r.AddCause(error, r.Argument(at, n, 1)) && r.Return(to, error);
				});
				Define(proto, NameName, Flags.Writable | Flags.Configurable, Value.Of(name));
				Define(proto, NameMessage, Flags.Writable | Flags.Configurable, Value.Of(""));
			}

			var aggregate = new PlainObject(NewRoot(m_ErrorProtos["Error"])) { IsProto = true };
			m_ErrorProtos["AggregateError"] = aggregate;
			Constructor("AggregateError", 2, aggregate, (r, at, n, to) =>
			{
				string message = null;
				int list;

				if (!r.ReadPrototype(r.m_ErrorProtos["AggregateError"]))
					return false;

				if (n > 1 && !r.Stack[at + 2].IsUndefined && (message = r.ToText(ref r.Stack[at + 2])) == null || !r.Reserve(1, out list) || !r.Return(list, r.Argument(at, n, 0)) || !r.ToList(list))
					return false;

				JsObject error = r.MakeError(r.m_ErrorProtos["AggregateError"], message);
				var items = (JsArray)r.Stack[list].Object;

				if (!r.Room(JsArray.Bytes + 16L * items.Length))
					return false;

				var copy = new Value[items.Length];

				for (int k = 0; k < copy.Length; k++)
					copy[k] = r.Item(items, k);

				if (!r.AddCause(error, r.Argument(at, n, 2)))
					return false;

				r.Define(error, r.NameOf("errors", true), Flags.Writable | Flags.Configurable, Value.Of(r.MakeArray(copy, copy.Length)));
				return r.Return(to, error);
			});
			Define(aggregate, NameName, Flags.Writable | Flags.Configurable, Value.Of("AggregateError"));
			Define(aggregate, NameMessage, Flags.Writable | Flags.Configurable, Value.Of(""));

			Method(m_ErrorProtos["Error"], "toString", 0, (r, at, n, to) =>
			{
				string name = "Error", message = "";
				int end = r.Top();

				if (!r.Stack[at].HasProperties)
					return r.FailType("Method Error.prototype.toString called on incompatible receiver " + r.TextOf(r.Stack[at]));

				if (end + 2 > r.Stack.Length && !r.Grow(end + 2) || !r.Get(ref r.Stack[at], r.NameName, end) || !r.Stack[end].IsUndefined && (name = r.ToText(ref r.Stack[end])) == null || !r.Get(ref r.Stack[at], r.NameMessage, end)
					|| !r.Stack[end].IsUndefined && (message = r.ToText(ref r.Stack[end])) == null)
					return false;

				return message.Length == 0 || name.Length == 0 ? r.Return(to, name.Length == 0 ? message : name)
					: r.RoomForText((long)name.Length + message.Length + 2) && r.Return(to, name + ": " + message);
			});
		}

		JsObject ErrorProto(string kind) { return m_ErrorProtos[kind]; }

		// new Error(.., { cause })
		bool AddCause(JsObject error, Value options)
		{
			int c;

			if (!options.HasProperties)
				return true;

			Name cause = NameOf("cause", true);

			bool has;

			if (!HasKey(ObjectOf(ref options), -1, cause, out has))
				return false;

			if (!has)
				return true;

			if (!Reserve(1, out c) || !Get(ref options, cause, c))
				return false;

			Define(error, cause, Flags.Writable | Flags.Configurable, Stack[c]);
			return true;
		}

		// message null: it has none.
		JsObject MakeError(JsObject proto, string message, JsFunction until = null)
		{
			Charge(PlainObject.Bytes + 100);
			Shape shape;

			m_ErrorShapes = m_ErrorShapes ?? new Dictionary<JsObject, Shape>();

			if (!m_ErrorShapes.TryGetValue(proto, out shape))
				m_ErrorShapes[proto] = shape = NewRoot(proto).With(NameMessage, Flags.Writable | Flags.Configurable);

			var o = new PlainObject(message != null ? shape : shape.Root, ObjectKind.Error)
			{
				Data = new Trace { Frames = Frames(TraceLimit(), until) },
			};

			if (message != null)
			{
				o.Make(1);
				o.Slot(0).SetObject(Tag.String, message);
			}

			return o;
		}

		Dictionary<JsObject, Shape> m_ErrorShapes;
	}
}
