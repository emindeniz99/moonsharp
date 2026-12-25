# The delete of the stack engine

Prepared and not done: [the page](../../../../docs/research/2026-12-25-one-engine.md) says what goes, what it saves, which tests go or change and what a
host sees. The owner decides when.

| File | What it is |
|---|---|
| `delete.txt` | Every line that goes, for each file with the hash of the file that the numbers are of, and the 114 lines that come in their place |
| `delete.py` | Applies it to this checkout. It changes nothing when one of the files is another; its first lines say what to do then |

```sh
python3 src/DevTools/Research/OneEngine/delete.py
dotnet build -c Release src/TestRunners/DotNetCoreTestRunner   # builds; the tests that fail are those of the page
```
