# What a bound C# type costs

`size.py` writes a game of 50 classes with members of one kind, compiles it as NativeAOT code with and without generated
bindings, and prints the difference for each type or member. Without bindings the program calls every member itself, so both
contain the classes. The numbers come from the object file of the compiler: no runtime, no order of the linker, so two runs
give the same.
That is not IL2CPP: the two write different code for the same C#, so read these numbers as proportions, or use the second way below.

```sh
export WORK=/tmp/bindingsize   # a scratch folder, several hundred MB
python3 src/DevTools/Research/BindingSize/size.py $WORK --size                     # all kinds, 9 minutes
python3 src/DevTools/Research/BindingSize/size.py $WORK --size game 'int property'  # some
python3 src/DevTools/Research/BindingSize/size.py $WORK --size --rid linux-arm64 game
python3 src/DevTools/Research/BindingSize/size.py $WORK-old --size --root ../other-checkout game
```

As IL2CPP code, with Unity's own files ([UnityLocal](../UnityLocal/README.md)): `--sources` writes the programs only.

```sh
python3 src/DevTools/Research/BindingSize/size.py $WORK/cs --sources
for v in bound plain; do
  src/DevTools/Research/UnityLocal/size.sh DATA $WORK/il2cpp game-$v x64 Minimal $WORK/cs/game-$v/Game.cs
done
```

What one more class adds: the programs with 101 and with 1, bound less plain, by 100. Take many classes, as the compressed size jumps
by a few KB with the order of the code.

```sh
for v in bound plain; do for n in 1 101; do
  python3 src/DevTools/Research/BindingSize/classes.py $n $v > $WORK/$v$n.cs
  src/DevTools/Research/UnityLocal/size.sh DATA $WORK/il2cpp $v$n x64 Experimental $WORK/$v$n.cs
done; done
```

`game` is 50 types with 23 members each of all kinds. ARM64 needs no ARM64 machine and no cross linker: the script takes the
object file and does not mind that the link fails. Needs the .NET SDK, clang and `readelf`.

Cited by [2026-12-25-binding-size.md](../../../../docs/research/2026-12-25-binding-size.md).
