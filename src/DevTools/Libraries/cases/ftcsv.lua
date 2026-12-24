local ftcsv = require 'ftcsv'
local rows, headers = ftcsv.parse('name,price,note\nsword,10,"sharp, long"\nshield,5.5,"says ""hi"""\n"two\nlines",1,\n', ',', { loadFromString = true })
print(#rows, table.concat(headers, '|'))
for i, row in ipairs(rows) do print(i, row.name, row.price, row.note) end
local renamed = ftcsv.parse('a;b\n1;2\n3;4', ';', { loadFromString = true, rename = { a = 'x' }, fieldsToKeep = { 'x' } })
print(#renamed, renamed[1].x, renamed[2].x, renamed[1].b)
local noheader = ftcsv.parse('1,2\n3,4', ',', { loadFromString = true, headers = false })
print(noheader[2][1], noheader[2][2])
print(ftcsv.encode({ { a = 1, b = 'x,y' }, { a = 2, b = 'q"r' } }, ',', { fieldsToKeep = { 'a', 'b' } }))
print(pcall(ftcsv.parse, 'a,b\n1,2,3', ',', { loadFromString = true }))
