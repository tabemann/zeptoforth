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
