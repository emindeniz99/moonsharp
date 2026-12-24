local lustache = require 'lustache'
local view = { title = 'Shop <1>', items = { { name = 'sword', price = 10, rare = true }, { name = 'shield', price = 5.5 } },
  empty = {}, upper = function(self, text, render) return render(text):upper() end, owner = { name = 'Ann' } }
print(lustache:render('{{title}} {{{title}}} {{&title}} {{missing}}|', view))
print(lustache:render('{{#items}}{{name}}:{{price}}{{#rare}}*{{/rare}} {{/items}}{{^empty}}none{{/empty}}', view))
print(lustache:render('{{#upper}}hi {{owner.name}}{{/upper}} {{! comment }}{{>row}}', view, { row = '[{{owner.name}}]' }))
print(lustache:render('{{=<% %>=}}<% title %> {{title}}', view))
print(pcall(lustache.render, lustache, '{{#open}}', view))
