"use strict"
exports.x = (function () { return this === undefined; })();
exports.y = (() => { try { undeclared = 1; } catch (e) { return e.name; } })();
