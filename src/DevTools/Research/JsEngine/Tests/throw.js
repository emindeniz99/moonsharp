// What an error costs: for `app games`, beside throw.lua with the same loops in Lua. One step is one error that is thrown and caught, or one try without.
(function () {
  const cases = {};
  function add(name, steps, f) { f.steps = steps; cases[name] = f; }
  function same(a) { return a; }
  function fails(a) { throw new Error("x"); }
  function gives(a) { throw a; }
  function wrong(a) { return a.b.c; }
  function deep(n, f) { return n === 0 ? f(1) : deep(n - 1, f) + 1; }
  add("no_error", 100000, function (n) { let s = 0; for (let i = 0; i < n; i++) { try { s = same(i); } catch (e) { s = -1; } } return s; });
  add("error", 10000, function (n) { let c = 0; for (let i = 0; i < n; i++) { try { fails(i); } catch (e) { c++; } } return c; });
  add("value", 10000, function (n) { let c = 0; for (let i = 0; i < n; i++) { try { gives(i); } catch (e) { c++; } } return c; });
  add("mistake", 10000, function (n) { let c = 0; for (let i = 0; i < n; i++) { try { wrong(5); } catch (e) { c++; } } return c; });
  add("error_deep", 3000, function (n) { let c = 0; for (let i = 0; i < n; i++) { try { deep(20, fails); } catch (e) { c++; } } return c; });
  add("value_deep", 3000, function (n) { let c = 0; for (let i = 0; i < n; i++) { try { deep(20, gives); } catch (e) { c++; } } return c; });
  add("no_error_deep", 3000, function (n) { let c = 0; for (let i = 0; i < n; i++) { try { deep(20, same); c++; } catch (e) { } } return c; });
  add("message", 10000, function (n) { let c = 0; for (let i = 0; i < n; i++) { try { fails(i); } catch (e) { c += e.message.length; } } return c; });
  add("stack", 1000, function (n) { let c = 0; for (let i = 0; i < n; i++) { try { fails(i); } catch (e) { c += e.stack.length > 10 ? 1 : 0; } } return c; });
  return cases;
})()
