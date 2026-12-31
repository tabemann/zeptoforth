\ Copyright (c) 2026 Serialcomms (GitHub)
\ Copyright (c) 2026 Travis Bemann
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

\ zeptoIPv6 over the USB CDC-NCM link.  Load this on a build whose image
\ includes the USB stack; the NCM class driver is part of that image.
\
\ usb_ncm_ipv6_base.fs is included so that the interface and the words
\ that bring it up, usb-ncm-net::init-dhcp-ipv6 and init-static-ipv6, are
\ compiled to flash with the rest and are there after a reboot.

compile-to-flash

marker erase-net

#include extra/rp_common/usb_ncm/usb_ncm_all.fs
#include extra/rp_common/net/net_ipv6_all.fs
#include extra/rp_common/simple_usb_ncm_net_ipv6.fs
#include extra/rp_common/net_tools/usb_ncm_ipv6_base.fs

compile-to-ram
