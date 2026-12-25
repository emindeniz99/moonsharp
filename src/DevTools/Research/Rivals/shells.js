// Put after games.js by shells.sh: times each game with the shell's own clock. 15 samples of at least 40 ms; prints name, best and median
// in ns per step, and what the game returns for a twentieth of its steps.
var out = typeof print === "function" ? print : console.log;
var now = typeof performance === "object" && performance.now ? function () { return performance.now(); } : function () { return Date.now(); };
if (!Number.isNaN) Number.isNaN = function (x) { return x !== x; }; // MuJS
(function () {
  for (var name in GAMES) {
    var f = GAMES[name], n = Math.max(1, Math.round(f.steps * 0.3)), times = [], calls = 1, t, i, k;
    for (;;) { t = now(); for (k = 0; k < calls; k++) f(n); t = now() - t; if (t >= 40) break; calls = t > 4 ? Math.ceil(calls * 48 / t) : calls * 8; }
    for (i = 0; i < 15; i++) { t = now(); for (k = 0; k < calls; k++) f(n); times.push((now() - t) * 1e6 / calls / n); }
    times.sort(function (a, b) { return a - b; });
    out(name + "\t" + times[0].toFixed(1) + "\t" + times[7].toFixed(1) + "\t" + f(Math.max(1, Math.round(f.steps / 20))));
  }
})();
