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

\ Note that prior to running this code, one must have uploaded the CYW43439
\ firmware, CYW43439 driver, and zeptoIP to one's Raspberry Pi Pico W (this
\ does not work on a Raspberry Pi Pico) as follows:
\ 
\ Execute from the base directory of zeptoforth:
\ 
\ utils/load_cyw43_fw.sh <tty device> <43439A0.bin path> <43439A0_clm.bin path>
\ 
\ 43439A0.bin and 43439A0_clm.bin can be gotten from:
\ https://github.com/tabemann/cyw43-firmware/tree/master/cyw43439-firmware
\ 
\ Then execute from the base directory of zeptoforth:
\ 
\ utils/codeload3.sh -B 115200 -p <tty device> serial extra/rp_common/pico_w_net_ipv4_all.fs
\
\ or:
\
\ utils/codeload3.sh -B 115200 -p <tty device> serial extra/rp_common/pico_w_net_ipv6_all.fs
\ 
\ Afterwards, if you had not already installed the CYW43439 firmware, driver,
\ and zeptoIP, make sure to reboot zeptoforth, either by executing:
\
\ reboot
\
\ or by entering control-C at a terminal or Reboot with zeptocom.js.
\
\ Then ensure that extra/rp_common/net_tools/pico_w_ipv4_base_no_handler.fs or
\ extra/rp_common/net_tools/pico_w_ipv6_base_no_handler.h4 is loaded into
\ RAM and configured per the directions therein.
\
\ Once that is done, execute:
\
\ 7779 pico-w-net::my-interface @ net-tcp-server-eval::start-server
\
\ where 7779 is the port; a different value can be used if one wants to use
\ a different port
\
\ Then execute at a shell:
\
\ echo "<code to evaluate>" | nc <your host> 7779
\
\ where <code to evaluate> is the code you want to evaluate with zeptoforth.
\
\ The output of the code evaluated will then be echoed on standard output.

begin-module net-tcp-server-eval

  net-tcp-server import

  512 constant buf-size
  
  \ Start the server
  : start-server { port intf -- }
    port [:
      buf-size [: { buf }
        buf-size { bytes }
        buf-size 0 ?do
          begin key? not while
            tcp-closing? if key? not if i to bytes leave then else pause then
          repeat
          key { c } c $0A = c $0D = or if i to bytes leave then c buf i + c!
        loop
        error-emit-hook @ { saved-error-emit-hook }
        error-emit?-hook @ { saved-error-emit?-hook }
        error-type-hook @ { saved-error-type-hook }
        error-flush-console-hook @ { saved-error-flush-console-hook }
        emit-hook @ error-emit-hook !
        emit?-hook @ error-emit?-hook !
        type-hook @ error-type-hook !
        flush-console-hook @ error-flush-console-hook !
        buf bytes ['] evaluate try drop
        saved-error-flush-console-hook error-flush-console-hook !
        saved-error-type-hook error-type-hook !
        saved-error-emit?-hook error-emit?-hook !
        saved-error-emit-hook error-emit-hook !
      ;] with-allot
    ;] intf 4096 buf-size + 256 1024 0 net-tcp-server::start-server
  ;

end-module
