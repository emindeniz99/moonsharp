// What console prints, against Node.
(function () {
Error.stackTraceLimit = 1; // the rest is Node's own
class P{constructor(){this.x=1;this.y=2}} class Q extends P{} const cyc={a:1};cyc.me=cyc; function nm(){} class K extends P{static z=1}
const long=[];for(let i=0;i<120;i++)long.push(i);
const items=[],thousands=[];for(let i=0;i<30;i++)items.push("item"+i);for(let i=0;i<7;i++)thousands.push(i*1000);const withKey=[1,2];withKey.k=1;function ff(){};ff.k=1;
const vals=[items,thousands,withKey,ff,1,-0,"a",'it\'s',null,undefined,true,Symbol("s"),[1,"a",[2,[3,[4,[5]]]]],{a:1,b:"t",c:{d:{e:{f:1}}}},{},[],new P(),new Q(),cyc,nm,()=>1,P,K,long,"x".repeat(20),["x".repeat(80)],{a:"x".repeat(50),b:"y".repeat(50)},
{"a-b":1,2:3,[Symbol("k")]:4,get g(){return 1},set s(v){},get gs(){return 1},set gs(v){}},[1,,3],[,,1],[1.5,2.5,3.5,4,5,6,7,8],["aa","b","c","d","e","f","g","hh"],/a+/g,Object.create(null),Object.create({a:1}),{f(){},g:()=>1,h:class{}},[undefined,null],{a:[1,2,{b:3}]},new Error("m").message,{s:"it's",t:'q"q',u:"a\nb"},[[]],[{}],{a:{},b:[]},{a:{b:{c:{}}}},{a:{b:{c:[]}}},{a:{b:{c:[1]}}},Promise.resolve(5),new Promise(()=>{}),{name:"Sword",damage:12,tags:["a","b"],at:{x:1.5,y:-2},owner:null,active:true},
[{id:1,name:"Orc",hp:10},{id:2,name:"Elf",hp:20},{id:3,name:"Dwarf",hp:30}],(function*(){})(),"a\nb",["a\nb"],[-0],[true,false,true,true,false,true,true],Object.create({constructor:nm}),Symbol.iterator];
for(const v of vals)console.log(v);
console.log("%s is %d years and %i, %f, %O %O %% %c.", "Bob", 42.5, 42.9, "1.5", {b:2}, "css", "extra", {z:1});
console.log("%s",{a:1,b:{c:{}}},"%s"); console.log("%d","x"); console.log("100%",5); console.log("a",1,"b",[1]); console.log(); console.log("%s",null,undefined,Symbol("q")); console.log("%s %s","one"); console.log("%x",1); console.log(5,"%s",1);console.log("%s",()=>1, -0); console.log("%s", new P()); console.log("%s",[1,[2,[3]]]);console.log("%i %d",-0,-0);

console.assert(true,"no");console.assert(false,"yes %d",5);console.assert(false);console.assert(false,{a:1});console.count();console.count("k");console.count();console.countReset();console.count();console.time("t");console.group("G");console.log("in\nside");console.group();console.warn({a:1});console.groupEnd();console.groupEnd();console.groupEnd();console.log("out");
console.table([{a:1,b:2},{a:3,c:"x"}]);console.table([1,"b"]);console.table(5);console.table([[1,2],[3,4]]);console.table([{a:1,b:2}],["b"]);console.dir({a:{b:{c:{d:1}}}},{depth:0});console.trace("here");
console.log(new Error("boom"));console.log({e:new Error("in")});class E extends Error{constructor(m){super(m);this.name="E";this.code=5}};console.log(new E("own"));console.log({get a(){throw 1}});console.log([new Error("q")]);

console.log(new Error("a", { cause: 5 })); const o1 = { a: { b: {} } }; o1.a.b.c = o1; o1.d = o1.a; console.log(o1, [o1]);
console.log({ text: "a long text with a line end\nand another line that is long enough\nto be split" }, [["a", 1], ["b", 2]], { "": 1, $a: 2, _b: 3 });
class M extends Map {} const map = new Map([["a", 1], [{ k: 1 }, [2]]]), big = new Set(); for (let i = 0; i < 120; i++) big.add(i);
console.log(map, new Set([1, "b"]), new Map(), new Set(), new M([[1, 2]]), { map }, new WeakMap(), new WeakSet()); map.x = 1;
console.log(map, new Number(5), new String("ab"), new Boolean(false), [new Number(-0)], new Map([["a", new Map([["b", new Map([["c", new Map([[1, 2]])]])]])]]));
console.log(big, Object.assign(new String("ab"), { q: 1 }), Math, JSON); const holes = [1, 2, 3]; Object.defineProperty(holes, 1, { get() { throw 1; } }); console.log(holes, Object.freeze([1, 2]));
map.set("me", map); console.log(map); console.log("%s", new Map([[1, 2]]));
console.log(new Date(0), [new Date(NaN)], { d: new Date(5) }, new Uint8Array([1, 2, 3]), new Float32Array(0), new Float64Array([1.5, -0]), new ArrayBuffer(4), new ArrayBuffer(0), Object.assign(new Date(0), { x: 1 }), Object.assign(new Uint8Array(2), { x: 1 }), new Uint8Array(8).fill(200), new Uint8Array(150));
console.log(new Proxy({ a: 1 }, { get() { throw 1; }, ownKeys() { throw 2; } }), new Proxy([1, 2], {}), new Proxy(function f() { }, {}), { a: { b: { c: new Uint8Array(2), d: new Uint8Array(0), e: new Date(0), f: new ArrayBuffer(1) } } });
class D extends Date { } class U extends Uint8Array { } console.log(new D(0), new U(2), new ArrayBuffer(60)); console.log("%s", new Date(0));
console.log(1n, [5n, -2n], { a: 0n }, Object(5n), Object.assign(Object(7n), { q: 1 }), new Map([[1n, 2n]])); console.log("%d|%i|%f|%s|%o|%j|%O", 5n, 6n, 7n, 8n, 9n, 10, 11n); console.log("" + 12n, `${13n}`); console.log([1n, 22n, 333n, 4n, 5n, 6n, 7n, 8n, 9n], new BigInt64Array([1n, -2n]), { a: new BigUint64Array(9) });
return "end";
})()
