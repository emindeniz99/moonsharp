using System.Collections.Generic;

namespace JsEngine
{
	sealed partial class Runtime
	{
		public readonly Name SymbolIterator, SymbolAsyncIterator, SymbolHasInstance, SymbolToPrimitive, SymbolToStringTag, SymbolSpecies, SymbolIsConcatSpreadable, SymbolUnscopables,
			SymbolMatch, SymbolMatchAll, SymbolReplace, SymbolSearch, SymbolSplit, SymbolDispose, SymbolAsyncDispose;
		Dictionary<string, Name> m_SymbolsByKey; // Symbol.for; null until then
		int m_SymbolCount;

		// A symbol is a Name without a text, so it is a key as it is. As a value: Value.Of(Tag.Symbol, name).
		public Name NewSymbol(string description)
		{
			Charge(Name.Bytes);
			return new Name(null, description, unchecked(++m_SymbolCount * (int)2654435769));
		}

		bool SymbolText(Name symbol, int to) { return RoomForText(symbol.Description?.Length ?? 0) && Return(to, Value.Of(symbol.ToString())); }

		void SetupSymbol()
		{
			JsFunction symbol = Constructor("Symbol", 0, SymbolProto, (r, at, n, to) =>
			{
				string description = null;

				if (r.NewTarget != null)
					return r.FailType("Symbol is not a constructor");

				return (n == 0 || r.Stack[at + 1].IsUndefined || (description = r.ToText(ref r.Stack[at + 1])) != null) && r.Return(to, Value.Of(Tag.Symbol, r.NewSymbol(description)));
			});

			foreach (Name known in new[] { SymbolIterator, SymbolAsyncIterator, SymbolHasInstance, SymbolToPrimitive, SymbolToStringTag, SymbolSpecies, SymbolIsConcatSpreadable, SymbolUnscopables,
				SymbolMatch, SymbolMatchAll, SymbolReplace, SymbolSearch, SymbolSplit, SymbolDispose, SymbolAsyncDispose })
				Define(symbol, NameOf(known.Description.Substring("Symbol.".Length), true), Flags.None, Value.Of(Tag.Symbol, known));

			Method(symbol, "for", 1, (r, at, n, to) =>
			{
				string key = "undefined";
				Name found;

				if (n > 0 && (key = r.ToText(ref r.Stack[at + 1])) == null || !r.Work(key.Length >> 3))
					return false;

				r.m_SymbolsByKey = r.m_SymbolsByKey ?? new Dictionary<string, Name>();

				if (!r.m_SymbolsByKey.TryGetValue(key, out found))
					r.m_SymbolsByKey[key] = found = r.NewSymbol(key);

				return r.Return(to, Value.Of(Tag.Symbol, found));
			});
			Method(symbol, "keyFor", 1, (r, at, n, to) =>
			{
				Value v = r.Argument(at, n, 0);

				if (!v.Is(Tag.Symbol))
					return r.FailType(r.TextOf(v) + " is not a symbol");

				var name = (Name)v.Object;
				Name found;
				return r.Return(to, name.Description != null && r.m_SymbolsByKey != null && r.m_SymbolsByKey.TryGetValue(name.Description, out found) && found == name ? Value.Of(name.Description) : Value.Undefined);
			});
			Method(SymbolProto, "toString", 0, (r, at, n, to) => Unbox(r.Stack[at]).Is(Tag.Symbol) ? r.SymbolText((Name)Unbox(r.Stack[at]).Object, to) : r.FailType("Symbol.prototype.toString was called on something else"));
			Method(SymbolProto, "valueOf", 0, (r, at, n, to) => Unbox(r.Stack[at]).Is(Tag.Symbol) ? r.Return(to, Unbox(r.Stack[at])) : r.FailType("Symbol.prototype.valueOf was called on something else"));
			Getter(SymbolProto, "description", (r, at, n, to) =>
			{
				if (!Unbox(r.Stack[at]).Is(Tag.Symbol))
					return r.FailType("Symbol.prototype.description was asked of something else");

				string description = ((Name)Unbox(r.Stack[at]).Object).Description;
				return r.Return(to, description == null ? Value.Undefined : Value.Of(description));
			});
			Define(SymbolProto, SymbolToStringTag, Flags.Configurable, Value.Of("Symbol"));
			Method(SymbolProto, SymbolToPrimitive, "[Symbol.toPrimitive]", 1, (r, at, n, to) => Unbox(r.Stack[at]).Is(Tag.Symbol) ? r.Return(to, Unbox(r.Stack[at])) : r.FailType("Symbol.prototype[Symbol.toPrimitive] was called on something else"),
				Flags.Configurable);
		}
	}
}
