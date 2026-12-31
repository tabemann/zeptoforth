# Copyright (c) 2026 Gabriel Terrien
#
# Permission is hereby granted, free of charge, to any person obtaining a copy
# of this software and associated documentation files (the "Software"), to deal
# in the Software without restriction, including without limitation the rights
# to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
# copies of the Software, and to permit persons to whom the Software is
# furnished to do so, subject to the following conditions:
# 
# The above copyright notice and this permission notice shall be included in
# all copies or substantial portions of the Software.
# 
# THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
# IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
# FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
# AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
# LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
# OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
# SOFTWARE.

# Keep each stock platform's linker script, boot2, UF2 layout and platform
# string. Only the kernel and alternate entry need the XIP_ENTRY symbol.
include Makefile

ENTRY=$(ODIR)/xip-entry.rp2040.bin
$(ENTRY): ../rp2040/boot/boot.s
	mkdir -p $(ODIR)
	$(AS) $(ASFLAGS) --defsym XIP_ENTRY=1 -o $@.o $<
	$(COPY) -j .text -O binary $@.o $@

$(OBJ): ../rp2040/*.s
$(OBJ): override ASFLAGS += --defsym XIP_ENTRY=1
$(UF2): $(ENTRY) ../rp2040/make_uf2.py
$(UF2): override MAKE_UF2 += --entry $(ENTRY)
