using System.Collections.Generic;
using System.Threading.Tasks;
using JsEngine;

[JsExport]
public class Refused
{
	public void Ref(ref int a) { }
	public void Out(out int a) { a = 0; }
	public void Params(params int[] a) { }
	public void Generic<T>(T a) { }
	public List<System.Action> List() { return null; }
	public int[,] Table() { return null; }
	public Dictionary<string, int> Map() { return null; }
	public List<Other> Others() { return null; }
	public Task Task() { return null; }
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
