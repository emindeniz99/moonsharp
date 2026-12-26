// The end of each program of Octane: one round is each benchmark of its suite once.
(rounds => {
	const all = BenchmarkSuite.suites[0].benchmarks, times = []; BenchmarkSuite.ResetRNG();
	for (const b of all) b.Setup();
	let bytes = 0; for (let k = 0; k < rounds; k++) { if (k === Math.min(1, rounds - 1)) bytes = allocated(); const start = clock(); for (const b of all) b.run(); times.push(clock() - start); }
	bytes = (allocated() - bytes) / Math.max(1, rounds - 1); for (const b of all) b.TearDown();
	print('TIMES ' + times.join(' ')); print('GARBAGE ' + bytes);
})(ROUNDS);
