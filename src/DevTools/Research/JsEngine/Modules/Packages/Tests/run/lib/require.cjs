order.push('require.cjs');
exports.createRequire = () => {
  // In the tests a specifier such as ./lib/x means this folder's parent.
  const at = s => typeof s === 'string' && s.startsWith('./lib/') ? './' + s.slice(6) : s;
  const f = { require: function (id) { return require(at(id)); } }.require;
  f.resolve = s => require.resolve(at(s));
  return f;
};
