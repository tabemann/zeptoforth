# Copy the directory listing format words out of fat32_tools.fs for gforth
import re, sys
src = open(sys.argv[1]).read()
start = src.index('    \\ Width of a directory listing line')
end = src.index('    \\ List a directory with file sizes and modification times')
text = re.sub(r'(\S+) \+to (\S+)', r'\1 \2 + to \2', src[start:end])
open(sys.argv[2], 'w').write(text)
