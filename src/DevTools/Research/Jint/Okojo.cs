// games.js with Okojo on .NET 10: package Okojo.JavaScript.Embedding 0.2.0-preview.2. The commands are those of ../Rivals/src/Jint.cs.
using System; using System.Diagnostics; using System.IO; using Okojo.JavaScript; using Okojo.JavaScript.Embedding;
static class App { static void Main(string[] a) { bool check = a[0] == "check"; int reps = check ? 1 : int.Parse(a[2]); double scale = check ? 0.05 : double.Parse(a[3], System.Globalization.CultureInfo.InvariantCulture);
 using var rt = JsRuntime.CreateBuilder().Build(); var realm = rt.MainRealm; realm.Execute("globalThis.G = " + File.ReadAllText(a[1])); var names = realm.Eval("Object.keys(G).join(',')").ToString().Trim('"').Split(',');
 foreach (var n in names) { var f = realm.Eval("G." + n); double steps = Math.Max(1, Math.Floor(realm.Eval("G." + n + ".steps").NumberValue * scale)); JsValue arg = realm.Eval(steps.ToString("F0")); var r = realm.Call(f, JsValue.Undefined, arg);
  if (check) { Console.WriteLine(n + "\t" + (r.IsNumber ? r.NumberValue.ToString("G10") : "nil")); continue; }
  var t = new double[reps]; for (int i = 0; i < reps; i++) { long s = Stopwatch.GetTimestamp(); realm.Call(f, JsValue.Undefined, arg); t[i] = (Stopwatch.GetTimestamp() - s) * 1e9 / Stopwatch.Frequency / steps; } Array.Sort(t); Console.WriteLine($"{n}\t{t[0]:F1}\t{t[reps / 2]:F1}"); } } }
