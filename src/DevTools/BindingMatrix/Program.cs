// Calls every member of Types.cs with the same Lua values and writes one line per result. The descriptors come from
// reflection, from MoonSharp.SourceGenerator (-p:Mode=generated) or from Hardwire (-p:Mode=hardwired, after
// -p:Mode=generate has written obj/Hardwired.cs). run.sh builds, runs and compares them. "threads" is in Threads.cs.
using System; using System.Collections.Generic; using System.Linq; using System.IO; using MoonSharp.Interpreter; using MoonSharp.Interpreter.Interop;
static class P
{
	static readonly Type[] Types = { typeof(C), typeof(Pt), typeof(Shade), typeof(Bits), typeof(Big) };
#if GENERATE
	sealed class Logger : MoonSharp.Hardwire.ICodeGenerationLogger { public void LogError(string m) { Console.WriteLine("ERROR " + m); } public void LogWarning(string m) { Console.WriteLine("WARN " + m); } public void LogMinor(string m) { } }
	static int Main(string[] argv)
	{
		foreach (Type t in Types) UserData.RegisterType(t, InteropAccessMode.Reflection);
		MoonSharp.Hardwire.HardwireGeneratorRegistry.RegisterPredefined();
		var g = new MoonSharp.Hardwire.HardwireGenerator("BindingMatrixHardwired", "Hardwired", new Logger(), MoonSharp.Hardwire.Languages.HardwireCodeGenerationLanguage.CSharp);
		g.BuildCodeModel(UserData.GetDescriptionOfRegisteredTypes()); File.WriteAllText(argv[0], g.GenerateSourceCode()); return 0;
	}
#else
	static void Register()
	{
#if GENERATED
		MoonSharp.Generated.GeneratedUserData.RegisterDelegateTypes();
		foreach (Type t in Types) { var d = MoonSharp.Generated.GeneratedUserData.CreateDescriptor(t); if (d != null) UserData.RegisterType(d); else UserData.RegisterType(t, InteropAccessMode.Reflection); }
#elif HARDWIRED
		BindingMatrixHardwired.Hardwired.Initialize(); foreach (Type t in Types) if (UserData.GetDescriptorForType(t, false) == null) { Console.Error.WriteLine("hardwire has no " + t.Name); UserData.RegisterType(t, InteropAccessMode.Reflection); }
#else
		foreach (Type t in Types) UserData.RegisterType(t, InteropAccessMode.Reflection);
#endif
	}
	static int Main(string[] argv)
	{
		// The language version is set by reflection: the tool also builds where a script has one version only.
		System.Reflection.PropertyInfo version = typeof(ScriptOptions).GetProperty("LanguageVersion");
		if (argv.Length == 1 && argv[0] == "versions") { Console.WriteLine(version == null ? "default" : string.Join(" ", Enum.GetNames(version.PropertyType))); return 0; }
		if (argv.Length == 3 && argv[0] == "threads") return Threads.Run(int.Parse(argv[1]), int.Parse(argv[2]), Types, Register);
		if (argv.Length != 2) { Console.Error.WriteLine("usage: BindingMatrix versions | BindingMatrix <version or default> <output file> | BindingMatrix threads <seconds> <threads>"); return 2; }
		if (argv[0] != "default") version.SetValue(Script.DefaultOptions, Enum.Parse(version.PropertyType, argv[0]), null);
		Register();
		var s = new Script(CoreModules.Preset_Complete); var c = new C(); s.Globals["c"] = c; s.Globals["C"] = UserData.CreateStatic<C>(); s.Globals["Shade"] = UserData.CreateStatic<Shade>(); s.Globals["Bits"] = UserData.CreateStatic<Bits>(); s.Globals["Big"] = UserData.CreateStatic<Big>(); s.Globals["Pt"] = UserData.CreateStatic<Pt>();
		s.Globals["csharp"] = (Func<string, string>)(n => { var p = typeof(C).GetProperty(n); if (p != null) return C.F(p.GetValue(c, null)); var f = typeof(C).GetField(n); return C.F(f.GetValue(f.IsStatic ? null : c)); });
		var outp = new List<string>(); s.Globals["emit"] = (Action<string>)(x => outp.Add(x));
		string takers = string.Join(",", typeof(C).GetMethods().Where(m => m.DeclaringType == typeof(C) && !m.IsStatic && !m.IsSpecialName && m.GetParameters().Length == 1 && (m.Name.StartsWith("T") || m.Name.StartsWith("Ov") || m.Name.StartsWith("Par"))).Select(m => m.Name).Distinct().OrderBy(x => x, StringComparer.Ordinal).Select(x => "'" + x + "'"));
		string givers = string.Join(",", typeof(C).GetMethods().Where(m => m.DeclaringType == typeof(C) && !m.IsStatic && !m.IsSpecialName && m.GetParameters().Length == 0 && m.Name.StartsWith("G")).Select(m => m.Name).OrderBy(x => x, StringComparer.Ordinal).Select(x => "'" + x + "'"));
		string props = string.Join(",", typeof(C).GetProperties().Where(p => p.GetIndexParameters().Length == 0).Select(p => p.Name).Concat(typeof(C).GetFields().Where(f => !f.IsLiteral && !f.IsInitOnly && f.Name != "FPt").Select(f => f.Name)).OrderBy(x => x, StringComparer.Ordinal).Select(x => "'" + x + "'"));
		s.DoString(@"
local mt = math.type or function() return 'num' end
local function sh(v, depth) local t = type(v)
  if t == 'number' then return mt(v) .. ':' .. (v ~= v and 'nan' or string.format('%.17g', v))
  elseif t == 'string' then return 's:' .. v
  elseif t == 'table' then if (depth or 0) > 1 then return 'table' end local r = {} for k, x in pairs(v) do r[#r + 1] = sh(k, 2) .. '=' .. sh(x, (depth or 0) + 1) end table.sort(r) return '{' .. table.concat(r, ',') .. '}'
  elseif t == 'userdata' then local ok, str = pcall(tostring, v) return 'ud:' .. (ok and str or '?')
  else return t == 'function' and 'function' or tostring(v) end end
local function res(ok, ...) if not ok then return 'ERR ' .. tostring((...)):gsub('^[^:]*:%([%d,%-]+%): ', '') end local r = {} for i = 1, select('#', ...) do r[i] = sh((select(i, ...))) end return table.concat(r, ' ; ') end
function try(f, ...) return res(pcall(f, ...)) end
local function call1(m) return load('return function(c, v) return c:' .. m .. '(v) end')() end local function call0(m) return load('return function(c) return c:' .. m .. '() end')() end local function getp(p) return load('return function(c) return c.' .. p .. ' end')() end local function setp(p) return load('return function(c, v) c.' .. p .. ' = v end')() end
local big = 9007199254740993
V = { n = 0 } local function add(name, v) V.n = V.n + 1 V[V.n] = { name, v } end
add('0', 0) add('1', 1) add('-1', -1) add('3.0', 3.0) add('2.5', 2.5) add('-0.0', -0.0) add('0.1', 0.1) add('127', 127) add('128', 128) add('255', 255) add('256', 256) add('-129', -129) add('65', 65) add('65536', 65536)
add('2^31-1', 2147483647) add('2^31', 2147483648) add('-2^31', -2147483648) add('2^32', 4294967296) add('2^53', 2^53) add('2^53+1', big) add('maxint', 9223372036854775807) add('2^63', 2^63) add('-2^63', -2^63) add('2^64', 2^64) add('1e100', 1e100) add('1e-320', 1e-320) add('3.4e38', 3.4e38) add('1e39', 1e39)
add('nan', 0/0) add('inf', 1/0) add('-inf', -1/0) add('str 5', '5') add('str 5.0', '5.0') add('str 5.5', '5.5') add('str x', 'x') add('str empty', '') add('str 0x10', '0x10') add('str c', 'c') add('str Light', 'Light') add('true', true) add('false', false) add('nil', nil)
add('table', {}) add('array', { 1, 2.0, 3 }) add('array frac', { 1, 2.5 }) add('array str', { '1', 2 }) add('array big', { big, 256, -1 }) add('dict', { a = 1, b = 2.0 }) add('dict frac', { a = 1.5 }) add('dict num', { [1] = 1, [2.0] = 2.5 }) add('func', function(x) return x end) add('func frac', function(x) return 2.5 end) add('func str', function(x) return '7' end)
add('Shade.Light', Shade.Light) add('Bits.A', Bits.A) add('Big.Huge', Big.Huge) add('c', c) add('pt', Pt.__new(1.5, 2))
local takers = { " + takers + @" }
for _, m in ipairs(takers) do local f1, f0 = call1(m), call0(m) for i = 1, V.n do emit('take ' .. m .. ' ' .. V[i][1] .. ' => ' .. try(f1, c, V[i][2])) end emit('take ' .. m .. ' (none) => ' .. try(f0, c)) end
for _, m in ipairs({ " + givers + @" }) do local f0 = call0(m) emit('give ' .. m .. ' => ' .. try(f0, c)) emit('give ' .. m .. ' then math => ' .. try(function() local v = f0(c) return v + 1, v / 2, v == v, tostring(v), v .. '' end)) end
for _, p in ipairs({ " + props + @" }) do local g, st = getp(p), setp(p) for i = 1, V.n do emit('set ' .. p .. ' ' .. V[i][1] .. ' => ' .. try(function() st(c, V[i][2]) return g(c) end) .. ' | C#: ' .. csharp(p)) end end
local two = { { 1, 2 }, { 1, 2.0 }, { 1.0, 2 }, { 2.5, 1 }, { 1, 2.5 }, { '1', 2 }, { 1, '2' }, { big, 1 }, { 1, nil }, { nil, 1 }, { 2^31, 1 }, { 1, 2^31 }, { 3.0, 3.0 } }
for _, a in ipairs(two) do local n = sh(a[1]) .. ',' .. sh(a[2])
  emit('Ov3 ' .. n .. ' => ' .. try(function() return c:Ov3(a[1], a[2]) end)) emit('Ov10 ' .. n .. ' => ' .. try(function() return c:Ov10(a[1], a[2]) end)) emit('ParI ' .. n .. ' => ' .. try(function() return c:ParI(a[1], a[2]) end)) emit('ParO ' .. n .. ' => ' .. try(function() return c:ParO(a[1], a[2]) end)) emit('ParD ' .. n .. ' => ' .. try(function() return c:ParD('s', a[1], a[2]) end))
  emit('Def ' .. n .. ' => ' .. try(function() return c:Def(a[1], a[2]) end)) emit('Out ' .. n .. ' => ' .. try(function() return c:Out(a[1], 0, a[2]) end)) emit('idx2 ' .. n .. ' => ' .. try(function() return c[{ a[1], a[2] }] end)) emit('Pt.new ' .. n .. ' => ' .. try(function() return Pt.__new(a[1], a[2]):Show() end)) end
emit('Def => ' .. try(function() return c:Def() end)) emit('Def 1 => ' .. try(function() return c:Def(1) end)) emit('Def 4 => ' .. try(function() return c:Def(1, 2, 3, 'x') end)) emit('Def frac third => ' .. try(function() return c:Def(1, 2, 3.5) end)) emit('Ov10 none => ' .. try(function() return c:Ov10() end)) emit('Ov10 three => ' .. try(function() return c:Ov10(1, 2, 3) end)) emit('Ov10 three frac => ' .. try(function() return c:Ov10(1, 2, 3.5) end)) emit('ParI none => ' .. try(function() return c:ParI() end)) emit('ParI table => ' .. try(function() return c:ParI({ 1, 2 }) end)) emit('ParO mixed => ' .. try(function() return c:ParO(1, 2.0, '3', nil, true, big) end))
for i = 1, V.n do local v = V[i][2] local n = V[i][1]
  emit('index ' .. n .. ' => ' .. try(function() return c[v] end)) emit('newindex ' .. n .. ' => ' .. try(function() c[v] = 'val' return c.PString end))
  emit('C.new ' .. n .. ' => ' .. try(function() local x = C.__new(v) return x.V, x.PString end)) emit('c + ' .. n .. ' => ' .. try(function() local x = c + v return x.V, x.PString end)) emit(n .. ' + c => ' .. try(function() local x = v + c return x.V, x.PString end)) emit('c * ' .. n .. ' => ' .. try(function() local x = c * v return x.PString end))
  emit('static STake ' .. n .. ' => ' .. try(function() return C.STake(v) end)) emit('static STakeD ' .. n .. ' => ' .. try(function() return C.STakeD(v) end)) emit('static SInt ' .. n .. ' => ' .. try(function() C.SInt = v return C.SInt end)) emit('static SDouble ' .. n .. ' => ' .. try(function() C.SDouble = v return C.SDouble end))
  emit('pt.I ' .. n .. ' => ' .. try(function() local p = Pt.__new(1.5, 2) p.I = v return p.I, p:Show() end)) emit('pt.L ' .. n .. ' => ' .. try(function() local p = Pt.__new(1.5, 2) p.L = v return p.L, p:Show() end)) emit('pt.X ' .. n .. ' => ' .. try(function() local p = Pt.__new(1.5, 2) p.X = v return p.X, p:Show() end)) emit('pt:Bump ' .. n .. ' => ' .. try(function() local p = Pt.__new(1.5, 2) p:Bump(v) return p:Show() end))
  emit('FPt.I ' .. n .. ' => ' .. try(function() c.FPt = Pt.__new(0.5, 1) local p = c.FPt p.I = v return p.I, c.FPt.I end))
  emit('Fn returns ' .. n .. ' => ' .. try(function() return c:Fn(function(x) return v end) end)) emit('FnD returns ' .. n .. ' => ' .. try(function() return c:FnD(function(x) return v end) end)) emit('FnO returns ' .. n .. ' => ' .. try(function() return c:FnO(function(x) return v end) end)) emit('FnL returns ' .. n .. ' => ' .. try(function() return c:FnL(function() return v end) end)) emit('FnB returns ' .. n .. ' => ' .. try(function() return c:FnB(function() return v end) end))
  emit('Shade[' .. n .. '] => ' .. try(function() return Shade[v] end)) emit('enum == ' .. n .. ' => ' .. try(function() return Shade.Light == v, Big.Huge == v end)) end
emit('consts => ' .. try(function() return C.KInt, C.KDouble, C.KLong, C.RFloat end)) emit('Fn args => ' .. try(function() local a, b, d c:Fn(function(x) a = x return 1 end) c:FnD(function(x) b = x return 1 end) c:FnO(function(x) d = x return 1 end) local e c:Act(function(x) e = x end) return a, b, d, e end))
emit('enum members => ' .. try(function() return Shade.Light, Shade.Dark, Bits.A, Big.Huge, Big.Small end)) emit('enum flags => ' .. try(function() return Bits.flagsOr(Bits.A, Bits.B), Bits.hasAll(Bits.A, Bits.A), Bits.flagsAnd(Bits.A, 3), Bits.flagsOr(1, 2), Bits.flagsOr(1.0, 2.5) end))
emit('unary => ' .. try(function() local x = -c return x.PString end)) emit('compare => ' .. try(function() return c < C.__new(5), c <= C.__new(5), c == c end)) emit('give Pt => ' .. try(function() local p = c:GPt() return p.X, p.I, p.L, p:Show() end))
emit('iterate GEnum => ' .. try(function() local r = {} for v in c:GEnum() do r[#r + 1] = sh(v) end for v in c:GEnumD() do r[#r + 1] = sh(v) end return table.concat(r, ',') end))
");
		File.WriteAllLines(argv[1], outp); Console.Error.WriteLine(outp.Count + " results, descriptor of C: " + UserData.GetDescriptorForType(typeof(C), false).GetType().Name); return 0;
	}
#endif
}
