#!/usr/bin/env python3
"""make.py WORK: writes quickjs-ng.txt and jint.txt, what these engines leave out in their own runs of test262, from their
configurations in the folder of setup.sh. So the bench can run the same tests and compare."""
import os, re, sys
work, here = sys.argv[1], os.path.dirname(os.path.abspath(__file__))

# run-test262.c: a [features] line "name=skip", an [exclude] line with a path, "!path" to keep a part of it. A '#' above says why.
out, section, why = [], None, ''
for line in open(work + '/quickjs-ng/test262.conf'):
    line = line.strip()
    if line.startswith('['): section, why = line, ''
    elif line.startswith('#'): why = line.lstrip('# ')
    elif not line: why = ''
    elif section == '[features]' and re.search(r'=\s*skip', line): out.append('feature %s # not in QuickJS-ng 0.19.0' % line.split('=')[0].strip())
    elif section == '[exclude]':
        path = line.lstrip('!').replace('test262/', '', 1)
        out.append('%s %s # %s' % ('keep' if line[0] == '!' else 'path', path, why or 'test262.conf of QuickJS-ng'))
open(here + '/quickjs-ng.txt', 'w').write('# Made by make.py from test262.conf of QuickJS-ng 0.19.0.\n' + '\n'.join(out) + '\n')

# Test262Harness.settings.json: JSON with comments; the entries of ExcludedFiles. The headings between them say which kind it is.
text = open(work + '/jint/Jint.Tests.Test262/Test262Harness.settings.json').read()
out, kind = ['path test/harness/ # not among the folders of Jint\'s run'], ''
for line in text[text.index('"ExcludedFiles"'):].split('\n'):
    line = line.strip()
    heading = re.match(r'// === (.*?) ===', line)
    entry = re.match(r'"([^"]+\.js)"', line)
    if heading: kind = heading[1].lower()
    elif entry: out.append('path test/%s # Jint: %s' % (entry[1], kind))
open(here + '/jint.txt', 'w').write('# Made by make.py from Test262Harness.settings.json of Jint 4.18.2, which says more about each.\n' + '\n'.join(out) + '\n')
