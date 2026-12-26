(() => { using a = { [Symbol.dispose]() { console.log('disposed'); } }; return 1; })()
