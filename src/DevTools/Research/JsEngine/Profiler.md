# Which script function takes the time?

## Design

1. **The clock samples.** A thread wakes each millisecond and sets `m_Countdown`, which the loop counts down anyway, to 0. The script then looks after its limits at its next jump back or call, and the
   profiler looks at the stack there. A count of jumps would be no clock: a call into C# of 5 ms is one count. Without threads (WebGL) the count has to do.
2. **Where between two checks?** The loop checks only at jumps back and calls, so all samples would be on the last line of a loop, and a small function without a loop would never be seen. The profiler
   walks from the check back to the one before it, through the functions that were called and have returned (their frames are still in the array), and takes one of those instructions at random.
3. **C#** is an entry of its own. The loop checks after each function of C#, so a sample that came late at such a place is the time of that function.
4. **Time** is that of the script only: from the entry of a call from C# to its end. Each sample gets what has passed since the last one, so the sum is right however rare the samples are.
5. **Garbage** is free too: the engine counts bytes down for its memory limit, and passes the same check when they are used up. The profiler gives it 128 KB at a time, so there is a sample for each 128 KB.
6. **Off**, there is nothing: one field that the debugger has already is asked at the check, every 16,384 jumps, and at the begin and the end of a call from C#.
7. **Out** come a text with functions, lines and garbage, and a `.cpuprofile` for Chrome and VS Code.
8. From moonsharp's `ScriptProfiler`: time accounts that go on over the calls of the frames, no line for the unseen, and to say where the numbers mislead. New are the clock, lines and garbage.
9. **Unity's Profiler** gets a marker with the class name around each `update`, in the editor and in development builds.
10. The code is in a class that the linker takes out of a game that does not call `StartProfiling`, as for the debugger.
