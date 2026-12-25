// The two kinds of elements never mix: the standard asks this of what a species gives, and before it asks whether set() has the room. This version of Node does not.
for (const A of [BigInt64Array, BigUint64Array]) {
  t("too far", () => new A(1).set(new Uint8Array(0), 5)); t("too far, the other way", () => new Uint8Array(1).set(new A(0), 5));
  for (const k of ["map", "filter", "slice", "subarray"]) t("species " + k, () => { class X extends A { static get [Symbol.species]() { return Float64Array; } } return new X(2)[k](x => x); });
  t("species of numbers", () => { class X extends Float64Array { static get [Symbol.species]() { return A; } } return new X(1).map(x => 1n); });
}
