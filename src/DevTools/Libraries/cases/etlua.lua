local etlua = require 'etlua'
local template = etlua.compile([[
Hello <%= name %>!
<% for i, item in ipairs(items) do %>  <%= i %>. <%- item.html %> costs <%= item.price %>
<% end %><% if #items == 0 then %>nothing<% end -%>
total: <%= total %>]])
print(template({ name = '<World>', items = { { html = '<b>sword</b>', price = 10 }, { html = 'shield', price = 5.5 } }, total = 15.5 }))
print(template({ name = 'x', items = {}, total = 0 }))
print(etlua.render('<%= 1 + 1 %> <%= ("a"):rep(3) %> <%= nothing %>', {}))
print(etlua.compile('<% if %>'))
