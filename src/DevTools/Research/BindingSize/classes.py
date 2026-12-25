# classes.py COUNT bound|plain: writes a program with COUNT classes of eight members each, for UnityLocal/size.sh (README.md).
import sys

count, mark = int(sys.argv[1]), '[MoonSharp.Interpreter.MoonSharpUserData] ' if sys.argv[2] == 'bound' else ''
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
if mark:
    print('\t\tMoonSharp.Generated.GeneratedUserData.RegisterAll();')
print('\t\tvar script = new MoonSharp.Interpreter.Script();')
if mark:
    print('\t\tscript.Globals["u"] = new Unit0();')
print('\t\tSystem.Console.WriteLine(script.DoString("' + ('u.Hp = 9 return u:Hit(2)' if mark else 'return 7') + '").Number);\n\t}\n}')
