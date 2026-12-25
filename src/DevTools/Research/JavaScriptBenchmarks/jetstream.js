// The end of each program of JetStream, as its driver runs it, but that the programs say how often.
(async (rounds, options, waits, reset) => {
	const benchmark = new Benchmark(options), times = []; let bytes = 0;
	if (waits) await benchmark.init?.();
	for (let k = 0; k < rounds; k++) {
		if (k === Math.min(1, rounds - 1)) bytes = allocated();
		if (waits) await benchmark.prepareForNextIteration?.(); else benchmark.prepareForNextIteration?.();
		if (reset) Math.random.__resetSeed();
		const start = clock();
		if (waits) await benchmark.runIteration(k); else benchmark.runIteration(k);
		times.push(clock() - start);
	}
	bytes = (allocated() - bytes) / Math.max(1, rounds - 1);
	benchmark.validate?.(rounds);
	print('TIMES ' + times.join(' ')); print('GARBAGE ' + bytes);
})(ROUNDS, ARGUMENTS, WAITS, RESET).catch(e => print('FAILED ' + e + '\n' + (e && e.stack)));
