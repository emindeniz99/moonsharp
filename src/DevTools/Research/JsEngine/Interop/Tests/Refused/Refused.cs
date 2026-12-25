using System.Collections.Generic;
using System.Threading.Tasks;
using JsEngine;

[assembly: JsExport(typeof(System.Version), Only = new[] { "Major", "Nothing" })]
[assembly: JsExport(typeof(System.Object))]

[JsExport]
public class Refused
{
	public void Ref(ref System.Action a) { }
	public Task Out(out int a) { a = 0; return null; }
	public void Params(params int[] a) { }
	public void Generic<T>(T a) { }
	public List<System.Action> List() { return null; }
	public int[,] Table() { return null; }
	public Dictionary<string, int> Map() { return null; }
	public List<Other> Others() { return null; }
	public Task<Other> Task() { return null; }
	public Task Ready { get; }
	public void Wait(Task t) { }
	public Other Other;
	public int this[int k] { get { return k; } }
	public System.Action Result() { return null; }
	public decimal Money { get; set; }
	public int Same { get; set; }
	public int same() { return 1; }
	public int Fine() { return 1; }
}

public class Other { }
[JsExport] public struct WithText { public string Text; }
[JsExport] public class OfT<T> { }

namespace Named { [JsExport] public class Twice { } }
namespace Twin { [JsExport] public class Twice { } }
