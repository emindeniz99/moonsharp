using System;
using System.Linq;
using Foreign;
using Game;
using JsEngine;
using JsEngine.Generated;

static class InteropTests
{
	static int s_Bad, s_All;

	static Engine Make(int timeLimit = 0)
	{
		var engine = new Engine(new EngineOptions { TimeLimitMs = timeLimit });
		JsExports.AddTo(engine);
		return engine;
	}

	static void Equal(string what, object got, object wanted)
	{
		s_All++;

		if (!Equals(got, wanted))
		{
			s_Bad++;
			Console.WriteLine("FAILED " + what + "\n  got    " + got + "\n  wanted " + wanted);
		}
	}

	static Engine s_Engine;

	static void Js(string code, string wanted)
	{
		string got;

		try { got = s_Engine.Run(code).ToString(); }
		catch (JsException e) { got = "uncaught " + e.Message; }

		Equal(code, got, wanted);
	}

	// What a script catches.
	static void Error(string code, string wanted)
	{
		Js("(() => { try { " + code + "; return 'no error'; } catch (e) { return e.constructor.name + ': ' + e.message + (e.stack && e.stack.includes('.cs') ? ' WITH C# TRACE' : ''); } })()", wanted);
	}

	static string Thrown(Action a)
	{
		try { a(); return "nothing"; }
		catch (JsException e) { return e.Message; }
		catch (Exception e) { return e.GetType().Name + ": " + e.Message; }
	}

	// What inside gives on another thread while the engine runs outside's.
	static string OnThread(Func<int> before, Func<int> inside)
	{
		string got = null;
		before();
		s_Engine.Global.Set("elsewhere", s_Engine.NewFunction("elsewhere", a =>
		{
			var thread = new System.Threading.Thread(() => got = Thrown(() => inside()));
			thread.Start();
			thread.Join();
			return default;
		}));
		s_Engine.Run("function through(a, b) { elsewhere(); return a }");
		s_Engine.Run("through").To<Adder>()(1, 2);
		return got;
	}

	static JsException Catch(Action a)
	{
		try { a(); return null; }
		catch (JsException e) { return e; }
	}

	static void Allocates(string what, Action once, long most)
	{
#if !ENABLE_IL2CPP // it has no such counter
		for (int k = 0; k < 200; k++) once();

		long before = GC.GetAllocatedBytesForCurrentThread();
		for (int k = 0; k < 1000; k++) once();
		long each = (GC.GetAllocatedBytesForCurrentThread() - before) / 1000;
		Console.WriteLine("  bytes for one: " + what + " " + each);
		Equal(what + " allocates at most " + most, each <= most, true);
#endif
	}

	[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
	static WeakReference See(OfEnemy f)
	{
		var enemy = new Enemy();
		f(enemy);
		return new WeakReference(enemy);
	}

	// Events: how a function is let go, and what an engine that is gone leaves behind.
	static void Events()
	{
		var told = new System.Collections.Generic.List<string>();
		var engine = new Engine(new EngineOptions { UnhandledError = e => told.Add(e.Message) });
		JsExports.AddTo(engine);
		var enemy = new Enemy();
		engine.Global.Set("e", engine.Export(enemy));
		Func<string, string> run = code => engine.Run(code).ToString();
		run("let seen = ''; const f = n => { seen += n; }; const off = e.onDied(f), off2 = e.onDied(f);");
		enemy.Hp = 0; enemy.Hit(1);
		Equal("twice the same", run("seen"), "11");
		run("off(); off();"); enemy.Hit(2);
		Equal("off takes one away, once", run("seen"), "112");
		run("off2();"); enemy.Hit(3);
		Equal("off", run("seen"), "112");
		int after = 0;
		run("e.onDied(n => { throw new Error('in a listener ' + n); });");
		enemy.Died += n => after = n;
		enemy.Hit(4);
		Equal("an error in a listener", after + string.Join("", told), "4Error: in a listener 4 (script.js:1:23)");
		Equal("no function", Thrown(() => engine.Run("e.onDied(null)")).Split(" (")[0], "TypeError: Enemy.onDied wants a function as argument 1, not null");
		var held = new WeakReference[20];
		for (int k = 0; k < held.Length; k++) held[k] = Hold(engine, enemy);
		Collect();
		Equal("a listener keeps what it uses", Alive(held), 20);
		engine.Dispose();
		enemy.Hit(5);
		Equal("an event after Dispose", after + "" + told.Count, "51");
		Collect();
		engine = null; run = null;
		Collect();
		Equal("the event keeps nothing of the engine", Alive(held) <= MayStay, true);
		GC.KeepAlive(enemy);

		// many functions that are gone are not remembered
		var many = new Engine();
		JsExports.AddTo(many);
		many.Global.Set("e", many.Export(new Enemy()));
		many.Run("for (let i = 0; i < 5000; i++) e.onDied(() => i)();");
	}

	[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
	static WeakReference Hold(Engine engine, Enemy source)
	{
		var other = new Bag();
		engine.Run("(function (bag) { e.onDied(() => { bag; }); })").To<TakesBag>()(other);
		return new WeakReference(other);
	}

	// The collector of IL2CPP takes an old value on the stack for a reference: one or two objects can stay without a reason. A leak would keep all.
#if ENABLE_IL2CPP
	internal const int MayStay = 3;
#else
	internal const int MayStay = 0;
#endif

	internal static int Alive(WeakReference[] all)
	{
		int n = 0;
		foreach (WeakReference one in all) n += one.IsAlive ? 1 : 0;
		return n;
	}

	internal static void Collect() { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }

	// A script's class for an object that C# has made, and its methods as delegates.
	static void Attached()
	{
		Engine engine = Make();
		engine.Run("let made = 0; class Orc extends Enemy { rage = 2; constructor() { super(); made++; this.name += '!'; } hurt(n) { this.hp -= n * this.rage; return this.hp; } nothing() { return this === last; } } let last;"
			+ "class Plain {} class Wrong extends Bag {} class Lazy extends Enemy { constructor() { super(); return {}; } }");
		int before = Enemy.Made;
		var enemy = new Enemy("orc");
		JsValue orc = engine.Attach(enemy, engine.Run("Orc"));
		Equal("attached", ReferenceEquals(orc.To<Enemy>(), enemy) + enemy.Name + (Enemy.Made - before) + engine.Run("made") + engine.Export(enemy).Equals(orc), "Trueorc!11True");
		var hurt = orc.To<Func<int, int>>("hurt");
		Equal("a method with its this", hurt(5) + "," + hurt(1) + "," + enemy.Hp, "90,88,88");
		engine.Global.Set("o", orc); engine.Run("last = o");
		Equal("this", orc.Invoke("nothing").AsBoolean() && engine.Run("o instanceof Orc && o instanceof Enemy && o.rage === 2").AsBoolean(), true);
		Equal("no such method", orc.To<Action>("fly") == null, true);
		Equal("no method", Thrown(() => orc.To<Action>("rage")), "InvalidCastException: the value is 2 and not a function");
		Equal("twice", Thrown(() => engine.Attach(enemy, engine.Run("Orc"))), "InvalidOperationException: scripts have an object for this one already");
		Equal("no class of C#", Thrown(() => engine.Attach(new Enemy(), engine.Run("Plain"))).Split(" (")[0], "TypeError: the class does not extend one of C#, or its constructor returns something else");
		Equal("another object", Thrown(() => engine.Attach(new Enemy(), engine.Run("Lazy"))).Split(" (")[0], "TypeError: the class does not extend one of C#, or its constructor returns something else");
		Equal("another class", Thrown(() => engine.Attach(new Enemy(), engine.Run("Wrong"))).Split(" (")[0], "Error: the class extends Bag, which Game.Enemy is not");
		Equal("no class", Thrown(() => engine.Attach(new Enemy(), 5)), "ArgumentException: the value is 5 and not a class");
		Equal("new after that", engine.Run("new Orc().name").AsString(), "unit!");
		Allocates("a method of a script's object", () => hurt(0), 0);
	}

	// What another assembly would have generated for the type.
	sealed class More : JsClass
	{
		public More(string name, Type type) : base(name, type) { }
		public override void AddMembers(JsMembers m) { m.Add("m0more"); }
		public override bool Invoke(int member, ref JsCall c) { return c.Return("more"); }
	}

	static int Main(string[] args)
	{
#if JS_EXPORT_TYPES
		if (args.Length == 1) // the file for the types
		{
			System.IO.File.WriteAllText(args[0], JsExports.TypeScript);
			return 0;
		}
#endif

		s_Engine = Make();
		var enemy = new Enemy { Name = "orc" };
		s_Engine.Global.Set("e", s_Engine.Export(enemy));
		s_Engine.Global.Set("u", s_Engine.Export(new Unit()));

		// members
		Js("e.hp", "100"); Js("e.hp = 90; e.hp", "90"); Js("e.name", "orc"); Js("e.name = null; e.name", "null");
		Js("e.speed = 1.5; e.speed", "1.5"); Js("e.zero()", "0"); Js("e.add(1, 2)", "3"); Js("e.sum4(1, 2, 3, 4)", "10");
		Js("e.strike(10)", "80"); Js("e.speak() + ',' + u.speak()", "enemy speaks,unit speaks");
		Js("e.mood = Mood.Angry; e.mood", "5"); Js("Enemy.limit", "9"); Js("Enemy.twice(4)", "8");
		Js("e instanceof Enemy && e instanceof Unit && !(u instanceof Enemy)", "true");
		Js("e.big(false)", "1099511627776"); Js("e.unsigned(4294967295)", "4294967295");
		Js("typeof e.secret + typeof e.inside + typeof e.hit", "undefinedundefinedundefined");

		Js("Object.prototype.toString.call(e) + JSON.stringify(new Vector3(1, 2, 3))", "[object Enemy]{\"x\":1,\"y\":2,\"z\":3}");
		Error("e.add.call(new Map(), 1, 2)", "TypeError: Enemy.add was called on something that is no Enemy");
		Error("e.target = new Map()", "TypeError: Enemy.target wants a Enemy as argument 1, not a Map");

		// objects
		Js("n = new Enemy('new'); n.name + Enemy.made", "new2");
		Js("e.target = n; e.target === n && e.target.target === null", "true");
		Js("e.loose === e.loose && e.loose.n", "0"); Js("Enemy.boss = e; Enemy.boss === e", "true");
		Js("Enemy.boss = null; Enemy.boss", "null");
		s_Engine.Global.Set("h", s_Engine.Export(new Hidden()));
		Js("h instanceof Enemy && h.extra === undefined", "true"); // what is not exported looks like its base class

		// overloads and defaults
		Js("[e.which(1), e.which(1.5), e.which('a'), e.which(true), e.which(u), e.which(e), e.which(new Vector3(1,2,3)), e.which({x:1,y:2,z:3}), e.which(1,2)].join()", "int,double,string,bool,Unit,Enemy,Vector3,Vector3,int,int");
		Js("e.say('a') + e.say('a', 3) + e.say('a', undefined, true)", "a2a3a2!");
		Error("e.which()", "TypeError: Enemy.which cannot be called with ()");
		Error("e.which(Symbol())", "TypeError: Enemy.which cannot be called with (an object)");

		Js("const from = new Vector3(3, 4, 0), turn = new Turn(); [Turn.look(from, turn) === turn, turn.w, Turn.look(from, from).w, Turn.look(from, {x: 1, y: 0, z: 0}).w].join()", "true,1,2,2");

		// JsValue
		s_Engine.Global.Set("any", s_Engine.Export(new Any()));
		Js("[any.describe(5), any.describe('x'), any.describe([1, 'a']), any.describe(null), any.describe({a: 1})].join('; ')", "Number 5; String x; Object [ 1, 'a' ]; Null null; Object { a: 1 }");
		Js("const held = {}; any.keep = held; any.keep === held && any.twice(held)[1] === held", "true"); Js("any.apply(x => x + 1, 4) + any.kind(1) + any.kind(null) + any.kind('s')", "5intanyany");

		// structs
		Js("v = new Vector3(1, 2, 3); v.x += 1; [v.x, v.y, v.z].join()", "2,2,3");
		Js("e.position = v; v.x = 50; e.position.x", "2");
		Js("const other = {x: 1, name: 'mine'}; const r = e.getPosition(other); r === other || other.x + other.name", "1mine"); Js("const bits = e.allBits(); typeof bits + (bits !== bits)", "numbertrue");
		Js("const into = new Vector3(); e.position = {x: 7, y: 8, z: 9}; e.getPosition(into) === into && into.z + e.getPosition().x", "16"); Js("e.position = {x: 2, y: 2, z: 3}; into.x + typeof Vector3.getUp", "7undefined");
		Js("e.move({x: 1, y: 1, z: 1}).x", "3"); Js("Vector3.dot(v, Vector3.up)", "2");
		Js("Vector3.add(v, v).x + Vector3.multiply(v, 2).y", "104");
		Js("v.set(3, 4, 0); v.magnitude", "5"); Js("Object.keys(v).join()", "x,y,z");
		Js("let to = new Vector3(); Vector3.add(v, v, to) === to && to.x", "6");
		Error("e.position = 3", "TypeError: Enemy.position wants a Vector3, or an object with x, y, z as argument 1, not 3");
		Error("e.position = {x: 1}", "TypeError: y of a Vector3 has to be a number");
		Error("v.x = 'a'; v.magnitude", "TypeError: x of a Vector3 has to be a number");

		// lists
		s_Engine.Global.Set("bag", s_Engine.Export(new Bag()));
		Js("[bag.numbers.length, bag.numbers[1], bag.names.join(), bag.names[1] === null, bag.moods.join(), JSON.stringify(bag.grid), bag.path[0].z, bag.nothing].join()", "3,2,a,,true,5,0,[[1,2],[]],3,");
		Js("bag.numbers = [4, 5]; bag.numbers = [...bag.numbers, 6]; bag.numbers.reduce((a, b) => a + b)", "15"); Js("bag.nothing = []; bag.nothing.length", "0"); Js("bag.nothing = null; bag.nothing", "null");
		Error("bag.numbers.push(1)", "TypeError: Cannot add property 3, object is not extensible"); Error("bag.grid[0].push(1)", "TypeError: Cannot add property 2, object is not extensible");
		Js("const mine = bag.fresh(3); mine.push(9); mine.join()", "0,1,2,9"); Js("bag.fresh(0).length", "0"); Js("bag.words('a b c').join('-')", "a-b-c");
		Js("bag.sum([1, 2, 3])", "6"); Js("bag.sum([])", "0"); Js("bag.countOf([e, n, null])", "102"); Js("bag.holes().join('|')", "1.5|"); Js("bag.longs(false).join()", "1,2");
		Js("bag.grid = [[1], [2, 3], null]; JSON.stringify(bag.grid)", "[[1],[2,3],null]"); Js("bag.length([new Vector3(3, 4, 0), {x: 1, y: 0, z: 0}])", "6");
		Js("const w = new Vector3(3, 0, 0); bag.path = [w]; w.x = 9; bag.path[0] !== w && bag.path[0].x", "3");
		Js("const fz = bag.numbers; fz[0] = 77; fz.length = 0; [Object.isFrozen(fz), Object.isFrozen(bag.fresh(1)), fz[0], fz.length, delete fz[0], Object.defineProperty(fz, 0, {value: 4}) === fz, [...fz].concat(1).length, fz.map(x => x).push(1)].join()", "true,false,4,3,false,true,4,4");
		Js("[bag.kind([1]), bag.kind(1), bag.kind(null, 1)].join()", "ints,int,int?,int");
		Js("bag.total(l => { l.push(100); return l; })", "115"); Js("bag.numbers.length", "3");
		Error("bag.sum([1, 'x'])", "TypeError: Bag.sum wants a whole number of 32 bits as element 1 of argument 1, not a text");
		Error("bag.sum([1, , 2])", "TypeError: Bag.sum wants a whole number of 32 bits as element 1 of argument 1, not undefined");
		Error("bag.grid = [[1], [2, 1.5]]", "TypeError: Bag.grid wants a whole number of 32 bits as element 1 of argument 1, not 1.5");
		Error("bag.sum({length: 1})", "TypeError: Bag.sum wants an array as argument 1, not an object"); Error("bag.sum()", "TypeError: Bag.sum wants an array as argument 1, not nothing");
		Error("bag.countOf([u])", "TypeError: Bag.countOf wants a Enemy as element 0 of argument 1, not a Unit"); Error("bag.length([{x: 1}])", "TypeError: y of a Vector3 has to be a number");
		Error("bag.longs(true)", "Error: 9223372036854775807 is more than a number of JavaScript holds");
		Error("bag.total(l => 5)", "TypeError: C# wants an array as the result, not 5"); Error("bag.total(l => ['a'])", "TypeError: C# wants a whole number of 32 bits as element 0 of the result, not a text");
		Error("bag.sum(Object.defineProperty([1, 2], 0, { get() { return 5; } }))", "TypeError: Bag.sum wants a whole number of 32 bits as element 0 of argument 1, not undefined");
		Js("bag.sum(Array.from({length: 5000}, (_, k) => k))", "12497500");

		// Nullable
		Js("[bag.maybe, bag.maybe = 3, bag.maybe, bag.maybe = null, bag.maybe].map(String).join()", "null,3,3,null,null");
		Js("bag.maybeMood = Mood.Angry; const place = bag.maybePlace; bag.maybePlace = {x: 1, y: 2, z: 3}; [bag.maybeMood, place, bag.maybePlace.y].map(String).join()", "5,null,2");
		Js("[bag.or(), bag.or(1), bag.or(null, 2), bag.or(undefined, 3)].join()", "41,2,42,43"); Js("[bag.ask(x => x, null), bag.ask(x => x + 1, 1), bag.ask(x => {}, 1)].join()", "null,2,null");
		Error("bag.maybe = 'a'", "TypeError: Bag.maybe wants a whole number of 32 bits as argument 1, not a text"); Error("bag.ask(x => 'a', 1)", "TypeError: the function  did not return a whole number from -2147483648 to 2147483647 but a");

		// ref and out
		var loader = new Loader();
		s_Engine.Global.Set("loader", s_Engine.Export(loader));
		Js("const [found, size] = loader.tryGet('abc'); [found, size, loader.tryGet('').join('/')].join()", "true,3,false/0");
		Js("const [whole, rest] = loader.split(2.5); [whole, rest.x, rest instanceof Vector3].join()", "2,0.5,true"); Js("loader.half(5)", "2.5"); Js("[loader.grow(1), loader.grow(1, 5)].join()", "2,6");
		Js("JSON.stringify([loader.swap('a', null), loader.swap('b', 5)])", "[[7,\"a!\",1],[7,\"b!\",null]]"); Js("loader.pick('x').join()", "string, out,1");
		Error("loader.grow('1')", "TypeError: Loader.grow wants a whole number of 32 bits as argument 1, not a text");

		// Task
		string all = "globalThis.seen = []; const see = (name, p) => p.then(v => seen.push(name + ' ' + JSON.stringify(v)), e => seen.push(name + ' ' + e.name + ': ' + e.message));";
		s_Engine.Run(all + "see('load', loader.load('one')); see('fail', loader.load('')); see('slow', loader.slow()); see('done', loader.done()); see('places', loader.places()); see('cancelled', loader.cancelled());"
			+ "see('any', loader.feel(true)); see('none', loader.feel(false)); see('spawn', loader.spawn().then(x => x.name));");
		Js("seen.length", "0"); Js("loader.nothing()", "null"); Js("loader.done() instanceof Promise", "true");
		string sorted = "seen.sort().join('; ')";

		for (int k = 0; k < 400 && s_Engine.Run("seen.length").AsNumber() < 8; k++) { System.Threading.Thread.Sleep(5); s_Engine.Tick(); }

		Js(sorted, "any 5; cancelled Error: A task was canceled.; done undefined; fail Error: no name; load \"level one\"; none null; places [{\"x\":1,\"y\":2,\"z\":3}]; spawn \"spawned\"");
		var other_ = new System.Threading.Thread(() => loader.Later.SetResult(5)); other_.Start(); other_.Join(); System.Threading.Thread.Sleep(50);
		Js("seen.length", "8"); s_Engine.Tick(); Js("seen.length + seen[8]", "9slow 5");
		Js("(async () => { const p = await loader.places(); seen = p[0].z; })(); 0", "0"); s_Engine.Tick(); Js("seen", "3");
		var told = new System.Collections.Generic.List<JsException>();
		var telling = new Engine(new EngineOptions { UnhandledError = told.Add });
		JsExports.AddTo(telling);
		telling.Global.Set("loader", telling.Export(loader));
		telling.Run("loader.load('')");
		for (int k = 0; k < 400 && told.Count == 0; k++) { System.Threading.Thread.Sleep(5); telling.Tick(); }
		// (A task that has failed when the method gives it knows the place of the call. Which of the two it is, the threads decide.)
		Equal("nobody asks for a task that failed", told.Count + told[0].Message.Replace(" (script.js:1:8)", "") + told[0].InnerException.GetType().Name, "1Error: no nameArgumentException");

		// wrong use is a TypeError
		Error("e.add(1)", "TypeError: Enemy.add wants a whole number of 32 bits as argument 2, not nothing");
		Error("e.add('1', 2)", "TypeError: Enemy.add wants a whole number of 32 bits as argument 1, not a text");
		Error("e.add(1.5, 2)", "TypeError: Enemy.add wants a whole number of 32 bits as argument 1, not 1.5");
		Error("e.add(NaN, 2)", "TypeError: Enemy.add wants a whole number of 32 bits as argument 1, not NaN");
		Error("e.add(4294967296, 2)", "TypeError: Enemy.add wants a whole number of 32 bits as argument 1, not 4294967296");
		Error("e.small(256)", "TypeError: Enemy.small wants a whole number from 0 to 255 as argument 1, not 256");
		Error("e.target = u", "TypeError: Enemy.target wants a Enemy as argument 1, not a Unit");
		Error("e.target = {}", "TypeError: Enemy.target wants a Enemy as argument 1, not an object");
		Error("e.add.call({}, 1, 2)", "TypeError: Enemy.add was called on something that is no Enemy");
		Error("e.add.call(u, 1, 2)", "TypeError: Enemy.add was called on something that is no Enemy");
		Error("e.add.call([1], 1, 2)", "TypeError: Enemy.add was called on something that is no Enemy");
		Error("let f = e.add; f(1, 2)", "TypeError: Enemy.add was called on something that is no Enemy");
		Error("e.target = [1]", "TypeError: Enemy.target wants a Enemy as argument 1, not an array");
		Error("e.which([1])", "TypeError: Enemy.which cannot be called with (an array)");
		Error("e.position = [1]", "TypeError: Enemy.position wants a Vector3, or an object with x, y, z as argument 1, not an array");
		Error("Enemy()", "TypeError: Class constructor Enemy cannot be invoked without 'new'");
		Error("Object.create(e).hp", "TypeError: Unit.hp was called on something that is no Unit");
		Error("e.big(true)", "RangeError: Enemy.big gave 9223372036854775807, which a number cannot hold");
		Error("class X extends Enemy { constructor() { super('x'); } } let q = new X(); if (q.name !== 'x') throw new Error(q.name)", "no error");
		Js("class Boss extends Enemy { #rage = 2; constructor() { super('b'); this.level = 3; } get power() { return this.level * this.#rage + this.add(1, 1); } } b = new Boss(); [b.power, b instanceof Boss, b.name, b === (e.target = b, e.target)].join()", "8,true,b,true");
		Js("e[0] = 1; e[0]", "undefined"); Error("(() => { 'use strict'; e[0] = 1; })()", "TypeError: Cannot add property 0, object is not extensible"); Error("(() => { 'use strict'; e.hpp = 1; })()", "TypeError: Cannot add property hpp, object is not extensible");

		// exceptions of C#
		Error("e.throw('message of C#')", "Error: message of C#"); Error("e.broken", "Error: broken getter");
		Js("e.add(2, 2)", "4");

		// functions of the script in C#
		Js("let sum = 0; e.each(4, i => { sum += i; }); sum", "6"); Js("e.ask(x => x * 2, 21)", "42");
		Error("e.each(1, () => { throw new RangeError('through C#'); })", "RangeError: through C#");
		Js("(() => { const o = {a: 1}; try { e.each(1, () => { throw o; }); } catch (x) { return x === o; } })()", "true");
		Error("e.ask(x => 'text', 1)", "TypeError: the function  did not return a whole number from -2147483648 to 2147483647 but text");
		Error("e.each(1, 5)", "TypeError: Enemy.each wants a function as argument 2, not 5");
		Js("let died = 0; const off = e.onDied(d => { died += d; }); e.hp = 1; e.strike(5); off(); e.strike(5); died", "5");

		// from C#
		s_Engine.Run("add = function(a, b) { return a + b } ; move = function(v) { v.x += 1; return v } ; hp = function(e) { return e.hp } ; choose = function(a, b) { return b }"
			+ "; say = function(s) { return s + '!' } ; not = function(b) { return !b } ; fail = function() { throw new TypeError('from the script') } ; forever = function() { for (;;) {} } ; text = function() { return 'x' }"
			+ "; deep = function(n) { return n === 0 ? 0 : 1 + e.ask(deep, n - 1) } ; calls = function(n) { for (let i = 0; i < n; i++) e.add(i, 2) } ; props = function(n) { for (let i = 0; i < n; i++) { e.hp = i; e.hp } }"
			+ "; a1 = new Vector3(1, 2, 3); out = new Vector3(); vecs = function(n) { for (let i = 0; i < n; i++) e.move(a1) } ; vecsTo = function(n) { for (let i = 0; i < n; i++) e.move(a1, out) }");
		var add = s_Engine.Run("add").To<Adder>(); var hp = s_Engine.Run("hp").To<OfEnemy>(); var move = s_Engine.Run("move").To<Mover>();
		enemy.Hp = 7;
		Equal("add", add(20, 22), 42); Equal("hp", hp(enemy), 7); Equal("move", move(new Vector3(1, 2, 3)).x, 2f);
		var other = new Enemy();
		Equal("choose", ReferenceEquals(s_Engine.Run("choose").To<Chooser>()(enemy, other), other), true);
		Equal("choose null", s_Engine.Run("choose").To<Chooser>()(enemy, null), null);
		Equal("say", s_Engine.Run("say").To<Speaker>()("hi"), "hi!"); Equal("not", s_Engine.Run("not").To<Judge>()(true), false);
		Equal("fail", Thrown(() => s_Engine.Run("fail").To<Adder>()(1, 2)).Split(" (")[0], "TypeError: from the script");
		Equal("text", Thrown(() => s_Engine.Run("text").To<Adder>()(1, 2)), "TypeError: the function text did not return a whole number from -2147483648 to 2147483647 but x");
		Equal("no function", Thrown(() => s_Engine.Global.Get("nothing").To<Adder>()), "InvalidCastException: the value is undefined and not a Adder");
		Equal("no code for it", Thrown(() => s_Engine.Run("add").To<Predicate<int>>()).StartsWith("InvalidCastException"), true);
		Equal("the object back", ReferenceEquals(s_Engine.Run("e").To<Enemy>(), enemy) && ReferenceEquals(s_Engine.Run("e").To<Unit>(), enemy), true);
		Equal("another object", Thrown(() => s_Engine.Run("({})").To<Enemy>()).StartsWith("InvalidCastException"), true);
		Equal("null", s_Engine.Run("null").To<Enemy>() == null && s_Engine.Export(null).IsNullish, true);
		Equal("same delegate", ReferenceEquals(s_Engine.Run("add").To<Adder>(), add), true);
		Equal("not exported", Thrown(() => s_Engine.Global.Set("bad", s_Engine.Export(new NotExported()))), "InvalidOperationException: Game.NotExported is not exported to scripts: [JsExport], and JsExports.AddTo(engine)");
		Engine limited = Make(50);
		limited.Global.Set("e", limited.Export(enemy));
		limited.Run("function forever() { for (;;) {} } function sneaky() { try { e.each(1, () => { for (;;) {} }) } catch (x) { return 1 } } function add(a, b) { return a + b }");
		JsException late = Catch(() => limited.Run("forever").To<Adder>()(1, 2));
		Equal("time", late.IsLimit && late.Message.Contains("time"), true);
		Equal("no catch of the time limit through C#", Catch(() => limited.Run("sneaky").To<Adder>()(1, 2)).IsLimit, true);
		Equal("after the time", limited.Run("add").To<Adder>()(1, 1), 2);
		Equal("C# and scripts in turn", s_Engine.Run("calls").To<Runner>() != null && s_Engine.Run("deep(20)").AsNumber() == 20, true);
		Js("(() => { try { deep(100000); return 'no'; } catch (x) { return x.constructor.name; } })()", "RangeError");
		Equal("after the depth", add(1, 1), 2);

		// scripts and their tops
		Js("function declared(a, b) { return a - b; } const arrow = (a, b) => a * b; let later = 0;", "undefined");
		Equal("declared", s_Engine.Run("declared").To<Adder>()(5, 3), 2); Equal("arrow", s_Engine.Run("arrow").To<Adder>()(5, 3), 15);
		Equal("syntax", Thrown(() => s_Engine.Run("let let = ;")).StartsWith("SyntaxError"), true);
		Js("this === globalThis", "true");
		s_Engine.Run("(async () => { later = await Promise.resolve(3); e.hp = later; })();");
		Js("later", "0"); s_Engine.Tick(); Js("later + e.hp", "6");

		// places
		s_Engine.Run("const boom = () => {\n  e.throw('from C#');\n};\nfunction placed(a, b) { boom(); }\nfunction inside(a, b) { e.each(1, () => {\n null.x; }); }", "game.js");
		JsException error = Catch(() => s_Engine.Run("placed").To<Adder>()(1, 2));
		Equal("place", error.ErrorText + "|" + error.FileName + ":" + error.Line + ":" + error.Column, "Error: from C#|game.js:2:5");
		Equal("message", error.Message, "Error: from C# (game.js:2:5)");
		Equal("stack", error.ScriptStack.Contains("placed (game.js:4:") && !error.ScriptStack.Contains("System."), true);
		error = Catch(() => s_Engine.Run("inside").To<Adder>()(1, 2));
		Equal("place through C#", error.ErrorText.Split(':')[0] + "|" + error.FileName + ":" + error.Line, "TypeError|game.js:6");
		Js("(() => { try { boom(); } catch (x) { return x.stack.includes('game.js:2:5') + ',' + x.stack.includes('Enemy.cs'); } })()", "true,false");
		error = Catch(() => s_Engine.Run("let a = 1;\nlet = = 2;", "wrong.js"));
		Equal("place of syntax", error.ErrorText.Split(':')[0] + "|" + error.FileName + ":" + error.Line, "SyntaxError|wrong.js:2");
		error = Catch(() => s_Engine.Run("\nthrow 5", "five.js"));
		Equal("throw 5", error.ErrorText + "|" + error.Line, "5|2");

		Equal("the exception of C# is inside", Catch(() => s_Engine.Run("boom()")).InnerException is InvalidOperationException, true);

		// the rules of an engine hold for delegates too
		var loud = new Engine(new EngineOptions { Console = (level, text) => throw new NotSupportedException(text) });
		JsExports.AddTo(loud);
		var log = loud.Run("(a, b) => { if (a) console.log('no console'); return b }").To<Adder>();
		Equal("an exception of the console", Thrown(() => log(1, 2)), "NotSupportedException: no console");
		Equal("after it", log(0, 7), 7);
		Equal("no other thread", OnThread(() => s_Engine.Run("add").To<Adder>()(1, 2), () => add(1, 2)), "InvalidOperationException: another thread is using this engine");
		loud.Dispose();
		Equal("after Dispose", log(0, 7), 0);

		// one type from two assemblies, and one name for two types
		Engine parts = Make();
		JsRegistry registry = JsRegistry.Of(parts);
		registry.Add(new More("Enemy", typeof(Enemy)));
		Equal("more members of a type", parts.Run("const e = new Enemy('x'); [e.more(), e.name, e instanceof Unit, Enemy.twice(4)].join()").AsString(), "more,x,true,8");
		Equal("two types with one name", Thrown(() => registry.Add(new More("Enemy", typeof(Loose)))), "InvalidOperationException: two classes have the name Enemy for scripts: Game.Enemy of X and Foreign.Loose of X. [JsName(\"..\")] gives one of them another name".Replace(" X", " " + typeof(Enemy).Assembly.GetName().Name));

		// TypeScript
		s_Engine.Global.Set("ts", s_Engine.Export(new Enemy("typed")));
		Equal("TypeScript", s_Engine.Run(@"
			interface Point { x: number; y: number; z: number }
			declare const ts: Enemy;
			enum Power { Low = 1, High = 3 }
			class Captain extends Enemy {
				constructor(public readonly rank: Power, private troops: Enemy[] = []) { super('captain'); }
				order<T extends Unit>(to: T, hp: number): T { to.hp = hp; return to; }
				override speak(): string { return `${this.name} of rank ${Power[this.rank]}: ${super.speak()}`; }
			}
			const captain = new Captain(Power.High);
			const at: Point = { x: 1, y: 2, z: 3 };
			captain.position = at as Vector3;
			[captain.speak(), captain.order(ts, 12).hp, captain.position.z, captain.mood === Mood.Calm, captain instanceof Unit, captain.which(<number>1.5)].join()", "captain.ts").AsString(),
			"captain of rank High: enemy speaks,12,3,true,true,double");
		s_Engine.Run("function typed(a: number, b: number): number { return a * b; }", "typed.ts");
		Equal("TypeScript from C#", s_Engine.Run("typed").To<Adder>()(6, 7), 42);
		error = Catch(() => s_Engine.Run("const wrong: number = 1;\n\n(ts as any).add('1', 2);", "wrong.ts"));
		Equal("place in TypeScript", error.FileName + ":" + error.Line, "wrong.ts:3");

		var paths = s_Engine.Run("(path, count) => count === null ? path : path.slice(0, count).concat({x: 7, y: 8, z: 9})").To<Paths>();
		Vector3[] some = { new Vector3(1, 2, 3), new Vector3(4, 5, 6) };
		Equal("lists through a delegate", paths(some, null).Length + "," + paths(some, 1)[1].z + "," + (paths(null, null) == null), "2,9,True");
		Equal("after a wrong list", Thrown(() => s_Engine.Run("() => [1]").To<Paths>()(some, 1)).Split(" (")[0] + add(1, 1), "TypeError: C# wants a Vector3, or an object with x, y, z as element 0 of the result, not 12");

		// two scripts with one object
		Engine second = Make();
		second.Global.Set("e", second.Export(enemy));
		Equal("second", second.Run("e.hp = 5; e === e && e instanceof Enemy").AsBoolean(), true);
		Js("e.hp", "5"); Js("e instanceof Enemy", "true");

		// a script that saw an object does not keep it
		var seen = new WeakReference[20];
		for (int k = 0; k < seen.Length; k++) seen[k] = See(hp);
		Collect();
		Equal("objects go after the call", Alive(seen) <= MayStay, true);

		// garbage
		var calls = s_Engine.Run("calls").To<Runner>(); var props = s_Engine.Run("props").To<Runner>();
		var vecs = s_Engine.Run("vecs").To<Runner>(); var vecsTo = s_Engine.Run("vecsTo").To<Runner>();
		Allocates("10 method calls", () => calls(10), 0); Allocates("10 properties written and read", () => props(10), 0);
		Allocates("C# calls with numbers", () => add(1, 2), 0); Allocates("C# calls with an object", () => hp(enemy), 0);
		Allocates("a frozen list of 3 numbers", s_Engine.Run("() => { bag.numbers }").To<Action>(), 220); Allocates("a list of 3 numbers", s_Engine.Run("() => { bag.fresh(3) }").To<Action>(), 220);
		s_Engine.Run("sum = n => { let s = 0; for (let i = 0; i < n; i++) { s += e.position.x * e.position.y - e.position.z; const { x, y, z } = e.position; s += x + y + z; } return s }; e.position = { x: 2, y: 3, z: 4 };");
		Allocates("numbers out of a struct", s_Engine.Run("() => { sum(10) }").To<Action>(), 0);
		Js("(() => { const a = e.position, b = e.position.x, c = e.position; let d; const f = (d = e.position).x; e.position = { x: 7, y: 8, z: 9 }; const g = e.position.y, h = e.position; "
			+ "return [a.x, b, c.y, d.z, f, g, h.x, a === c, new Set([a, c, d, h]).size].join() })()", "2,2,3,4,2,8,7,false,4");
		Js("(() => { const all = [1, 2, 3].map(x => { e.position = { x, y: 0, z: 0 }; return e.position; }); return all.map(p => p.x).join() + e.position.x + Reflect.get(e, 'position').x + e.position.length })()", "1,2,333undefined");
		Js("(() => { e.position = { x: 1, y: 2, z: 3 }; let v, w; const { x, y } = e.position, { z } = v = e.position; { const { x } = w = e.position; } e.position = { x: 7, y: 8, z: 9 }; e.position.x; const { z: last } = e.position; "
			+ "return [x, y, z, v.x, w.y, v === w, last].join() })()", "1,2,3,1,2,false,9");
		Js("(() => { let kept; Object.defineProperty(Vector3.prototype, 'leak', { get() { kept = this; e.position = { x: 5, y: 5, z: 5 }; return e.position.x; }, configurable: true }); e.position = { x: 1, y: 2, z: 3 }; "
			+ "const { leak, y } = e.position; e.position = { x: 1, y: 2, z: 3 }; const n = e.position.leak; e.position.y; return [leak, y, n, kept.x].join() })()", "5,2,5,1");
		Js("(() => { e.position = { x: 1, y: 2, z: 3 }; const f = ({ x, y } = e.position) => x + y; let q; const s = ({ x: q } = e.position); e.position.z; e.position.x += 4; const [a, b] = [e.position.x, e?.position.y]; return [f(), q, s.x, a, b].join() })()", "3,1,1,1,2");
		Js("(() => { const p = new Proxy(e, { get: (t, k) => t[k] }); const a = p.position; e.position = { x: 5, y: 0, z: 0 }; return [a.x, p.position.x, a.x].join() })()", "1,5,1");
		var said = s_Engine.Run("say").To<Speaker>(); var on = s_Engine.Run("() => { e.each(1, listen) }; ").To<Action>();
		s_Engine.Run("listen = n => { }; early = e.onDied(listen);");
		Allocates("a text to a script and back", () => said("hi"), 100); Allocates("a script's function again as a delegate", on, 0);
		Allocates("a new function as a delegate", s_Engine.Run("() => { e.each(1, n => { }) }").To<Action>(), 600); Allocates("onDied and off", s_Engine.Run("() => { e.onDied(listen)() }").To<Action>(), 500);
		enemy.Hp = -1; Allocates("an event with a listener", () => enemy.Hit(0), 0); s_Engine.Run("early()");
		Allocates("a method that throws in C#", s_Engine.Run("() => { try { e.throw('x') } catch { } }").To<Action>(), 3000);
		Allocates("a struct to a script", () => move(new Vector3(1, 2, 3)), 200); Allocates("tryGet with an out", s_Engine.Run("() => { loader.tryGet('a') }").To<Action>(), 300);
		Allocates("a Task", s_Engine.Run("() => { loader.done() }").To<Action>(), 600); Allocates("any value", s_Engine.Run("() => { any.kind(null) }").To<Action>(), 0);
		Allocates("10 structs, a new object for each", () => vecs(10), 1600); Allocates("10 structs into one", () => vecsTo(10), 0);
		Allocates("a struct property into one", s_Engine.Run("() => { e.getPosition(out) }").To<Action>(), 0);

		Events();
		Attached();
		Review.Run(Equal);
#if !UNITY_5_3_OR_NEWER || UNITY_EDITOR || DEVELOPMENT_BUILD || JSENGINE_HEAP
		Heaps.Run(Equal);
#endif
		Console.WriteLine(s_All - s_Bad + " of " + s_All + " passed");
		return s_Bad == 0 ? 0 : 1;
	}
}
