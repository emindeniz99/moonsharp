// A compiler with a parser from tables, in classes and closures of an older kind: what it makes of texts, its tokens and nodes.
const whole = (name, f) => { let s; try { s = f(); } catch (e) { s = "! " + e.name + ": " + e.message; } if (typeof s !== "string") s = show(s); for (let k = 0; k * 1500 < s.length || k === 0; k++) log(name + " " + k, () => s.slice(k * 1500, k * 1500 + 1500)); };
const texts = {
	basics: "square = (x) -> x * x\nlist = [1..5]\nmath =\n  root: Math.sqrt\n  cube: (x) -> x * square x\nrace = (winner, runners...) -> print winner, runners\nalert 'x' if elvis?\ncubes = (math.cube num for num in list when num % 2)\n",
	classes: "class Animal\n  constructor: (@name) ->\n  move: (meters) => \"#{@name} moved #{meters}m.\"\n  @make: -> new @ 'x'\nclass Snake extends Animal\n  move: ->\n    super 5\n",
	loops: "eat = (food) -> food\neat food for food in ['a', 'b'] when food isnt 'c'\nyears = for child, age of {max: 10, ida: 9} then \"#{child} is #{age}\"\nnum = 6\nlyrics = while num -= 1\n  \"#{num}\"\nn for n in [10..1] by -2\n",
	patterns: "[a, b..., c] = 'x y z'.split ' '\n{x, y: {z = 3, w...}} = o\n[p, q] = [q, p]\nf = ({a = 1, b} = {}, [c, d]) -> a ? b\n",
	switches: "r = switch\n  when s < 60 then 'F'\n  when s < 70, s is 5 then 'D'\n  else 'A'\ntry\n  g()\ncatch e\n  h e\nfinally\n  done()\n",
	texts: "t = '''\n  <b>\n    x\n  </b>\n'''\nr = /// ^(\\d+) # comment\n  \\s* ///gi\nu = \"a#{\"b#{c}\"}d\"\ns = \"\"\"x\n y\"\"\"\n",
	late: "f = -> await g()\nh = -> yield from [1, 2]\nfor await x from it() then console.log x\nk = (a) -> a?.b?[c]?(d) ? e\nm = a <= b < c\ni = `raw`\n",
	jsx: "el = <A b={c} {...d}>text {e} <F/></A>\n",
};
for (const k in texts) { log(k, () => lib.compile(texts[k], { sourceMap: true })); whole(k + " bare", () => lib.compile(texts[k], { bare: true, header: true })); whole(k + " tokens", () => lib.tokens(texts[k]).map(t => t[0] + ":" + t[1]).join()); }
whole("many", () => { let all = ""; for (let k = 0; k < 40; k++) all += Object.keys(texts).slice(0, 5).map(n => texts[n].replace(/square|cube/g, "$&" + k)).join("\n"); return lib.compile(all, { bare: true }); });
whole("nodes", () => lib.nodes(texts.classes).toString());
whole("tree", () => JSON.stringify(lib.compile(texts.basics, { ast: true })));
for (const [k, t] of Object.entries({ quote: "a = 'x", indent: "f = ->\n\tx\n  y", bracket: "f (1", word: "class = 1", twice: "f = (a, a) ->" })) log("a mistake: " + k, () => { try { return lib.compile(t); } catch (e) { return [e.name, e.message, e.location, String(e)]; } });
log("runs", () => lib.eval ? "node only" : (0, eval)(lib.compile(texts.basics.replace("alert 'x' if elvis?", "") + "\nresult = cubes", { bare: true }).replace("result = cubes", "cubes")));
