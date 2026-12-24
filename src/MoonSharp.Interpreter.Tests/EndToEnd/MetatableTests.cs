using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using MoonSharp.Interpreter.CoreLib;
using MoonSharp.Interpreter.Execution;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	[TestFixture]
	public class MetatableTests
	{
		[Lua52]
		[Test]
		public void TableIPairsWithMetatable()
		{
			string script = @"    
				test = { 2, 4, 6 }

				meta = { }

				function meta.__ipairs(t)
					local function ripairs_it(t,i)
						i=i-1
						local v=t[i]
						if v==nil then return v end
						return i,v
					end

					return ripairs_it, t, #t+1
				end

				setmetatable(test, meta);

				x = '';

				for i,v in ipairs(test) do
					x = x .. i;
				end

				return x;";

			DynValue res = (new Script()).DoString(script);

			Assert.AreEqual(DataType.String, res.Type);
			Assert.AreEqual("321", res.String);
		}

		[Test]
		public void TableAddWithMetatable()
		{
			string script = @"    
				v1 = { 'aaaa' }
				v2 = { 'aaaaaa' } 

				meta = { }

				function meta.__add(t1, t2)
					local o1 = #t1[1];
					local o2 = #t2[1];
	
					return o1 * o2;
				end


				setmetatable(v1, meta);


				return(v1 + v2);";

			var S = new Script();
			Table globalCtx = S.Globals;

			globalCtx.RegisterModuleType<TableIteratorsModule>();
			globalCtx.RegisterModuleType<MetaTableModule>();

			DynValue res = S.DoString(script);

			Assert.AreEqual(DataType.Number, res.Type);
			Assert.AreEqual(24, res.Number);
		}

		[Lua52]
		[Test]
		public void MetatableEquality()
		{
			string script = @"    
				t1a = {}
				t1b = {}
				t2  = {}
				mt1 = { __eq = function( o1, o2 ) return 'whee' end }
				mt2 = { __eq = function( o1, o2 ) return 'whee' end }

				setmetatable( t1a, mt1 )
				setmetatable( t1b, mt1 )
				setmetatable( t2,  mt2 )

				return ( t1a == t1b ), ( t1a == t2 ) 
				";

			DynValue res = (new Script()).DoString(script);

			Assert.AreEqual(DataType.Tuple, res.Type);
			Assert.AreEqual(true, res.Tuple[0].Boolean);
			Assert.AreEqual(false, res.Tuple[1].Boolean);

		}

		[Test]
		public void MetatableCall2()
		{
			string script = @"    
					t = { }
					meta = { }

					x = 0;

					function meta.__call(f, y)
						x = 156 * y;
						return x;
					end

					setmetatable(t, meta);

					return t;
				";

			Script S = new Script();

			DynValue tbl = S.DoString(script);
			DynValue res = S.Call(tbl, 3);


			Assert.AreEqual(DataType.Number, res.Type);
			Assert.AreEqual(468, res.Number);

		}

		[Test]
		public void MetatableCall()
		{
			string script = @"    
					t = { }
					meta = { }

					x = 0;

					function meta.__call(f, y)
						x = 156 * y;
					end

					setmetatable(t, meta);

					t(3);
					return x;
				";

			DynValue res = (new Script()).DoString(script);


			Assert.AreEqual(DataType.Number, res.Type);
			Assert.AreEqual(468, res.Number);

		}

		[Test]
		public void MetatableIndexAndSetIndexFuncs()
		{
			string script = @"    
					T = { a = 'a', b = 'b', c = 'c' };

					t = { };

					m = { };

					s = '';


					function m.__index(obj, idx)
						return T[idx];
					end

					function m.__newindex(obj, idx, val)
						T[idx] = val;
					end

					setmetatable(t, m);

					s = s .. t.a .. t.b .. t.c;

					t.a = '!';

					s = s .. t.a .. t.b .. t.c;

					return(s);
				";

			DynValue res = (new Script()).DoString(script);


			Assert.AreEqual(DataType.String, res.Type);
			Assert.AreEqual("abc!bc", res.String);
		}

		[Test]
		public void MetatableIndexAndSetIndexBounce()
		{
			string script = @"    
					T = { a = 'a', b = 'b', c = 'c' };

					t = { };

					m = { __index = T, __newindex = T };

					s = '';

					setmetatable(t, m);

					s = s .. t.a .. t.b .. t.c;

					t.a = '!';

					s = s .. t.a .. t.b .. t.c;

					return(s);
				";

			DynValue res = (new Script()).DoString(script);


			Assert.AreEqual(DataType.String, res.Type);
			Assert.AreEqual("abc!bc", res.String);
		}


		public class MyObject
		{
			public int GetSomething()
			{
				return 10;
			}
		}

		[Test]
		public void MetatableExtensibleObjectSample()
		{
			string code = @"    

				--declare this once for all
				extensibleObjectMeta = {
					__index = function(t, name) local obj = rawget(t, 'wrappedobj'); if (obj) then return obj[name]; end end
				}

				-- create a new wrapped object called myobj, wrapping the object o
				myobj = { wrappedobj = o };
				setmetatable(myobj, extensibleObjectMeta);

				function myobj.extended()
					return 12;	
				end


				return myobj.extended() * myobj.getSomething();
				";

			Script script = new Script();
			UserData.RegisterType<MyObject>();
			script.Globals["o"] = new MyObject();
			
			DynValue res = script.DoString(code);

			Assert.AreEqual(DataType.Number, res.Type);
			Assert.AreEqual(120, res.Number);
		}

		[Test]
		public void IndexSetDoesNotWrackStack()
		{
			string scriptCode = @"

local aClass = {}
setmetatable(aClass, {__newindex = function() end, __index = function() end })

local p = {a = 1, b = 2}
 
for x , v in pairs(p) do
	print (x, v)
	aClass[x] = v
end

";

			Script script = new Script(CoreModules.Basic | CoreModules.Table | CoreModules.TableIterators | CoreModules.Metatables);

			DynValue res = script.DoString(scriptCode);
		}

		[Lua52]
		[Test]
		public void UnaryMetamethodsGetTheirOperandTwice()
		{
			var script = new Script(CoreModules.Preset_Complete);
			script.Globals["count"] = DynValue.NewCallback((c, args) => DynValue.NewNumber(args.Count * 10));

			// Lua 5.2 calls them as it calls the binary ones.
			Assert.AreEqual("2 true 2 true 20 20", script.DoString(@"
				local n, same
				local function f(a, ...) n, same = 1 + select('#', ...), rawequal(a, (...)) return n end
				local t = setmetatable({}, { __len = f, __unm = f })
				local r = #t .. ' ' .. tostring(same) .. ' ' .. -t .. ' ' .. tostring(same)
				local c = setmetatable({}, { __len = count, __unm = count })
				return r .. ' ' .. #c .. ' ' .. -c").String);
			Assert.AreEqual(2, script.DoString(@"
				local n
				table.concat(setmetatable({}, { __len = function(...) n = select('#', ...) return 0 end }))
				return n").Number);
		}

		[Lua52]
		[Test]
		public void Metatable_OfEveryTypeThatCanHaveOne()
		{
			// The host can give nil, booleans, numbers, strings and functions a metatable, and no other type.
			foreach (string value in new[] { "nil", "true", "1", "'s'", "print" })
			{
				Script s = new Script();
				DataType type = s.DoString("return " + value).Type;

				if (type == DataType.ClrFunction)
					type = DataType.Function;

				Table mt = s.DoString("return { __index = function(v, k) return type(v) .. ' ' .. k end, __call = function(v, a) return a end }").Table;
				s.SetTypeMetatable(type, mt);
				Assert.AreSame(mt, s.GetTypeMetatable(type), value);

				if (value != "print")
				{
					Assert.AreEqual(s.DoString("return type(" + value + ")").String + " key", s.DoString("return (" + value + ").key").String);
					Assert.AreEqual(4, s.DoString("return (" + value + ")(4)").Number, value);
				}

				s.SetTypeMetatable(type, null);
				Assert.IsNull(s.GetTypeMetatable(type), value);
			}

			foreach (DataType type in new[] { DataType.Table, DataType.UserData, (DataType)(-1) })
				Assert.Throws<ArgumentException>(() => new Script().SetTypeMetatable(type, null), type.ToString());
		}

		[Test]
		public void Metatable_CallThroughAChainOfTables()
		{
			// The __call of a table can be a table with a __call: the call goes down the chain, and only one that
			// leads back to itself never reaches a function.
			DynValue r = new Script().DoString(@"
				local out = {}
				for depth = 1, 5 do
					local f = function(...) return select('#', ...) .. (select(select('#', ...), ...)) end
					for i = 1, depth do f = setmetatable({}, { __call = f }) end
					out[depth] = f('x')
				end
				return table.concat(out, ' ')");

			Assert.AreEqual("2x 3x 4x 5x 6x", r.String);
		}
	}
}
