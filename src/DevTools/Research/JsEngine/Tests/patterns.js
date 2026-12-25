var { va, vb: [vc] } = { va: 1, vb: [2] }; var [vd, { ve }] = [3, { ve: 4 }]; for (var { vf } of [{ vf: 5 }]) ; [va, vc, vd, ve, vf, globalThis.va].join();
