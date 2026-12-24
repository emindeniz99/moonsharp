-- select, table.concat, table.unpack, table.remove and string.char convert a number that no int holds
-- with a plain C# cast. .NET 8 on x64 gives the most negative int; .NET 9 and later, and ARM64, saturate.
-- So the same script gives different results on the .NET 8 host and on the .NET 10 runtime (the browser
-- build's runtime), on one machine. Run the same build with DOTNET_ROLL_FORWARD=LatestMajor to see the second column.
-- Expected (Lua 5.2.4, x86-64), one value per line:  false | true "" | 2 | true nil | 0
-- Actual, this fork on .NET 8 (x64):                  false | true "" | 2 | true nil | 0
-- Actual, this fork on .NET 10 (x64):                 true | false invalid value (nil) at index 4 in table for 'concat' | 3 | false bad argument #1 to 'remove' (position out of bounds) | 63
print((pcall(select, 2^31, "a")))
print(pcall(table.concat, {"a", "b", "c"}, ",", 1, 2^32))
print(select("#", table.unpack({10, 20, 30}, 2^63, 1)))
print(pcall(table.remove, {}, 1e100))
print(string.byte(string.char(2^53)))
