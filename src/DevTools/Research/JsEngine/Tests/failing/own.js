class Lost extends Error { constructor(m, o) { super(m, o); this.name = "Lost"; } }
function load() { try { null.x; } catch (cause) { throw new Lost("no level", { cause }); } }
load();
