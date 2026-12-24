-- ci.yml: moonsharp ci-args.lua a "b c" --time-limit
local first, second, third = ...
assert(select('#', ...) == 3 and first == 'a' and second == 'b c' and third == '--time-limit')
assert(#arg == 3 and arg[1] == 'a' and arg[2] == 'b c' and arg[3] == '--time-limit')
assert(arg[0]:match('ci%-args%.lua$'))
print('arguments: ok')
