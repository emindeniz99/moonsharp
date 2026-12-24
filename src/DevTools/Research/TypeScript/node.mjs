globalThis.out=(...a)=>console.log(a.map(x=>x==null?'nil':String(x)).join(' ')); await import(process.argv[2]);
