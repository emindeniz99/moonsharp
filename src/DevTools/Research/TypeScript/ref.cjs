// ref.cjs VERSION DIR FILE: real Lua (wasm)
const [,,ver,dir,file]=process.argv, fs=require('fs'), path=require('path');
const {LUA_OK}=require('lua-wasm-bindings/dist/lua'); const m=require('lua-wasm-bindings/dist/lua.'+ver);
const {lauxlib,lualib,lua}=m; const L=lauxlib.luaL_newstate(); lualib.luaL_openlibs(L);
const mods=fs.readdirSync(dir).filter(f=>f.endsWith('.lua'));
const lit=s=>{let e='=';while(s.includes(']'+e))e+='=';return '['+e+'[\n'+s+']'+e+']'};
let src=fs.readFileSync('prelude.lua','utf8'); for(const f of mods) src+=`package.preload[${JSON.stringify(f.slice(0,-4))}]=function(...) return assert(load(${lit(fs.readFileSync(path.join(dir,f),'utf8'))},"@${f}"))(...) end\n`;
src+=`require(${JSON.stringify(file)})`;
if(lauxlib.luaL_dostring(L,src)!==LUA_OK) console.log('ERROR '+lua.lua_tostring(L,-1));
