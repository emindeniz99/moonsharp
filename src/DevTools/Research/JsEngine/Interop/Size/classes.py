# classes.py js|lua COUNT exported|plain: a program with COUNT classes of eight members each, for size.sh.
import sys
engine, count, exported = sys.argv[1], int(sys.argv[2]), sys.argv[3] == 'exported'
mark = ('[JsEngine.JsExport] ' if engine == 'js' else '[MoonSharp.Interpreter.MoonSharpUserData] ') if exported else ''
print(mark + 'public struct Place { public float x, y, z; }')
for k in range(count):
    print(mark + '''public partial class Unit%d
{
	public int Hp { get; set; }
	public float Speed { get; set; }
	public string Name { get; set; }
	public Place Position { get; set; }
	public Unit%d Target { get; set; }
	public int Hit(int damage) { return Hp -= damage; }
	public bool IsNear(Place other, float distance) { return Position.x - other.x < distance; }
	public void Say(string text) { Name = text; }
}''' % (k, (k + 1) % count))
print('static class Program\n{\n\tstatic void Main()\n\t{')
if engine == 'js':
    print('\t\tvar engine = new JsEngine.Engine();')
    if exported:
        print('\t\tJsEngine.JsExports.AddTo(engine);')
    print('\t\tSystem.Console.WriteLine(engine.Run("' + ('const u = new Unit0(); u.hp = 9; u.hit(2)' if exported else '7') + '").AsNumber());')
else:
    if exported:
        print('\t\tMoonSharp.Generated.GeneratedUserData.RegisterAll();')
    print('\t\tvar script = new MoonSharp.Interpreter.Script();')
    if exported:
        print('\t\tscript.Globals["u"] = new Unit0();')
    print('\t\tSystem.Console.WriteLine(script.DoString("' + ('u.Hp = 9 return u:Hit(2)' if exported else 'return 7') + '").Number);')
print('\t}\n}')
