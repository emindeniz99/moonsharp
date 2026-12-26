# What of .NET the package uses

[`members.txt`](../members.txt) has the 798 types and members of .NET that the package uses, with their whole signatures. Each is in the class libraries of Unity 2021.3.45f2, 2022.3.62f3
and 6000.0.85f1, those of the editor and of players (`unityjit-linux` and `unityaot-linux`; those for other systems were not looked at). `Unity/check.sh` fails when the code uses
one that is not in the list. A compiler with the references of `netstandard2.1` does not see this: they say what a runtime should have, and Mono 6.8 of Debian has the indexer
of `ReadOnlySpan` with another signature. To write the list anew, take the folders out of the editors' images ([UnityLocal](../../../UnityLocal/README.md)) and run

```sh
D=opt/unity/Editor/Data/MonoBleedingEdge/lib/mono
UNITY_LIBRARIES=2021.3/$D/unityaot-linux,2022.3/$D/unityaot-linux,6000.0/$D/unityaot-linux Unity/check.sh
```
