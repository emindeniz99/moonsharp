-- "\z" skips the whitespace that follows it in the source. On this fork it also
-- swallows the whitespace that follows a later escape (\n \r \t \b \f \v or a
-- backslash-newline) when that escape comes right after the skipped whitespace.
-- The string constant silently loses characters.
--
-- Expected (Lua 5.2.4):
--   <10><32><32>x
--   <9><32><32>y
--   a<10><32><32>b
--   <11><32>c
-- Actual (this fork):
--   <10>x
--   <9>y
--   a<10>b
--   <11>c
local function show(s)
  print((s:gsub(".", function(c)
    local b = c:byte()
    if b < 33 or b > 126 then return "<" .. b .. ">" end
  end)))
end
show("\z   \n  x")
show("\z\t  y")
show("a\z
      \n  b")
show("\z \v c")
