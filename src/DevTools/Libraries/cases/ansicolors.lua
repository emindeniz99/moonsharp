local colors = require 'ansicolors'
local function show(s) return (s:gsub('\27', 'ESC')) end
print(show(colors('%{red}hello%{reset} world')))
print(show(colors('%{bright blue underline}title%{reset}')), show(colors.noReset('%{greenbg}x')))
print(show(colors('plain')), show(tostring(colors.red)), pcall(colors, '%{nosuchcolor}x'))
