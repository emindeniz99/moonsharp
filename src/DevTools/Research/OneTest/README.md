# Single unit tests

`DotNetCoreTestRunner` runs the whole suite. This runs the test methods you name, so one test takes seconds. It takes
tests without parameters and calls no set-up method. No note cites it.

```sh
dotnet build -c Release src/TestRunners/DotNetCoreTestRunner
dotnet build -c Release src/DevTools/Research/OneTest -o /tmp/onetest
dotnet /tmp/onetest/OneTest.dll src/TestRunners/DotNetCoreTestRunner/bin/Release/net8.0 Calls_SeveralResultsMatchThoseOfACSharpFunction
```

`MOONSHARP_ALLOC_REPORT=1` makes the allocation tests print what they measure.
