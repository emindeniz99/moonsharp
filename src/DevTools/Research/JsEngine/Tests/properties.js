// The properties of String, RegExp and Error with their flags, names and lengths, and which of the functions are constructors: against Node.
(function () {
  const out = [], roots = { String, RegExp, Error, TypeError, AggregateError };
  function isConstructor(f) { try { Reflect.construct(Object, [], f); return true; } catch (e) { return false; } }
  function about(v) { return typeof v === "function" ? "function " + v.name + " " + v.length + (isConstructor(v) ? " constructor" : "") + ("prototype" in v ? " prototype" : "") : typeof v === "object" ? "object" : typeof v + " " + String(v); }
  function list(path, o) {
    for (const key of Reflect.ownKeys(o)) {
      const d = Object.getOwnPropertyDescriptor(o, key), name = path + "." + String(key);
      if (/\$|input|last|leftC|rightC|multiline\b.*RegExp\.|stack|stackTraceLimit|captureStackTrace|isError|prepareStackTrace|RegExp.escape|String.prototype.length/.test(name)) continue; // old statics of RegExp, and what V8 has as it likes
      out.push(name + ": " + (d.get || d.set ? "get " + (d.get ? about(d.get) : "") + " set " + (d.set ? about(d.set) : "") : about(d.value)) + " " + (d.writable ? "w" : "") + (d.enumerable ? "e" : "") + (d.configurable ? "c" : ""));
    }
  }
  for (const name in roots) { list(name, roots[name]); list(name + ".prototype", roots[name].prototype); out.push(name + " extends " + (Object.getPrototypeOf(roots[name]).name || "Function") + " " + about(Object.getOwnPropertyDescriptor(globalThis, name).value) + Object.getOwnPropertyDescriptor(globalThis, name).enumerable); }
  for (const e of [new Error("m", { cause: 1 }), new AggregateError([1], "m")]) for (const key of ["message", "cause", "errors", "name"]) out.push(key + " " + JSON.stringify(Object.getOwnPropertyDescriptor(e, key)));
  for (const f of [() => Error("a") instanceof Error, () => TypeError.call({}, "a").message, () => String(Error.prototype.toString.call({ name: "N", message: "" })), () => Error.prototype.toString.call(5), () => Error.prototype.toString.call({}), () => new Error(undefined).hasOwnProperty("message"), () => new Error("a", { get cause() { throw 5; } }), () => "cause" in new Error("a", {}), () => new Error("a", { cause: undefined }).hasOwnProperty("cause"), () => Object.prototype.toString.call(new Error()), () => new Error({ toString() { return "t"; } }).message, () => new Error(Symbol())]) { try { out.push(String(f())); } catch (e) { out.push("threw " + String(e)); } }
  return out.sort().join("\n");
})()
