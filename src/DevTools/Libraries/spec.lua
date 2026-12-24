-- spec.lua ROCKSPEC: the modules of a rockspec, "name<TAB>file" per line, and its licence. The rockspec runs
-- with an empty environment.
local env = {}
assert(loadfile(arg[1], "t", env))()
print("license", env.description and env.description.license or "")
local b = env.build or {}
local function list(t) for k, v in pairs(t or {}) do if type(v) == "string" and v:match("%.lua$") then print("module", k, v) end end end
list(b.modules) list(b.install and b.install.lua)
