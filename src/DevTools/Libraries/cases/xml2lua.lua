local xml2lua = require 'xml2lua'
local handler = require('xmlhandler.tree'):new()
xml2lua.parser(handler):parse([==[<?xml version="1.0"?>
<shop name="Ann's &amp; Bob's"><!-- comment -->
  <item id="1" rare="true">sword</item><item id="2">shield</item>
  <owner><name>Ann</name><![CDATA[<raw & text>]]></owner><empty/>
</shop>]==])
local shop = handler.root.shop
print(shop._attr.name, #shop.item, shop.item[1][1], shop.item[1]._attr.id, shop.item[1]._attr.rare, shop.item[2]._attr.id, shop.owner.name, shop.owner[1])
print(xml2lua.toXml({ point = { x = 1 } }, 'points'):gsub('%s+', ' '))
print(pcall(function() xml2lua.parser(require('xmlhandler.tree'):new()):parse('<a><b></a>') end))
