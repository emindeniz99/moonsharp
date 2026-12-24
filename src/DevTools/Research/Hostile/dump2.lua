local a, b, c = 1, 'two', nil
function f(x, ...) local up = x return function() up = up + 1 return up, x end end
o = {} function o.h(z) return z end function o:m(q) return self, q end for i = 10, 1, -3 do o[i] = f(i, i) () end return o:m(o.h(a)) == o and b .. a, a and b or c
