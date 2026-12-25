let made = 0;
(() => { with ({ made: 1 }) { made = 2; return made; } })()
