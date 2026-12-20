\ Copyright (c) 2021-2026 Travis Bemann
\ Copyright (c) 2024 Paul Koning
\ Copyright (c) 2026 Yaroslav Salnikov
\
\ Permission is hereby granted, free of charge, to any person obtaining a copy
\ of this software and associated documentation files (the "Software"), to deal
\ in the Software without restriction, including without limitation the rights
\ to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
\ copies of the Software, and to permit persons to whom the Software is
\ furnished to do so, subject to the following conditions:
\ 
\ The above copyright notice and this permission notice shall be included in
\ all copies or substantial portions of the Software.
\ 
\ THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
\ IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
\ FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
\ AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
\ LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
\ OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
\ SOFTWARE.

\ This is not actual Forth code, but rather setup directives for e4thcom to be
\ executed from the root of the zeptoforth directory to initialize zeptoforth
\ on an RP2350 device.

#include src/rp_common/forth/rp_init_basic.fs
#include src/common/forth/basic.fs
#include src/common/forth/module.fs
#include src/common/forth/armv6m.fs
#include src/common/forth/fast_basic.fs
#include src/common/forth/minidict.fs
#include src/common/forth/value.fs
#include src/common/forth/interrupt.fs
#include src/common/forth/exception.fs
#include src/common/forth/multicore.fs
#include src/rp2350_1core/forth/core1.fs
#include src/rp_common/forth/erase.fs
#include src/common/forth/lambda.fs
#include src/common/forth/fixed.fs
#include src/common/forth/armv7m_fp.fs
#include src/common/forth/float32.fs
#include src/common/forth/systick.fs
#include src/rp_common/forth/serial.fs
#include src/rp2350/forth/gpio.fs
#include src/rp2350/forth/pin.fs
#include src/rp2350/forth/pio.fs
#include src/common/forth/task.fs
#include src/rp_common/forth/watchdog.fs
#include src/rp_common/forth/led.fs
#include src/common/forth/full_default.fs
#include src/rp_common/forth/pio_pool.fs
#include src/rp2350/forth/timer.fs
#include src/rp2350/forth/timer1.fs
#include src/common/forth/cycles.fs
#include src/rp2350/forth/rng.fs
#include src/rp2350_16mib/forth/qspi.fs
#include src/common/forth/block.fs
#include src/common/forth/edit.fs
#include src/rp2350/forth/dma.fs
#include src/rp_common/forth/dma_pool.fs
#include src/rp_common/forth/uart.fs
#include src/rp_common/forth/adc.fs
#include src/rp_common/forth/spi.fs
#include src/rp_common/forth/i2c.fs
#include src/rp2350/forth/pwm.fs
#include src/rp2350/forth/aon_timer.fs
#include src/rp2350/forth/rtc.fs
#include src/rp_common/forth/clocks.fs
#include src/rp2350/forth/voltage.fs
#include src/rp_common/forth/busctrl.fs
#include src/common/forth/full_extra.fs
#include src/common/forth/blocks_block_dev.fs
#include src/rp2350/forth/psram_block_dev.fs
#include src/common/forth/simple_blocks_fat32.fs
compile-to-flash

\ The one choice that needs a build: the console lives on USB CDC.  The
\ classes are all compiled and all on by default; which ones a boot
\ actually offers is decided at boot, so changing the class mix needs no
\ rebuild and no other setup file.  Compile a flag and reboot:
\
\   compile-to-flash
\   false constant use-usb-ncm?
\   commit-flash
\   usb-core::usb-detach-reboot
\
\ usb-device::usb-classes reports what a boot selected.  CDC stays on
\ whatever the flags say, because the console is on it.  See the header
\ of src/rp_common/forth/usb_device.fs for the whole story.
true  constant usb-console?
true  constant usb-msc?
true  constant usb-ncm?
#include src/rp_common/forth/usb_constants.fs
#include src/rp_common/forth/usb_cdc_buffers.fs
#include src/rp_common/forth/usb_core.fs
#include src/rp_common/forth/usb_class_cdc.fs
#include src/rp_common/forth/usb_class_msc.fs
#include src/rp_common/forth/usb_class_ncm.fs
#include src/rp_common/forth/usb_device.fs
#include src/rp_common/forth/usb.fs
#include src/common/forth/save_minidict.fs

\ Set a cornerstone to enable deleting everything compiled after this code
compile-to-flash
cornerstone restore-state
compile-to-ram

mini-dict::save-flash-mini-dict
