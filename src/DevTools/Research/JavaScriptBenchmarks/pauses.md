# How long the collector stops a game: all rows

Our engine at `e6af7f8c2` with IL2CPP of Unity 6000.0, 2026-12-25, one core of a shared x64 server, seven processes for each number, by `pauses.py`. [README.md](README.md#pauses) says what it means. In the rows with 10,000 moves the usual frame itself varies by more than 1 ms, so that column says nothing there.

| Living, MB | Moves a frame | Dead objects a frame | Setting | Longest stop, ms: median (from, to) | Frames of 3,000 over 1 ms | Collections | GC.Collect(), ms | Usual frame, ms | Memory at the end, MB |
|---:|---:|---:|---|---:|---:|---:|---:|---:|---:|
| 6 | 200 | 1,000 | incremental | 3.0 (2.7, 3.7) | 11 | 224 | 2.0 | 0.13 | 6 |
| 6 | 200 | 1,000 | whole | 2.4 (1.8, 5.9) | 72 | 72 | 1.9 | 0.10 | 6 |
| 6 | 200 | 1,000 | no collector | 0.3 (0.2, 0.7) | 0 | 0 | 1.9 | 0.13 | 331 |
| 21 | 200 | 1,000 | incremental | 6.2 (6.1, 6.2) | 7 | 55 | 10.4 | 0.16 | 25 |
| 21 | 200 | 1,000 | whole | 11.9 (11.4, 14.7) | 14 | 14 | 10.3 | 0.12 | 42 |
| 21 | 200 | 1,000 | no collector | 0.2 (0.2, 0.3) | 0 | 0 | 10.4 | 0.14 | 346 |
| 61 | 200 | 1,000 | incremental | 6.4 (6.3, 6.7) | 21 | 18 | 41.9 | 0.23 | 72 |
| 61 | 200 | 1,000 | whole | 57.8 (40.7, 59.8) | 7 | 7 | 39.9 | 0.17 | 82 |
| 61 | 200 | 1,000 | no collector | 0.2 (0.1, 0.5) | 0 | 0 | 34.2 | 0.20 | 386 |
| 21 | 0 | 1,000 | incremental | 6.1 (6.1, 6.2) | 9 | 55 | 10.0 | 0.10 | 24 |
| 21 | 0 | 1,000 | whole | 15.6 (10.1, 16.1) | 14 | 14 | 9.8 | 0.08 | 42 |
| 21 | 2,000 | 1,000 | incremental | 6.2 (6.1, 6.3) | 6 | 55 | 10.2 | 0.53 | 25 |
| 21 | 2,000 | 1,000 | whole | 12.4 (11.9, 13.2) | 14 | 14 | 10.1 | 0.43 | 42 |
| 21 | 200 | 100 | incremental | 1.1 (1.0, 1.3) | 1 | 5 | 10.3 | 0.05 | 24 |
| 21 | 200 | 100 | whole | 11.4 (11.2, 12.4) | 1 | 1 | 10.3 | 0.04 | 32 |
| 21 | 200 | 5,000 | incremental | 6.4 (6.3, 6.5) | 56 | 274 | 9.9 | 0.61 | 22 |
| 21 | 200 | 5,000 | whole | 16.6 (15.1, 17.7) | 74 | 74 | 10.6 | 0.47 | 42 |
| 61 | 10,000 | 1,000 | incremental | 6.7 (6.3, 9.4) | 425 | 18 | 42.4 | 3.09 | 72 |
| 61 | 10,000 | 1,000 | whole | 82.3 (51.1, 99.5) | 855 | 7 | 41.0 | 2.49 | 82 |

| 10,000 of | Bytes each | Whole, in the order of the memory, ms | Whole, mixed, ms | GC.Collect() in the incremental build, mixed, ms |
|---|---:|---:|---:|---:|
| a number, only its place in the list | 15 | 0.014 | 0.015 | 0.015 |
| {} | 129 | 0.176 | 0.477 | 0.458 |
| { x, y } | 129 | 0.171 | 0.487 | 0.468 |
| { a .. d } with 4 texts | 129 | 0.221 | 0.657 | 0.671 |
| { a .. h } | 243 | 0.363 | 1.177 | 1.206 |
| [1, 2, 3, 4] | 210 | 0.398 | 1.224 | 1.219 |
| an array of 100 numbers | 2,144 | 4.921 | 8.913 | 8.871 |
| a Float64Array of 100 | 1,607 | 0.864 | 2.092 | 1.925 |
| a text of 20 characters | 96 | 0.087 | 0.122 | 0.116 |
| a function that sees one variable | 193 | 0.297 | 0.996 | 0.964 |
| a Map with 2 entries | 646 | 1.007 | 3.722 | 3.837 |
| a thing of the game: 8 objects and a text | 1,869 | 6.694 | 16.382 | 15.881 |
