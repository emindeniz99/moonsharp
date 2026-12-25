using System;
using System.Linq;
using Foreign;
using Game;
using JsEngine;
using JsEngine.Generated;

static class BorderTests
{
	static int s_Bad, s_All;

	static Engine Make(int timeLimitMs = 0)
	{
		var script = new Engine(new EngineOptions { TimeLimitMs = timeLimitMs });
		JsExports.AddTo(script);
		return script;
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

	static Engine s_Script;

	static void Js(string code, string wanted)
	{
		string got;

		try { got = s_Script.Run(code).ToString(); }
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

	static JsException Catch(Action a)
	{
		try { a(); return null; }
		catch (JsException e) { return e; }
	}

	static void Allocates(string what, Action once, long most)
	{
#if ENABLE_IL2CPP && !UNITY_6000_0_OR_NEWER
		return; // Check.Bytes of Tests/Api says why
#endif
		for (int k = 0; k < 200; k++) once();

		long before = GC.GetAllocatedBytesForCurrentThread();
		for (int k = 0; k < 1000; k++) once();
		long each = (GC.GetAllocatedBytesForCurrentThread() - before) / 1000;
		Console.WriteLine("  bytes for one: " + what + " " + each);
		Equal(what + " allocates at most " + most, each <= most, true);
	}

	[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
	static WeakReference See(OfEnemy f)
	{
		var enemy = new Enemy();
		f(enemy);
		return new WeakReference(enemy);
	}

	internal static int Main()
	{
		s_Script = Make(1000);
		var enemy = new Enemy { Name = "orc" };
		s_Script.Global.Set("e", s_Script.Export(enemy));
		s_Script.Global.Set("u", s_Script.Export(new Unit()));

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
		s_Script.Global.Set("h", s_Script.Export(new Hidden()));
		Js("h instanceof Enemy && h.extra === undefined", "true"); // what is not exported looks like its base class

		// overloads and defaults
		Js("[e.which(1), e.which(1.5), e.which('a'), e.which(true), e.which(u), e.which(e), e.which(new Vector3(1,2,3)), e.which({x:1,y:2,z:3}), e.which(1,2)].join()", "int,double,string,bool,Unit,Enemy,Vector3,Vector3,int,int");
		Js("e.say('a') + e.say('a', 3) + e.say('a', undefined, true)", "a2a3a2!");
		Error("e.which()", "TypeError: Enemy.which cannot be called with ()");
		Error("e.which(Symbol())", "TypeError: Enemy.which cannot be called with (an object)");

		// structs
		Js("v = new Vector3(1, 2, 3); v.x += 1; [v.x, v.y, v.z].join()", "2,2,3");
		Js("e.position = v; v.x = 50; e.position.x", "2");
		Js("e.move({x: 1, y: 1, z: 1}).x", "3"); Js("Vector3.dot(v, Vector3.up)", "2");
		Js("Vector3.add(v, v).x + Vector3.multiply(v, 2).y", "104");
		Js("v.set(3, 4, 0); v.magnitude", "5"); Js("Object.keys(v).join()", "x,y,z");
		Js("let to = new Vector3(); Vector3.add(v, v, to) === to && to.x", "6");
		Error("e.position = 3", "TypeError: Enemy.position wants a Vector3, or an object with x, y, z as argument 1, not 3");
		Error("e.position = {x: 1}", "TypeError: y of a Vector3 has to be a number");
		Error("v.x = 'a'; v.magnitude", "TypeError: x of a Vector3 has to be a number");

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
		Error("e[0] = 1", "TypeError: elements of an object of this kind are not there yet"); Error("(() => { 'use strict'; e.hpp = 1; })()", "TypeError: Cannot add property hpp, object is not extensible");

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
		s_Script.Run("add = function(a, b) { return a + b } ; move = function(v) { v.x += 1; return v } ; hp = function(e) { return e.hp } ; choose = function(a, b) { return b }"
			+ "; say = function(s) { return s + '!' } ; not = function(b) { return !b } ; fail = function() { throw new TypeError('from the script') } ; forever = function() { for (;;) {} } ; text = function() { return 'x' }"
			+ "; deep = function(n) { return n === 0 ? 0 : 1 + e.ask(deep, n - 1) } ; calls = function(n) { for (let i = 0; i < n; i++) e.add(i, 2) } ; props = function(n) { for (let i = 0; i < n; i++) { e.hp = i; e.hp } }"
			+ "; a1 = new Vector3(1, 2, 3); out = new Vector3(); vecs = function(n) { for (let i = 0; i < n; i++) e.move(a1) } ; vecsTo = function(n) { for (let i = 0; i < n; i++) e.move(a1, out) }");
		var add = s_Script.Run("add").To<Adder>(); var hp = s_Script.Run("hp").To<OfEnemy>(); var move = s_Script.Run("move").To<Mover>();
		enemy.Hp = 7;
		Equal("add", add(20, 22), 42); Equal("hp", hp(enemy), 7); Equal("move", move(new Vector3(1, 2, 3)).x, 2f);
		var other = new Enemy();
		Equal("choose", ReferenceEquals(s_Script.Run("choose").To<Chooser>()(enemy, other), other), true);
		Equal("choose null", s_Script.Run("choose").To<Chooser>()(enemy, null), null);
		Equal("say", s_Script.Run("say").To<Speaker>()("hi"), "hi!"); Equal("not", s_Script.Run("not").To<Judge>()(true), false);
		Equal("fail", Thrown(() => s_Script.Run("fail").To<Adder>()(1, 2)).Split(" (")[0], "TypeError: from the script");
		Equal("text", Thrown(() => s_Script.Run("text").To<Adder>()(1, 2)), "TypeError: the function text did not return a whole number from -2147483648 to 2147483647 but x");
		Equal("no function", Thrown(() => s_Script.Run("nothing").To<Adder>()), "ReferenceError: nothing is not defined (script.js:1:1)");
		Equal("same delegate", ReferenceEquals(s_Script.Run("add").To<Adder>(), add), true);
		Equal("not exported", Thrown(() => s_Script.Global.Set("bad", s_Script.Export(new NotExported()))), "InvalidOperationException: Game.NotExported is not exported to scripts");
		Equal("time", Thrown(() => s_Script.Run("forever").To<Adder>()(1, 2)).Contains("time"), true);
		Equal("after the time", add(1, 1), 2);
		s_Script.Run("sneaky = function() { try { e.each(1, () => { for (;;) {} }) } catch (x) { return 1 } }");
		Equal("no catch of the time limit through C#", Thrown(() => s_Script.Run("sneaky").To<Adder>()(1, 2)).Contains("time"), true);
		Equal("C# and scripts in turn", s_Script.Run("calls").To<Runner>() != null && s_Script.Run("deep(20)").AsNumber() == 20, true);
		Js("(() => { try { deep(100000); return 'no'; } catch (x) { return x.constructor.name; } })()", "RangeError");
		Equal("after the depth", add(1, 1), 2);

		// scripts and their tops
		Js("function declared(a, b) { return a - b; } const arrow = (a, b) => a * b; let later = 0;", "undefined");
		Equal("declared", s_Script.Run("declared").To<Adder>()(5, 3), 2); Equal("arrow", s_Script.Run("arrow").To<Adder>()(5, 3), 15);
		Equal("syntax", Thrown(() => s_Script.Run("let let = ;")).StartsWith("SyntaxError"), true);
		Js("this === globalThis", "true");
		s_Script.Run("(async () => { later = await Promise.resolve(3); e.hp = later; })();");
		Js("later", "0"); s_Script.Tick(); Js("later + e.hp", "6");

		// places
		s_Script.Run("const boom = () => {\n  e.throw('from C#');\n};\nfunction placed(a, b) { boom(); }\nfunction inside(a, b) { e.each(1, () => {\n null.x; }); }", "game.js");
		JsException error = Catch(() => s_Script.Run("placed").To<Adder>()(1, 2));
		Equal("place", error.ErrorText + "|" + error.FileName + ":" + error.Line + ":" + error.Column, "Error: from C#|game.js:2:5");
		Equal("message", error.Message, "Error: from C# (game.js:2:5)");
		Equal("stack", error.ScriptStack.Contains("placed (game.js:4:") && !error.ScriptStack.Contains("System."), true);
		error = Catch(() => s_Script.Run("inside").To<Adder>()(1, 2));
		Equal("place through C#", error.ErrorText.Split(':')[0] + "|" + error.FileName + ":" + error.Line, "TypeError|game.js:6");
		Js("(() => { try { boom(); } catch (x) { return x.stack.includes('game.js:2:5') + ',' + x.stack.includes('Enemy.cs'); } })()", "true,false");
		error = Catch(() => s_Script.Run("let a = 1;\nlet = = 2;", "wrong.js"));
		Equal("place of syntax", error.ErrorText.Split(':')[0] + "|" + error.FileName + ":" + error.Line, "SyntaxError|wrong.js:2");
		error = Catch(() => s_Script.Run("\nthrow 5", "five.js"));
		Equal("throw 5", error.ErrorText + "|" + error.Line, "5|2");

		// TypeScript
		s_Script.Global.Set("ts", s_Script.Export(new Enemy("typed")));
		Equal("TypeScript", s_Script.Run(@"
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
		s_Script.Run("function typed(a: number, b: number): number { return a * b; }", "typed.ts");
		Equal("TypeScript from C#", s_Script.Run("typed").To<Adder>()(6, 7), 42);
		error = Catch(() => s_Script.Run("const wrong: number = 1;\n\n(ts as any).add('1', 2);", "wrong.ts"));
		Equal("place in TypeScript", error.FileName + ":" + error.Line, "wrong.ts:3");

		// two scripts with one object
		Engine second = Make();
		second.Global.Set("e", second.Export(enemy));
		Equal("second", second.Run("e.hp = 5; e === e && e instanceof Enemy").AsBoolean(), true);
		Js("e.hp", "5"); Js("e instanceof Enemy", "true");

		Equal("back", ReferenceEquals(second.Run("e").To<Enemy>(), enemy), true); Equal("no object of C#", Thrown(() => second.Run("[1]").To<Enemy>()), "InvalidCastException: the value is [ 1 ] and not a Enemy");
		Equal("null", second.Run("null").To<Enemy>() == null && second.Run("undefined").To<Adder>() == null && second.Export(null).Type == JsType.Null, true);
		Equal("no code", Thrown(() => second.Run("() => 1").To<Action<string, string>>()).Contains("has no generated code"), true);

		// functions in events when their engine is gone
		second.Run("var late = 0; e.onDied(() => { late++; }); function seven(a, b) { return 7; }");
		var seven = second.Run("seven").To<Adder>();
		Equal("before", seven(0, 0), 7);
		second.Dispose();
		enemy.Hp = 1;
		Equal("after Dispose", Thrown(() => enemy.Hit(1)) + seven(0, 0), "nothing0");
		Engine third = Make();
		Equal("an object of an engine that is gone", third.Export(enemy).Get("hp").AsNumber(), 0.0);

		// a script that saw an object does not keep it. Unity's collector takes any number on the stack for a pointer and may keep one by chance; what the engine
		// keeps it keeps in each round.
		bool isGone = false;

		for (int k = 0; k < 20 && !isGone; k++)
		{
			WeakReference seen = See(hp);
			GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
			isGone = !seen.IsAlive;
		}

		Equal("an object goes after the call", isGone, true);

		// garbage
		var calls = s_Script.Run("calls").To<Runner>(); var props = s_Script.Run("props").To<Runner>();
		var vecs = s_Script.Run("vecs").To<Runner>(); var vecsTo = s_Script.Run("vecsTo").To<Runner>();
		Allocates("10 method calls", () => calls(10), 0); Allocates("10 properties written and read", () => props(10), 0);
		Allocates("C# calls with numbers", () => add(1, 2), 0); Allocates("C# calls with an object", () => hp(enemy), 0);
		Allocates("10 structs, a new object for each", () => vecs(10), 1600); Allocates("10 structs into one", () => vecsTo(10), 0);

		Console.WriteLine(s_All - s_Bad + " of " + s_All + " passed");
		return s_Bad == 0 ? 0 : 1;
	}
}
