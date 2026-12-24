function tag(s: TemplateStringsArray, ...v: any[]) { return s.raw.length + s.join("_") + v.join("+"); } out(tag`a${1}b${2}c`, `l1
l2`, `${[1, 2]}`, `${null} ${undefined} ${true}`); out(`nested ${`in ${1 + 1}`}`);
