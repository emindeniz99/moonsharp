abstract class S { constructor(readonly n: string) {} abstract area(): number; d() { return this.n + "=" + this.area(); } static k() { return "S.k"; } }
class Sq extends S { constructor(private s: number) { super("sq"); } area() { return this.s * this.s; } d() { return "[" + super.d() + "]"; } }
class Cu extends Sq { get big() { return this.area() > 10; } static k() { return super.k() + "+Cu"; } }
const c = new Cu(4); out(c.d(), c.big, Cu.k(), c instanceof S, c instanceof Sq, new Sq(2) instanceof Cu, Sq.k());
