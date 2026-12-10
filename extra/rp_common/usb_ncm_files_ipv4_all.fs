\ Copyright (c) 2026 Serialcomms (GitHub)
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

\ Serve files from the board's flash over the USB CDC-NCM link.
\
\ This needs a build whose setup file loaded block.fs, blocks_block_dev.fs,
\ simple_blocks_fat32.fs and fat32.fs, which setup_full_usb.fs,
\ setup_full_usb_ncm_msc.fs and setup_full_msc_only.fs all do.
\
\ The time handler is included alongside the file server, since the two
\ share one server and /time is a cheap check that the server is answering
\ at all before anything depends on the filesystem.

compile-to-flash

#include extra/rp_common/usb_ncm_net_ipv4_all.fs

compile-to-flash

#include extra/common/init_fat32.fs
#include extra/rp_common/net_tools/usb_ncm_ipv4_base.fs
#include extra/rp_common/net_tools/http_server.fs
#include extra/rp_common/net_tools/http_server_time.fs
#include extra/rp_common/net_tools/http_server_files.fs
#include extra/rp_common/net_tools/usb_ncm_files_ipv4.fs

compile-to-ram
