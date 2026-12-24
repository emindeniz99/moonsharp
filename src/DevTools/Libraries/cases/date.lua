local date = require 'date'
local d = date(2024, 2, 28, 22, 30, 0)
print(d:fmt('%Y-%m-%d %H:%M:%S'), d:getweekday(), d:getyearday(), d:getisoweeknumber(), date.isleapyear(2024), date.isleapyear(2023))
d:adddays(1) d:addhours(3)
print(d:fmt('%Y-%m-%d %H:%M'), d:getmonth(), d:getday(), tostring(d))
local a, b = date('2024-03-01T12:00:00'), date('Jan 15 2023 08:30')
print(('%.4f'):format(date.diff(a, b):spandays()), date.diff(a, b):spanhours(), a > b, a == date(2024, 3, 1, 12), b:fmt('%A, %B %d'))
print(date(2021, 12, 31):addmonths(2):fmt('%F'), date(2020, 1, 1):addyears(-1):adddays(-1):fmt('%F'), pcall(date, 'not a date'))
print(date(1970, 1, 1):spandays(), date.epoch() == date(1970, 1, 1), date('2024-06-01 10:00:00+02:00'):fmt('%H:%M'))
