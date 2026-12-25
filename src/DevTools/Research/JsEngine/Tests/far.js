// Places far behind the others in an object, which are in a dictionary: the flags of an enum, and an object that fills up around them.
const flags = {}; for (let i = 0; i < 30; i++) flags[1 << i] = i;
const o = {}; o[1500] = 'x'; o[3000] = 'y'; for (let i = 0; i < 2999; i++) if (i !== 1500) o[i] = i; o[3000] = 'z'; o[1500] += '!'; delete o[7]; const k = Object.keys(o);
[Object.keys(flags).length, flags[1 << 26], k.length, k[1499], k[1500], k[2998], new Set(k).size, o[1500], o[3000], o[2999], 1500 in o, JSON.stringify(o).length].join("\n")
