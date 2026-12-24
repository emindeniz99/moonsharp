/** @noSelfInFile */
/** @customConstructor Player.__new */
declare class Player {
    constructor(name: string);
    readonly Name: string; Hp: number; Position: Vec3; Mood: Mood; readonly Friend: Player | undefined;
    Hit(n: number): number; Say(s?: string): string; Items(): number[]; Find(this: this, name: string): LuaMultiReturn<[boolean, number]>;
    Each(f: (n: number) => number): number; Scores(): LuaTable<string, number>; Later(f: () => void): void;
    readonly Died: { add(this: void, f: (sender: Player, args: unknown) => void): void; remove(this: void, f: (sender: Player, args: unknown) => void): void };
    static Count(this: void, a: number, b: number): number; static Max: number;
}
/** @customConstructor Vec3.__new */
declare class Vec3 { constructor(x: number, y: number, z: number); X: number; Y: number; Z: number; readonly Length: number; __add: LuaAdditionMethod<Vec3, Vec3>; }
declare enum Mood { Calm, Angry }
declare function print(...a: any[]): void;
declare function roll(sides: number): number;
