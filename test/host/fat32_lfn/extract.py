# Build a gforth-loadable copy of the name handling code in fat32.fs
import re, sys
src = open(sys.argv[1]).read()

def between(a, b):
    i = src.index(a); j = src.index(b, i)
    return src[i:j]

def method(name):
    j = src.index('; define ' + name + '\n')
    i = src.rindex(':noname', 0, j)
    return ': impl-' + name + src[i + len(':noname'):j] + ';\n'

parts = [
    between('    \\ Is a cluster free?', '    \\ Validate a path;'),
    between('    \\ Maximum long file name length', '    \\ Initialize the FAT32 layer'),
    method('file-name@'), method('lookup-entry'), method('entry-exists?'),
    method('remove-lfn'),
]
text = '\n\n'.join(parts)
text = re.sub(r'(\S+) \+to (\S+)', r'\1 \2 + to \2', text)
text = text.replace(' equal-case-strings?', ' equal-case-strings?')

counter = [0]
def hoist(chunk):
    pre = []
    pat = re.compile(r'\[:((?:(?!\[:).)*?);\]', re.S)
    while True:
        m = pat.search(chunk)
        if not m: break
        counter[0] += 1
        name = 'quot-%d' % counter[0]
        pre.append(': %s %s ;\n' % (name, m.group(1)))
        chunk = chunk[:m.start()] + "['] " + name + chunk[m.end():]
    return ''.join(pre) + chunk

out = '\n\n'.join(hoist(c) for c in re.split(r'\n\s*\n', text))
out += "\n' impl-entry-exists? is entry-exists?\n"
open(sys.argv[2], 'w').write(out + '\n')
