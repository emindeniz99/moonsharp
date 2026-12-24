using System;
using NUnit.Framework;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// Calls from C# into Lua with objects of registered types as arguments, the shape of a Unity Update loop
	/// handing a component or a Vector3 to a script every frame. <see cref="Script.Call(DynValue, object[])"/>
	/// with up to four arguments and the typed calls put a new userdata straight onto the value stack, and
	/// the typed calls read a userdata result without a <see cref="DynValue"/>. Those are shortcuts past the
	/// general conversion, so each test checks that a script and a host see what the general path gives:
	/// the same values, the same errors, and custom converters still first.
	/// </summary>
	[TestFixture]
	public class CsToLuaUserDataArgsTests
	{
		public class Payload
		{
			public int A;
			public int Twice() { return A * 2; }
		}

		public struct Vec3
		{
			public float x, y, z;
			public Vec3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
		}

		// The general path: what Script.Call(object[]) did for every call before the shortcut, and still does
		// for five or more arguments.
		static DynValue CallGeneral(Script s, DynValue fn, params object[] args)
		{
			DynValue[] dargs = new DynValue[args.Length];
			for (int i = 0; i < args.Length; i++)
				dargs[i] = DynValue.FromObject(s, args[i]);
			return s.Call(fn, dargs);
		}

		[Lua52]
		[Test]
		public void ObjectArguments_ArriveAsTheGeneralPathPassesThem()
		{
			using (new RegistrySnapshot(typeof(Payload), typeof(Vec3)))
			{
				UserData.RegisterType<Payload>();
				UserData.RegisterType<Vec3>();
				Script s = new Script();
				DynValue describe = s.DoString(@"return function(...)
					local t = {}
					for i = 1, select('#', ...) do
						local v = select(i, ...)
						local ok, a = pcall(function() return v.A end)
						t[i] = type(v) .. ':' .. (type(v) ~= 'userdata' and tostring(v) or ok and a or v.y)
					end
					return table.concat(t, ',') end");
				Payload p = new Payload { A = 21 };
				Vec3 v = new Vec3(1, 2, 3);

				Assert.AreEqual("userdata:21,userdata:2,number:4,string:x", s.Call(describe, p, v, 4, "x").String);
				Assert.AreEqual(CallGeneral(s, describe, p, v, 4, "x").String, s.Call(describe, p, v, 4, "x").String);
				Assert.AreEqual(CallGeneral(s, describe, p, v, 4, "x", p).String, s.Call(describe, p, v, 4, "x", p).String, "five arguments take the general path");
				Assert.AreEqual("", s.Call(describe, new object[0]).String);
			}
		}

		[Test]
		public void ObjectArguments_OfOneObjectAreEqualAndCallable()
		{
			// Each argument gets its own userdata; scripts compare userdata by descriptor and object, so two
			// wrappers of one object stay equal, and methods bind to the object.
			using (new RegistrySnapshot(typeof(Payload)))
			{
				UserData.RegisterType<Payload>();
				Script s = new Script();
				DynValue fn = s.DoString("return function(a, b) return a == b, rawequal(a, b), a:Twice() end");
				Payload p = new Payload { A = 5 };

				DynValue r = s.Call(fn, p, p);
				Assert.AreEqual(true, r.Tuple[0].Boolean);
				Assert.AreEqual(true, r.Tuple[1].Boolean);
				Assert.AreEqual(10, r.Tuple[2].Number);
				Assert.AreEqual(true, fn.Function.Call<Payload, Payload, bool>(p, p));
			}
		}

		[Test]
		public void ObjectArguments_ATupleExpandsOnlyInLastPlace()
		{
			Script s = new Script();
			DynValue count = s.DoString("return function(...) return select('#', ...) end");
			DynValue tuple = DynValue.NewTuple(DynValue.NewNumber(1), DynValue.NewNumber(2), DynValue.NewNumber(3));

			Assert.AreEqual(4, s.Call(count, 1, tuple).Number);
			Assert.AreEqual(2, s.Call(count, tuple, 1).Number);
			Assert.AreEqual(CallGeneral(s, count, 1, tuple).Number, s.Call(count, 1, tuple).Number);
		}

		[Test]
		public void ObjectArguments_OfAnotherScriptAreRefused()
		{
			Script s = new Script();
			Script other = new Script();
			DynValue fn = s.DoString("return function(a) return a end");
			Table foreign = new Table(other);

			Assert.Throws<ScriptRuntimeException>(() => s.Call(fn, foreign));
			Assert.Throws<ScriptRuntimeException>(() => CallGeneral(s, fn, foreign));
			Assert.Throws<ScriptRuntimeException>(() => s.Call(other.DoString("return function() end"), 1));
		}

		[Test]
		public void ObjectArguments_ACustomConverterStillWins()
		{
			using (new RegistrySnapshot(typeof(Payload)))
			{
				UserData.RegisterType<Payload>();
				Script s = new Script();
				DynValue fn = s.DoString("return function(a) return type(a) end");

				try
				{
					Script.GlobalOptions.CustomConverters.SetClrToScriptCustomConversion(typeof(Payload), (script, o) => DynValue.NewNumber(((Payload)o).A));
					Assert.AreEqual("number", s.Call(fn, new Payload { A = 3 }).String);
					Assert.AreEqual("number", fn.Function.Call<Payload, string>(new Payload { A = 3 }));
				}
				finally
				{
					Script.GlobalOptions.CustomConverters.SetClrToScriptCustomConversion(typeof(Payload), (Func<Script, object, DynValue>)null);
				}

				Assert.AreEqual("userdata", s.Call(fn, new Payload()).String);
			}
		}

		[Test]
		public void UserDataResults_ConvertAsToObjectConvertsThem()
		{
			using (new RegistrySnapshot(typeof(Payload), typeof(Vec3)))
			{
				UserData.RegisterType<Payload>();
				UserData.RegisterType<Vec3>();
				Script s = new Script();
				Closure first = s.DoString("return function(a) return a end").Function;
				Payload p = new Payload { A = 1 };
				Vec3 v = new Vec3(4, 5, 6);

				Assert.AreSame(p, first.Call<Payload, Payload>(p));
				Assert.AreSame(p, first.Call<Payload, object>(p));
				Assert.AreEqual(v, first.Call<Vec3, Vec3>(v));
				Assert.AreEqual(v, first.Call<Vec3, Vec3?>(v), "Nullable takes the general path and still unwraps");
				Assert.AreEqual(UserData.Create(p).ToObject<string>(), first.Call<Payload, string>(p), "a userdata asked for as another type converts as ToObject does");
				Assert.Throws<ScriptRuntimeException>(() => first.Call<Payload, Vec3>(p));
				Assert.Throws<ScriptRuntimeException>(() => UserData.Create(p).ToObject<Vec3>());
			}
		}

		[Test]
		public void UserDataResults_ACustomConverterStillWins()
		{
			using (new RegistrySnapshot(typeof(Payload)))
			{
				UserData.RegisterType<Payload>();
				Script s = new Script();
				Closure first = s.DoString("return function(a) return a end").Function;
				Payload replacement = new Payload { A = 99 };

				try
				{
					Script.GlobalOptions.CustomConverters.SetScriptToClrCustomConversion(DataType.UserData, typeof(Payload), dv => replacement);
					Assert.AreSame(replacement, first.Call<Payload, Payload>(new Payload()));
				}
				finally
				{
					Script.GlobalOptions.CustomConverters.SetScriptToClrCustomConversion(DataType.UserData, typeof(Payload), null);
				}
			}
		}
	}
}
