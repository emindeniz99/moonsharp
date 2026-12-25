# The tests of other engines

`run.py` runs the tests that V8, JavaScriptCore and SpiderMonkey keep for themselves on this engine, and Node judges: a test counts against this engine only when it fails here and passes in Node.

```sh
python3 Tests/engine-tests/run.py -- dotnet out/app.dll                 # all three, about six minutes
python3 Tests/engine-tests/run.py --again -- dotnet out/app.dll         # only those of expected.txt, about one
python3 Tests/engine-tests/run.py v8 --only regress/ --show 50 -- ...   # a part, with what each says
```

| Option | What it does |
|---|---|
| `--write` | Writes `expected.txt`, the list of what fails in this engine alone. The list only gets shorter: a run fails when something is not in it |
| `--both`, `--slow` | Also names what fails in both engines, and what takes more than a second or 256 MB |
| `--out FILE` | What fails, with the whole message |

The files are downloaded once, read only and by commit (`SETS` in `run.py`), into `JS_ENGINES` (`~/.cache/js-engine-tests`). None of them is in this repository. For each cause that they showed there is a test of
our own in `../engines.js` or `../sparse.js`.

Left out is what needs something else than the language: functions of the shell or of the engine (`%OptimizeFunctionOnNextCall` and what else is only a hint does nothing here, so those files stay), WebAssembly, `Intl`,
`Temporal`, workers, another realm, modules, options of the engine, and `f.caller` and `f.arguments`, which this engine does not have on purpose ([README](../../README.md)).

## Results

With 71d2a2cf0 and Node 22.24:

| | Files run | Pass | Fail in Node too | Fail in this engine alone | More than a second | More than 256 MB | Exceptions of .NET |
|---|---:|---:|---:|---:|---:|---:|---:|
| V8, `test/mjsunit` | 6,563 | 6,129 | 290 | 106 | 18 | 20 | 0 |
| JavaScriptCore, `JSTests/stress` | 4,954 | 4,049 | 785 | 60 | 47 | 13 | 0 |
| SpiderMonkey, `js/src/jit-test` | 5,222 | 4,352 | 827 | 29 | 9 | 5 | 0 |

## What still fails

The most of `expected.txt` is one of these, and none is planned:

- The words of an error, or the lines of `error.stack`, where a test compares them with those of its engine.
- A limit that is another one here: how deep code may nest, how long a function may be, how large a buffer or a regular expression is, how many arguments fit.
- `toLocaleString` with a language, which is `Intl`.
- A setter for an element on `Array.prototype` or `Object.prototype` that a write into a hole should call ([README](../../README.md)).
- What the newest standard says and Node does not yet: `byteLength` of a `DataView` without its buffer is 0; the text of a key before the target of a pattern is looked for.
