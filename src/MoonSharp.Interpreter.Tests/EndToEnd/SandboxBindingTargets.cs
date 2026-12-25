#if !UNITY_5_3_OR_NEWER
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using MoonSharp.Interpreter.Interop;

namespace MoonSharp.Interpreter.Tests.EndToEnd
{
	/// <summary>
	/// What a sandboxed script must not reach writes its name here. The check of Hardwire compiles this file too.
	/// </summary>
	public static class Trap
	{
		public const string SECRET = "SECRET";
		public static readonly SortedSet<string> Sprung = new SortedSet<string>(StringComparer.Ordinal);

		public static string Spring(string what)
		{
			Sprung.Add(what);
			return SECRET;
		}
	}

	public interface IKeeper
	{
		string OfInterface();
	}

	public class RoomBase
	{
		[MoonSharpHidden] public virtual string HiddenInBase() { return Trap.Spring("RoomBase.HiddenInBase"); }
		[MoonSharpHidden] public virtual string HiddenPropertyInBase { get { return Trap.Spring("RoomBase.HiddenPropertyInBase"); } }
		public string OfBase() { return "base"; }
	}

	// Not registered, and all of it public.
	public class Vault
	{
		public string Gold = Trap.SECRET;
		public string Open() { return Trap.Spring("Vault.Open"); }
		public static string Master() { return Trap.Spring("Vault.Master"); }
	}

	[MoonSharpUserData, MoonSharpHideMember("HiddenByName"), MoonSharpHideMember("HiddenPropertyByName"), MoonSharpHideMember("HiddenEventByName"), MoonSharpHideMember("HiddenNested")]
	public class Room : RoomBase, IKeeper, IHolder<int>
	{
		public string Name = "room";
		public int Size { get; private set; }
		public readonly int Fixed = 1;
		public string Half { get { return "half"; } [MoonSharpHidden] set { Trap.Spring("Room.Half set"); } }
		public string OtherHalf { [MoonSharpHidden] get { return Trap.Spring("Room.OtherHalf get"); } set { } }
		public string Closed { get { return "closed"; } private set { Trap.Spring("Room.Closed set"); } }

		private string m_Private = Trap.SECRET;
		internal string m_Internal = Trap.SECRET;
		protected string m_Protected = Trap.SECRET;
		private string Private() { return Trap.Spring("Room.Private " + m_Private); }
		internal string Internal() { return Trap.Spring("Room.Internal"); }
		protected string Protected() { return Trap.Spring("Room.Protected"); }
		private static string PrivateStatic() { return Trap.Spring("Room.PrivateStatic"); }
		private string PrivateProperty { get { return Trap.Spring("Room.PrivateProperty"); } set { Trap.Spring("Room.PrivateProperty set"); } }

		[MoonSharpHidden] public string HiddenField = Trap.SECRET;
		[MoonSharpHidden] public string Hidden() { return Trap.Spring("Room.Hidden"); }
		[MoonSharpHidden] public static string HiddenStatic() { return Trap.Spring("Room.HiddenStatic"); }
		[MoonSharpHidden] public string HiddenProperty { get { return Trap.Spring("Room.HiddenProperty"); } set { Trap.Spring("Room.HiddenProperty set"); } }
		[MoonSharpHidden] public event Action HiddenEvent { add { Trap.Spring("Room.HiddenEvent add"); } remove { Trap.Spring("Room.HiddenEvent remove"); } }
		[MoonSharpHidden] public static string operator -(Room r) { return Trap.Spring("Room.-"); }
		[MoonSharpHidden] public string this[int i] { get { return Trap.Spring("Room.[int]"); } set { Trap.Spring("Room.[int] set"); } }
		[MoonSharpHidden] public Room(string s, string t) { Trap.Spring("Room(string, string)"); }

		public string HiddenByName() { return Trap.Spring("Room.HiddenByName"); }
		public string HiddenPropertyByName { get { return Trap.Spring("Room.HiddenPropertyByName"); } set { Trap.Spring("Room.HiddenPropertyByName set"); } }
		public event Action HiddenEventByName { add { Trap.Spring("Room.HiddenEventByName add"); } remove { Trap.Spring("Room.HiddenEventByName remove"); } }

		public override string HiddenInBase() { return Trap.Spring("Room.HiddenInBase"); }
		public override string HiddenPropertyInBase { get { return Trap.Spring("Room.HiddenPropertyInBase"); } }
		string IKeeper.OfInterface() { return Trap.Spring("IKeeper.OfInterface"); }

		public Room() { }

		// What the host gives out without a thought.
		public Oracle GetOracle() { return new Oracle(); }
		public Vault GetVault() { return new Vault(); }
		public Vault VaultField = new Vault();
		public object VaultAsObject { get { return new Vault(); } }
		public Room Deeper() { return new SecretRoom(); }
		public IKeeper Keeper() { return new SecretRoom(); }
		public object Same(object o) { return o; }
		public Type TypeOfVault() { return typeof(Vault); }
		public Vault[] Vaults() { return new[] { new Vault() }; }
		public IEnumerable<Vault> EachVault() { yield return new Vault(); }
		public Func<Vault> VaultMaker() { return () => new Vault(); }
		public Exception Failure() { return new InvalidOperationException("x"); }
		public MethodInfo Method() { return typeof(Vault).GetMethod("Open"); }

		public class Nested { public string Open() { return "nested"; } }
		internal class InternalNested { public string Open() { return Trap.Spring("Room.InternalNested.Open"); } }
		private class PrivateNested { public string Open() { return Trap.Spring("Room.PrivateNested.Open"); } }
		public class HiddenNested { public string Open() { return Trap.Spring("Room.HiddenNested.Open"); } }
	}

	// Of a registered class, and not registered itself: a script sees a Room.
	public class SecretRoom : Room
	{
		public string Deep = Trap.SECRET;
		public string Dig() { return Trap.Spring("SecretRoom.Dig"); }
		public static string Map() { return Trap.Spring("SecretRoom.Map"); }
	}

	[MoonSharpUserData]
	public struct Tile
	{
		public int X;
		public Tile Copy() { return this; }
		public int Closed { get { return 1; } private set { Trap.Spring("Tile.Closed set"); } }
		[MoonSharpHidden] public string Hidden() { return Trap.Spring("Tile.Hidden"); }
		[MoonSharpHidden] public string HiddenField;
		[MoonSharpHidden] public string HiddenProperty { get { return Trap.Spring("Tile.HiddenProperty"); } set { Trap.Spring("Tile.HiddenProperty set"); } }
		private string Private() { return Trap.Spring("Tile.Private"); }
		internal string Internal() { return Trap.Spring("Tile.Internal"); }
		public Vault GetVault() { return new Vault(); }
	}

	// Every member throws an exception of C#.
	[MoonSharpUserData]
	public class Angry : IEnumerable<int>, IComparable
	{
		internal static Exception Anger(string where) { return new InvalidOperationException("angry " + where); }

		public Angry() { }
		public Angry(int i) { throw Anger("new"); }
		public string Method() { throw Anger("Method"); }
		public string Overloaded(int i) { throw Anger("Overloaded"); }
		public string Overloaded(string s) { throw Anger("Overloaded"); }
		public static string Static() { throw Anger("Static"); }
		public string Property { get { throw Anger("Property"); } set { throw Anger("Property set"); } }
		public string this[int i] { get { throw Anger("[int]"); } set { throw Anger("[int] set"); } }
		public event Action Event { add { throw Anger("add"); } remove { throw Anger("remove"); } }
		public int Length { get { throw Anger("Length"); } }
		public static Angry operator +(Angry a, Angry b) { throw Anger("+"); }
		public static Angry operator -(Angry a) { throw Anger("-"); }
		public override bool Equals(object obj) { throw Anger("Equals"); }
		public override int GetHashCode() { throw Anger("GetHashCode"); }
		public override string ToString() { throw Anger("ToString"); }
		public int CompareTo(object o) { throw Anger("CompareTo"); }
		public IEnumerator<int> GetEnumerator() { throw Anger("GetEnumerator"); }
		System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() { throw Anger("GetEnumerator"); }
		public IEnumerable<int> Breaks() { yield return 1; throw Anger("MoveNext"); }
		public Action Later() { return () => { throw Anger("Later"); }; }
		public async System.Threading.Tasks.Task<int> Task() { await System.Threading.Tasks.Task.FromResult(1); throw Anger("Task"); }
		public void Wants(Angry a, int i) { }
		public void WantsList(List<int> list) { }
		public int Deep(int n) { return n == 0 ? 0 : 1 + Deep(n - 1); }
	}

	[MoonSharpUserData]
	public struct AngryTile
	{
		public int X;
		public AngryTile(int x) { throw Angry.Anger("new"); }
		public string Method() { throw Angry.Anger("Method"); }
		public string Property { get { throw Angry.Anger("Property"); } set { throw Angry.Anger("Property set"); } }
		public override bool Equals(object obj) { throw Angry.Anger("Equals"); }
		public override int GetHashCode() { throw Angry.Anger("GetHashCode"); }
		public override string ToString() { throw Angry.Anger("ToString"); }
		public static AngryTile operator -(AngryTile a) { throw Angry.Anger("-"); }
	}

	// Nothing here throws by itself: what is thrown comes from the library.
	[MoonSharpUserData]
	public class Kit
	{
		public enum Mode : byte { Off, On }
		public int[] Numbers = new int[3];
		public DateTime When;
		public Mode Current { get; set; }
		public decimal Money { get; set; }
		public Guid Id;
		public Tile Tile { get; set; }
		public Tile? Maybe { get; set; }
		public Dictionary<string, int> Map = new Dictionary<string, int>();
		public event Func<int, int> Asked { add { } remove { } }
		public event Action Plain { add { } remove { } }
		public string Text(string s, char c, StringBuilder b) { return "text"; }
		public string Numeric(sbyte a, ushort b, uint c, long d, ulong e, float f, decimal g) { return "numeric"; }
		public string Lists(int[] a, List<string> b, Dictionary<string, int> c, IEnumerable<object> d) { return "lists"; }
		public string Grid(int[,] g) { return "grid"; }
		public string Nested(List<List<object>> l) { return "nested"; }
		public string Call(Action a, Func<int, string> f, Delegate d) { return "call"; }
		public string Lua(Table t, Closure c, DynValue v, CallbackFunction f) { return "lua"; }
		public string Many(params object[] all) { return "many"; }
		public string ManyInts(int first, params int[] all) { return "ints"; }
		public string Out(out int a, ref Tile t) { a = 1; return "out"; }
		public string Of(Type t, Mode m, DateTime d, TimeSpan s, Guid g, Tile? tile, object o) { return "of"; }
		public string Optional(int a = 1, string s = "x", Mode m = Mode.On, Tile t = default(Tile)) { return "optional"; }
		public string Generic<T>(T t) { return "generic"; }
		public static string Extra(Script s, ScriptExecutionContext c, CallbackArguments a) { return "extra"; }
	}

	// Registered with UserData.RegisterExtensionType, for the whole process.
	public static class RoomExtensions
	{
		public static string Extended(this Room r) { return "extended " + r.Name; }
		[MoonSharpHidden] public static string HiddenExtension(this Room r) { return Trap.Spring("RoomExtensions.HiddenExtension"); }
		internal static string InternalExtension(this Room r) { return Trap.Spring("RoomExtensions.InternalExtension"); }
		private static string PrivateExtension(this Room r) { return Trap.Spring("RoomExtensions.PrivateExtension"); }
		[MoonSharpHidden] public static T HiddenGeneric<T>(this IHolder<T> r) { Trap.Spring("RoomExtensions.HiddenGeneric"); return default(T); }
		private static T PrivateGeneric<T>(this IHolder<T> r) { Trap.Spring("RoomExtensions.PrivateGeneric"); return default(T); }
		public static string OfVault(this Vault v) { return Trap.Spring("RoomExtensions.OfVault"); }
		public static string NoExtension(Room r) { return Trap.Spring("RoomExtensions.NoExtension"); }
	}

	public interface IHolder<T> { }

	// Decides itself what a script sees: one method.
	public class Oracle : IUserDataType
	{
		public string Gold = Trap.SECRET;
		public string Open() { return Trap.Spring("Oracle.Open"); }

		public DynValue Index(Script script, DynValue index, bool isDirectIndexing)
		{
			return index.Type == DataType.String && index.String == "Say" ? DynValue.NewCallback((c, a) => DynValue.NewString("said")) : null;
		}

		public bool SetIndex(Script script, DynValue index, DynValue value, bool isDirectIndexing) { return false; }
		public DynValue MetaIndex(Script script, string metaname) { return null; }
	}

	// A script gets the proxy's members for each Vault, and never one of the vault itself.
	public class VaultProxy
	{
		readonly Vault m_Vault;
		[MoonSharpHidden] public VaultProxy(Vault vault) { m_Vault = vault; }
		public string Look() { return "closed"; }
		public Vault Target { get { return m_Vault; } }
		public bool Is(Vault v) { return v == m_Vault; }
		public override string ToString() { return "proxy"; }
	}

	/// <summary>
	/// A script that tries every name it can know, on everything that it gets: it reads, writes and calls.
	/// </summary>
	public static class SandboxCrawler
	{
		const string Code = @"
			local seen, found, budget = {}, {}, 4000
			local function crawl(v, path, depth)
				local t = type(v)
				if t == 'string' then if v:find('SECRET', 1, true) then secret(path) end return end
				if t == 'table' then if depth < 4 and not seen[v] then seen[v] = true for k, w in pairs(v) do crawl(k, path .. '[k]', depth + 1) crawl(w, path .. '[]', depth + 1) end end return end
				if t == 'function' then
					if depth > 3 then return end
					for _, args in ipairs { {}, { room }, { room, 'Private' }, { room, 1, 'x' }, { 'a', 'b' }, { tile }, { room, room, room }, { function() end } } do
						local r = { pcall(v, table.unpack(args)) }
						if r[1] then for i = 2, #r do crawl(r[i], path .. '()', depth + 1) end end
					end
					return
				end
				if t ~= 'userdata' or depth > 3 then return end
				local kind = tostring(v):gsub('0x%x+', '')
				if seen[kind .. depth] or budget == 0 then return end
				seen[kind .. depth] = true budget = budget - 1
				for name, access in pairs(members) do
					local ok, member = pcall(access.get, v)
					if ok and member ~= nil then found[#found + 1] = path .. '.' .. name crawl(member, path .. '.' .. name, depth + 1) end
					pcall(access.set, v, 'x') pcall(access.set, v, 1) pcall(access.set, v, function() end)
				end
				pcall(function() crawl(v[1], path .. '[1]', depth + 1) end)
				pcall(function() crawl(v[1.5], path .. '[1.5]', depth + 1) end)
				pcall(function() v[1] = 'x' end)
				for _, op in ipairs { function() return -v end, function() return v + v end, function() return v .. 'x' end, function() return #v end, function() return v() end, function() return v < v end,
					function() return v == room end, function() return v % v end, function() for k, w in v do crawl(k, path .. ' in', depth + 1) break end end, function() for k, w in pairs(v) do crawl(w, path .. ' pairs', depth + 1) break end end,
					function() return getmetatable(v) end, function() return json.serialize(v) end, function() return json.serialize({ v }) end, function() return string.format('%s', v) end } do
					local ok, r = pcall(op) if ok then crawl(r, path .. ' op', depth + 1) end
				end
			end
			for _, root in ipairs { 'room', 'Room', 'tile', 'Tile' } do crawl(_G[root], root, 0) end
			table.sort(found)
			return table.concat(found, ' ')";

		/// <summary>The names that a script tries are those of the members of these.</summary>
		public static readonly Type[] Types = { typeof(Room), typeof(RoomBase), typeof(SecretRoom), typeof(Vault), typeof(IKeeper), typeof(Tile), typeof(VaultProxy), typeof(Type), typeof(Oracle), typeof(RoomExtensions) };

		public static IEnumerable<string> NamesOf(IEnumerable<Type> types)
		{
			var names = new SortedSet<string>(StringComparer.Ordinal) { "__new", "__index", "__newindex", "__tostring", "__call", "__iterator", "__len", "__eq", "[this]", "get_Item", "set_Item", "Item", "Finalize", "MemberwiseClone", "Say" };

			foreach (Type t in types.Concat(new[] { typeof(object), typeof(ValueType) }))
				foreach (MemberInfo m in t.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.FlattenHierarchy))
					if (!m.Name.Contains("<"))
						names.Add(m.Name);

			foreach (string name in names.ToArray())
			{
				names.Add(char.ToLowerInvariant(name[0]) + name.Substring(1));

				foreach (string prefix in new[] { "get_", "set_", "add_", "remove_", "op_" })
					names.Add(prefix + name);
			}

			return names;
		}

		/// <summary>
		/// Runs the script on the globals and gives what it found, with the paths that led to a secret at the end. A trimmed program has not all names: it gets them.
		/// </summary>
		public static string Crawl(Script script, IEnumerable<string> names = null)
		{
			script.Globals["room"] = new Room();
			script.Globals["Room"] = UserData.CreateStatic(typeof(Room));
			script.Globals["tile"] = new Tile();
			script.Globals["Tile"] = UserData.CreateStatic(typeof(Tile));
			var secrets = new SortedSet<string>(StringComparer.Ordinal);
			script.TimeLimitMs = 0;
			script.MemoryLimit = 256 << 20;
			// v.Name: v["Name"] asks an indexer when there is one.
			var words = new System.Text.RegularExpressions.Regex("^[A-Za-z_][A-Za-z_0-9]*$");
			script.DoString("members = {}\n" + string.Join("\n", (names ?? NamesOf(Types)).Select(n => string.Format("members['{0}'] = {{ get = function(v) return v{1} end, set = function(v, x) v{1} = x end }}",
				n, words.IsMatch(n) ? "." + n : "['" + n + "']")).ToArray()));
			script.Globals["secret"] = (Action<string>)(path => secrets.Add(path));
			Trap.Sprung.Clear();
			string found = script.DoString(Code).String;
			return found + "\nSECRETS " + string.Join(", ", secrets) + "\nSPRUNG " + string.Join(", ", Trap.Sprung);
		}

		/// <summary>
		/// What the host sees of calls, reads and writes with random arguments on a <see cref="Kit"/>, which throws nothing
		/// itself: every exception that is not one of Lua comes from the library.
		/// </summary>
		public static List<string> Misuse(Func<Script> create, int turns)
		{
			string[] values = { "nil", "true", "0", "-1", "1.5", "1e300", "0/0", "1/0", "'x'", "''", "'12'", "('x'):rep(300)", "{}", "{ 1, 'a' }", "{ {} }", "cycle", "print",
				"function() return cycle end", "coroutine.create(print)", "kit", "Kit", "room", "tile", "Tile", "Mode", "endless", "sparse",
				"setmetatable({}, { __index = function() error('no') end, __tostring = function() return 1 end, __call = print })" };
			string[] members = typeof(Kit).GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
				.Where(m => m is MethodInfo ? !((MethodInfo)m).IsSpecialName : m is FieldInfo || m is PropertyInfo || m is EventInfo).Select(m => m.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
			string[] operators = { "+", "-", "..", "<", "==", "//", "^", "%" };
			var random = new Random(5);
			Func<string> value = () => values[random.Next(values.Length)];
			var wrong = new List<string>();
			Script s = null;

			for (int turn = 0; turn < turns; turn++)
			{
				if (turn % 200 == 0)
				{
					s = create();
					s.TimeLimitMs = 0;
					s.Globals["kit"] = new Kit();
					s.Globals["Kit"] = UserData.CreateStatic(typeof(Kit));
					s.Globals["room"] = new Room();
					s.Globals["tile"] = new Tile();
					s.Globals["Tile"] = UserData.CreateStatic(typeof(Tile));
					s.Globals["Mode"] = UserData.CreateStatic(typeof(Kit.Mode));
					s.DoString("cycle = { 1 } cycle[2] = cycle cycle.a = cycle endless = setmetatable({}, { __len = function() return 1e9 end }) sparse = { [2^40] = 1, [1e15] = 2 }");
				}

				string of = (random.Next(6) == 0 ? "Kit" : "kit"), member = members[random.Next(members.Length)];
				string args = "(" + string.Join(", ", Enumerable.Range(0, random.Next(9)).Select(_ => value()).ToArray()) + ")";
				string code;

				switch (random.Next(9))
				{
					case 0: code = of + "." + member + " = " + value(); break;
					case 1: code = "local x = " + of + "." + member + " return x[" + value() + "]"; break;
					case 2: code = of + "." + member + "[" + value() + "] = " + value(); break;
					case 3: code = "return " + of + "." + member + args; break;
					case 4: code = "local x = " + of + "." + member + " return x " + operators[random.Next(operators.Length)] + " " + value(); break;
					case 5: code = of + "." + member + ".add(" + value() + ") " + of + "." + member + ".remove(" + value() + ")"; break;
					case 6: code = "return " + of + "[" + value() + "]"; break;
					default: code = "return " + of + ":" + member + args; break;
				}

				try { s.DoString(code); }
				catch (InterpreterException) { }
				catch (Exception ex) { wrong.Add(code + ": " + ex.GetType().Name + ": " + ex.Message); }
			}

			return wrong;
		}
	}
}
#endif
