---@meta
-- The parts of Lua 5.5's library that moonsharp-luacats leaves to lua-language-server, which has them built in, and what a browser
-- context has besides. test/language.mjs compares the names with those of a running context.

---@param chunk string|function
---@param chunkname? string
---@param mode? string
---@param env? table
---@return function?
---@return string? error_message
function load(chunk, chunkname, mode, env) end

---Returns what the module returned when it was loaded first.
---@param name string
---@return any
function require(name) end

---@param chunk string|function
---@param chunkname? string
---@param mode? string
---@param env? table
---@return function?
---@return string? error_message
function loadsafe(chunk, chunkname, mode, env) end

---@param filename string
---@return any ...
function dofile(filename) end

---@param filename string
---@param mode? string
---@param env? table
---@return function?
---@return string? error_message
function loadfile(filename, mode, env) end

---@param filename string
---@param mode? string
---@param env? table
---@return function?
---@return string? error_message
function loadfilesafe(filename, mode, env) end

---@type table<string, any>
package.preload = nil

---@type table
package.searchers = nil

---@type string
package.path = nil

---@type string
package.cpath = nil

---@type string
package.config = nil

---@param name string
---@param path string
---@param sep? string
---@param rep? string
---@return string? filename
---@return string? error_message
function package.searchpath(name, path, sep, rep) end

---@param libname string
---@param funcname string
---@return any
function package.loadlib(libname, funcname) end

---@class coroutinelib
coroutine = {}

---@param f function
---@return thread
function coroutine.create(f) end

---Starts or goes on with a coroutine. false and a message when it raised an error.
---@param co thread
---@param ... any
---@return boolean success
---@return any ...
function coroutine.resume(co, ...) end

---@param ... any
---@return any ...
function coroutine.yield(...) end

---@param f function
---@return function
function coroutine.wrap(f) end

---@param co thread
---@return string status "running", "suspended", "normal" or "dead"
function coroutine.status(co) end

---@return thread
---@return boolean main
function coroutine.running() end

---@param co? thread
---@return boolean
function coroutine.isyieldable(co) end

---@param co? thread
---@return boolean success
---@return any message
function coroutine.close(co) end

---@class mathlib
---@field huge number
---@field pi number
---@field maxinteger integer
---@field mininteger integer
math = {}

---@param x number
---@return number
function math.abs(x) end

---@param x number
---@return number
function math.acos(x) end

---@param x number
---@return number
function math.asin(x) end

---@param y number
---@param x? number
---@return number
function math.atan(y, x) end

---The smallest integer that is not below x.
---@param x number
---@return integer
function math.ceil(x) end

---@param x number
---@return number
function math.cos(x) end

---@param x number
---@return number
function math.deg(x) end

---@param x number
---@return number
function math.exp(x) end

---The largest integer that is not above x.
---@param x number
---@return integer
function math.floor(x) end

---@param x number
---@param y number
---@return number
function math.fmod(x, y) end

---@param x number
---@return number m
---@return integer e
function math.frexp(x) end

---@param m number
---@param e integer
---@return number
function math.ldexp(m, e) end

---@param x number
---@param base? number
---@return number
function math.log(x, base) end

---@param x number
---@param ... number
---@return number
function math.max(x, ...) end

---@param x number
---@param ... number
---@return number
function math.min(x, ...) end

---@param x number
---@return number integral
---@return number fractional
function math.modf(x) end

---@param x number
---@return number
function math.rad(x) end

---Without arguments a number from 0 up to 1, else an integer from 1 to m, or from m to n.
---@return number
---@overload fun(m: integer): integer
---@overload fun(m: integer, n: integer): integer
function math.random() end

---@param x? integer
---@param y? integer
function math.randomseed(x, y) end

---@param x number
---@return number
function math.sin(x) end

---@param x number
---@return number
function math.sqrt(x) end

---@param x number
---@return number
function math.tan(x) end

---nil when x has no value that is an integer.
---@param x any
---@return integer?
function math.tointeger(x) end

---"integer", "float", or nil for what is no number.
---@param x any
---@return string?
function math.type(x) end

---@param m integer
---@param n integer
---@return boolean
function math.ult(m, n) end

---@class stringlib
string = {}

---@param s string
---@param i? integer
---@param j? integer
---@return integer ...
function string.byte(s, i, j) end

---@param ... integer
---@return string
function string.char(...) end

---@param f function
---@param strip? boolean
---@return string
function string.dump(f, strip) end

---Start and end of the first match, and its captures; nil when there is none.
---@param s string
---@param pattern string
---@param init? integer
---@param plain? boolean
---@return integer? start
---@return integer? finish
---@return any ...
function string.find(s, pattern, init, plain) end

---@param format string
---@param ... any
---@return string
function string.format(format, ...) end

---@param s string
---@param pattern string
---@param init? integer
---@return function
function string.gmatch(s, pattern, init) end

---The text with the matches replaced, and how many there were.
---@param s string
---@param pattern string
---@param repl string|number|table|function
---@param n? integer
---@return string
---@return integer count
function string.gsub(s, pattern, repl, n) end

---@param s string
---@return integer
function string.len(s) end

---@param s string
---@return string
function string.lower(s) end

---The captures of the first match, or the match; nil when there is none.
---@param s string
---@param pattern string
---@param init? integer
---@return string?
---@return any ...
function string.match(s, pattern, init) end

---@param format string
---@param ... any
---@return string
function string.pack(format, ...) end

---@param format string
---@return integer
function string.packsize(format) end

---@param s string
---@param n integer
---@param sep? string
---@return string
function string.rep(s, n, sep) end

---@param s string
---@return string
function string.reverse(s) end

---@param s string
---@param i integer
---@param j? integer
---@return string
function string.sub(s, i, j) end

---@param format string
---@param s string
---@param pos? integer
---@return any ...
function string.unpack(format, s, pos) end

---@param s string
---@return string
function string.upper(s) end

---@class tablelib
table = {}

---@param list table
---@param sep? string
---@param i? integer
---@param j? integer
---@return string
function table.concat(list, sep, i, j) end

---@param narr integer
---@param nrec? integer
---@return table
function table.create(narr, nrec) end

---@param list table
---@param value any
---@overload fun(list: table, pos: integer, value: any)
function table.insert(list, value) end

---@param a1 table
---@param f integer
---@param e integer
---@param t integer
---@param a2? table
---@return table
function table.move(a1, f, e, t, a2) end

---@param ... any
---@return table
function table.pack(...) end

---@param list table
---@param pos? integer
---@return any
function table.remove(list, pos) end

---@param list table
---@param comp? fun(a: any, b: any): boolean
function table.sort(list, comp) end

---@param list table
---@param i? integer
---@param j? integer
---@return any ...
function table.unpack(list, i, j) end

---@class utf8lib
---@field charpattern string
utf8 = {}

---@param ... integer
---@return string
function utf8.char(...) end

---@param s string
---@param i? integer
---@param j? integer
---@param lax? boolean
---@return integer ...
function utf8.codepoint(s, i, j, lax) end

---@param s string
---@param lax? boolean
---@return function
function utf8.codes(s, lax) end

---@param s string
---@param i? integer
---@param j? integer
---@param lax? boolean
---@return integer?
---@return integer? invalid
function utf8.len(s, i, j, lax) end

---@param s string
---@param n integer
---@param i? integer
---@return integer?
function utf8.offset(s, n, i) end
