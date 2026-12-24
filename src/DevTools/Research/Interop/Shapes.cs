// Members of every shape that C# allows and random types do not have. shapes.lua uses them; .NET 8 only, for the language features.
#if NET8_0_OR_GREATER
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using MoonSharp.Interpreter;
using MoonSharp.Interpreter.Interop;

[assembly: MoonSharpUserDataTypes(typeof(Shapes.G2<int,string>), typeof(Shapes.Rec), typeof(Shapes.RS), typeof(Shapes.Outer.In), typeof(Shapes.IDef), typeof(Shapes.Abs), typeof(Shapes.StC), typeof(Shapes.Lots), typeof(Shapes.@class), typeof(Shapes.RecS), typeof(Shapes.Impl),
	typeof(Shapes.GI<Shapes.EU>), typeof(Shapes.Outer.PS2), typeof(Shapes.D1), typeof(Shapes.D2), typeof(Shapes.Ovr), typeof(Shapes.Circle), typeof(Shapes.Named), typeof(Shapes.DecimalOrDouble))]

namespace Shapes
{
	public enum EU : ulong { Z, M = ulong.MaxValue }
	public enum EN : short { Neg=-5, @default=1 }
	public class G2<T,U>
	{
		public T A;
		public U B{get;set;}
		public class N { public T X; }
		public virtual U M(T a, U b=default)=>b;
		public T this[U u]=>A;
		public static T St=default;
		public Dictionary<T,U> D=new();
		public Func<T,U> F;
		public (T a, U b) Tup(T a, U b)=>(a,b);
		public event Action<U> Ev;
		public void Go(U u)=>Ev?.Invoke(u);
	}
	public class GI<T> where T: struct
	{
		public T V;
		public T? Nv;
		public T Rt(T a)=>a;
		public T? Rn(T? a=null)=>a;
		public T[] Ar(params T[] a)=>a;
		public void O(ref T a, out T? b){b=a;}
		public T Def(T a=default)=>a;
	}
	public record Rec(int X, string Y="yy") { public int Z{get;init;}=3; }
	public record struct RecS(int X, double Y);
	public readonly struct RS
	{
		public readonly int X;
		public RS(int x){X=x;}
		public int Dbl()=>X*2;
		public RS Add(in RS o)=>new RS(X+o.X);
		public static RS operator+(in RS a, in RS b)=>a.Add(b);
		public override string ToString()=>"RS"+X;
	}
	public partial class Outer
	{
		public partial struct In
		{
			public int V;
			public int Inc()=>++V;
			public void Set(int v){V=v;}
			public int P{get=>V;set=>V=value*2;}
			public int this[int i]{get=>V+i;set=>V=value+i;}
			public readonly int Ro()=>V;
			public static In Mk(int v)=>new In{V=v};
			public In Self()=>this;
			public void Swap(ref In o){var t=this;this=o;o=t;}
			public override string ToString()=>"In"+(V++);
			public override bool Equals(object o)=>o is In i&&i.V==V;
			public override int GetHashCode()=>1;
		}
		public struct PS2 : IComparable<PS2>, IDisposable
		{
			public int Q;
			public void Dispose(){Q=-1;}
			public int CompareTo(PS2 o)=>Q.CompareTo(o.Q);
			public int Bump()=>++Q;
			public int Pq{get=>Q;set=>Q=value;}
		}
		protected class Prot{}
		internal class Intr{ }
	}
	public interface IDef { int A(); int B()=>A()+1; string C{get;} static int S(int x)=>x*3; }
	public class Impl : IDef
	{
		public int A()=>5;
		string IDef.C=>"expl";
		public string C=>"pub";
		public int this[params int[] a]{get=>a.Length;set{Got=a.Length*100+value;}}
		public int Got;
		[IndexerName("Item")] public string this[string a, int b=7]{get=>a+b;}
	}
	public abstract class Abs
	{
		protected Abs(int x){}
		public abstract int F();
		public static Abs Make()=>new D();
		class D:Abs{ public D():base(1){} public override int F()=>8; public int Hidden()=>9; }
	}
	public static class StC
	{
		public const string K="k\"\n\\";
		public static int N;
		public static int Ext(this string s)=>s.Length;
		public static string J(params int[][] a)=>string.Join("|",a.Select(x=>string.Join(",",x)));
		public static string Obj(params object[] a)=>a==null?"null":a.Length+string.Join(",",a.Select(x=>x??"nil"));
	}
	public class @class
	{
		public int @int=3;
		public string @event(int @params, string @out="q")=>@params+@out;
		public int été{get;set;}=2;
		public int _x=1;
		public bool @true=>true;
	}
	public class Lots
	{
		public string Dv(char a='\'', string b="q\"\\\n\0é", double c=double.NaN, double d=-0.0, float e=float.NegativeInfinity, decimal f=-1.50m, long g=long.MinValue, ulong h=ulong.MaxValue, EU i=EU.M, EN j=EN.Neg, EU k=(EU)77, char l='\uffff', double m=double.Epsilon)=>FormattableString.Invariant($"{a}{b}{c}{1/d}{e}{f}{g}{h}{i}{j}{k}{(int)l}{m:R}");
		public string Dn(int? a=5, EN? b=EN.@default, RS c=default, DateTime d=default, object e=null, string f=null, bool? g=true, StringBuilder h=null, int[] i=null)=>$"{a}{b}{c}{d.Year}{e}{f}{g}{h}{i==null}";
		public string Opt([Optional] int a, [Optional, DefaultParameterValue(9)] int b, [Optional] object c)=>a+"/"+b+"/"+(c==null?"null":c==Type.Missing?"missing":c.ToString());
		public ref int RefR()=>ref x;
		int x=4;
		public ref readonly int RefRo=>ref x;
		public nint Ni(nint a)=>a;
		public Task<int> Tk()=>Task.FromResult(3);
		public dynamic Dy(dynamic a)=>a;
		public (int,string) Tu((int,string) a)=>a;
		public ReadOnlySpan<char> Sp(ReadOnlySpan<char> a)=>a;
		public string Cl([CallerMemberName] string m="none", [CallerLineNumber] int l=0)=>m+l;
		[Obsolete("x",true)] public int Ob()=>1;
		[Obsolete] public int Ob2{get;set;}
		public int In(in int a)=>a+1;
		public string In(in string a)=>a;
		public void OutOnly(out int a, out string b){a=1;b="b";}
		public int RefMany(ref int a, ref string b, ref RS c, ref object d, ref int? e, ref KeyValuePair<int,int> k){a++;b+="!";c=c.Add(c);d=null;e=null;return a;}
		public string Mix(int a, out int b, int c, ref int d, params string[] e){b=a+c;d*=2;return e.Length+"";}
		public IEnumerable<int> It(){yield return 1;}
		public string Nu(string? a, List<string?>? b)=>a??"null";
		public T Gen<T>(T a)=>a;
		public string Gen(int a)=>"int"+a;
		public void Act(Action<int,int,int,int> a)=>a(1,2,3,4);
		public int Fn(Func<int,int,int,int,int> a)=>a(1,2,3,4);
		public void Big(Action<int,int,int,int,int> a){}
		public string Del(MyD d){ int z=1; return "x"; }
		public string Cmp(Comparison<int> c)=>c(1,2).ToString();
		public string Pred(Predicate<string> p)=>p("a").ToString();
		public string Conv(Converter<int,string> c)=>c(3);
		public string Lz(Lazy<int> l)=>"lz";
		public object Bx(object o)=>o?.GetType().Name;
		public string Ch(char c)=>((int)c).ToString();
		public byte[] By(byte[] b)=>b;
		public IDictionary<string,object> Id(IDictionary<string,object> d)=>d;
		public object[] Oa(object[] o)=>o;
		public DynValue[] Da(DynValue[] o)=>o;
		public Table Tb(Script s, Table t)=>t??new Table(s);
		public Type Ty(Type t)=>t;
	}
	public delegate void MyD(ref int x);
	public class D1
	{
		public virtual int P{get;set;}
		public virtual int M(int a, int b=2)=>a+b;
		public int H=1;
		public virtual int this[int i]=>i;
		public string Same()=>"D1";
		protected virtual int Pr()=>1;
		[MoonSharpVisible(true)] protected virtual int Vis()=>7;
		[MoonSharpHidden] public virtual int Hid()=>8;
	}
	public class D2 : D1
	{
		public override int P{get=>base.P+1;}
		public override int M(int a, int b=5)=>a*b;
		public new string H="n";
		public override int this[int i]=>i*2;
		public string this[string s]=>s;
		public new int Same()=>3;
		protected override int Vis()=>17;
		public override int Hid()=>18;
	}
	public class OB { public virtual string F(int a)=>"b"+a; public virtual object Cov()=>"o"; }
	public class Ovr : OB
	{
		public override string F(int a)=>"o"+a;
		public string F(long a)=>"l"+a;
		public string F(object a)=>"obj";
		public override string Cov()=>"s";
	}
	public class Shape { public virtual string Size(int x) { return "int" + x; } }
	public class Circle : Shape { public override string Size(int x) { return "ov" + x; } public string Size(long x) { return "long" + x; } }
	public class Named { public string Name(int n) { return "n" + n; } }
	public class DecimalOrDouble { public decimal Abs(decimal x) { return x; } public double Abs(double x) { return x; } }

	static class All
	{
		public static readonly Type[] Types = { typeof(G2<int,string>), typeof(Rec), typeof(RS), typeof(Outer.In), typeof(IDef), typeof(Abs), typeof(StC), typeof(Lots), typeof(@class), typeof(RecS), typeof(Impl),
			typeof(GI<EU>), typeof(Outer.PS2), typeof(D1), typeof(D2), typeof(Ovr), typeof(Circle), typeof(Named), typeof(DecimalOrDouble) };
	}
}
#endif
