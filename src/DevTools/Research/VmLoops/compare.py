# compare.py <old> <new>...: files that hold the output of count.sh; the counts, their ratios to the first file
# and the geometric mean of the last file's.
import statistics, sys

files = [{l.split()[0]: float(l.split()[1]) for l in open(f) if len(l.split()) > 1} for f in sys.argv[1:]]
last = []
for name in files[0]:
    if all(name in f for f in files):
        v = [f[name] for f in files]
        print('%-16s' % name, ' '.join('%11.1f' % x for x in v), ' '.join('%.3f' % (x / v[0]) for x in v[1:]))
        last.append(v[-1] / v[0])
print('geomean %.4f' % statistics.geometric_mean(last))
