namespace JsEngine
{
	// Functions of the library that wait and call scripts at every step, written as scripts themselves: the text is compiled when somebody calls one the first
	// time. They get everything that they need from here, so that a script cannot change it under them, and look like functions of C# from outside.
	sealed partial class Runtime
	{
		JsFunction Scripted(JsObject o, string name, int length, string source)
		{
			JsFunction made = null;

			return Method(o, name, length, (r, at, n, to) =>
			{
				int c;

				if (made == null)
				{
					JsFunction outer = Compiler.CompileScript(r, "(function (asyncIterator, iterator, apply, define, isConstructor, fail, toObject, lengthOf, newArray) { 'use strict'; return " + source + "; })", false, true, name);

					if (!r.Reserve(11, out c) || !r.Call(outer, c, 0, c))
						return false;

					outer = (JsFunction)r.Stack[c].Object;
					r.Stack[c + 1].SetObject(Tag.Symbol, r.SymbolAsyncIterator);
					r.Stack[c + 2].SetObject(Tag.Symbol, r.SymbolIterator);

					for (int k = 0; k < s_Tools.Length; k++)
						r.Stack[c + 3 + k] = Value.Of(new JsFunction { Name = "", Native = s_Tools[k] });

					if (!r.Call(outer, c, 2 + s_Tools.Length, c))
						return false;

					made = (JsFunction)r.Stack[c].Object;
				}

				// this is the first argument.
				if (!r.Reserve(n + 2, out c))
					return false;

				for (int k = 0; k <= n; k++)
					r.Stack[c + 1 + k].Set(ref r.Stack[at + k]);

				return r.Call(made, c, n + 1, to);
			});
		}

		static readonly Native[] s_Tools =
		{
			// apply(f, this, ..), which no changed Function.prototype sees
			(r, at, n, to) => r.Stack[at + 1].IsFunction ? r.Call((JsFunction)r.Stack[at + 1].Object, at + 2, n - 2, to) : r.FailType(r.TextOf(r.Stack[at + 1]) + " is not a function"),
			// define(o, k, v): CreateDataPropertyOrThrow
			(r, at, n, to) =>
			{
				int place;
				Name name;
				bool done;
				var d = new Descriptor { Value = r.Stack[at + 3], Flags = Flags.All, Has = Parts.Value | Parts.Writable | Parts.Enumerable | Parts.Configurable };
				return r.KeyOf(ref r.Stack[at + 2], true, out place, out name) && r.DefineOwn((JsObject)r.Stack[at + 1].Object, place, name, ref d, true, out done) && r.Return(to, Value.Undefined);
			},
			(r, at, n, to) => r.Return(to, Value.Of(r.Stack[at + 1].IsFunction && ((JsFunction)r.Stack[at + 1].Object).IsConstructor)),
			(r, at, n, to) => r.FailType(r.TextOf(r.Stack[at + 1])),
			(r, at, n, to) => { JsObject o; return r.ToObject(r.Stack[at + 1], out o) && r.Return(to, Value.Of(o)); },
			(r, at, n, to) => { double length; return r.LengthOf(at + 1, out length) && r.Return(to, Value.Of(length)); },
			(r, at, n, to) => { JsArray o; return r.Holes(r.Stack[at + 1].Number, out o) && r.Return(to, Value.Of(o)); },
		};

		const string FromAsync = @"async function (C, items, map, self) {
	if (map !== undefined && typeof map !== 'function') fail(typeof map + ' is not a function');
	let open = items[asyncIterator], from;
	if (open !== undefined && open !== null) {
		if (typeof open !== 'function') fail('the asyncIterator is not a function');
		from = { __proto__: null, [asyncIterator]() { return apply(open, items); } };
	} else {
		open = items[iterator];
		if (open !== undefined && open !== null) {
			if (typeof open !== 'function') fail('the iterator is not a function');
			from = { __proto__: null, [iterator]() { return apply(open, items); } };
		}
	}
	let k = 0;
	if (from) {
		const made = isConstructor(C) ? new C() : [];
		for await (let v of from) { if (map) v = await apply(map, self, v, k); define(made, k++, v); }
		made.length = k;
		return made;
	}
	items = toObject(items);
	const n = lengthOf(items), made = isConstructor(C) ? new C(n) : newArray(n);
	for (; k < n; k++) { let v = await items[k]; if (map) v = await apply(map, self, v, k); define(made, k, v); }
	made.length = n;
	return made;
}";
	}
}
