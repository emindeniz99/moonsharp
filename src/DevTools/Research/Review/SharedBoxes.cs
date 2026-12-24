using System; using System.Reflection; using System.Threading; using MoonSharp.Interpreter;
public class Host {
  public object Tag;
  public void Lock2(object a, object b) { lock (a) { Thread.Sleep(200); lock (b) { } } }
  public void Poke(object flag) { typeof(bool).GetField("m_value", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(flag, false); }
  public string Show(bool b) => b ? "yes" : "no";
}
class P { static void Main() {
  UserData.RegisterType<Host>(InteropAccessMode.Reflection);
  var h1 = new Host(); var h2 = new Host(); var s1 = new Script(); var s2 = new Script(); s1.Globals["h"] = h1; s2.Globals["h"] = h2;
  s1.DoString("h.Tag = true"); s2.DoString("h.Tag = true"); Console.WriteLine("same box in two Scripts: " + ReferenceEquals(h1.Tag, h2.Tag));
  var t1 = new Thread(() => s1.DoString("h:Lock2(true, false)")) { IsBackground = true }; var t2 = new Thread(() => s2.DoString("h:Lock2(false, true)")) { IsBackground = true };
  t1.Start(); t2.Start(); Console.WriteLine(t1.Join(5000) && t2.Join(5000) ? "both calls returned" : "DEADLOCK: both threads blocked after 5 s");
  var s3 = new Script(); s3.Globals["h"] = new Host(); var s4 = new Script(); s4.Globals["h"] = new Host();
  s3.DoString("h:Poke(true)"); Console.WriteLine("other Script after Poke: h:Show(true) = " + s4.DoString("return h:Show(true)").String + ", h.Tag = true stores " + s4.DoString("h.Tag = true; return tostring(h.Tag)").String);
  Environment.Exit(0);
} }
